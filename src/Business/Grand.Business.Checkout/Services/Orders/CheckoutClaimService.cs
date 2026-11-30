using Grand.Business.Checkout.Extensions;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Data;
using Grand.Domain.Catalog;
using Grand.Domain.Discounts;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Checkout.Services.Orders;

/// <summary>
///     Checkout claim service
/// </summary>
public class CheckoutClaimService : ICheckoutClaimService
{
    private readonly IDiscountService _discountService;
    private readonly IGiftVoucherService _giftVoucherService;
    private readonly IInventoryManageService _inventoryManageService;
    private readonly ILogger<CheckoutClaimService> _logger;
    private readonly ILoyaltyPointsService _loyaltyPointsService;
    private readonly IProductReservationService _productReservationService;
    private readonly IProductService _productService;

    public CheckoutClaimService(IInventoryManageService inventoryManageService,
        IDiscountService discountService,
        IGiftVoucherService giftVoucherService,
        ILoyaltyPointsService loyaltyPointsService,
        IProductService productService,
        IProductReservationService productReservationService,
        ILogger<CheckoutClaimService> logger)
    {
        _inventoryManageService = inventoryManageService;
        _discountService = discountService;
        _giftVoucherService = giftVoucherService;
        _loyaltyPointsService = loyaltyPointsService;
        _productService = productService;
        _productReservationService = productReservationService;
        _logger = logger;
    }

    public virtual async Task<CheckoutClaim> Claim(PlaceOrderContainer details, string orderCode,
        IReadOnlyDictionary<string, string> orderItemIds)
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(orderItemIds);

        var claim = new CheckoutClaim {
            OrderId = details.OrderId ?? throw new ArgumentException("The order id is not set", nameof(details)),
            OrderCode = orderCode,
            CustomerId = details.Customer.Id,
            StoreId = details.Store.Id
        };
        try
        {
            claim.Succeeded = await ClaimStock(details, claim)
                              && await ClaimReservations(details, claim, orderItemIds)
                              && await ClaimDiscounts(details, claim)
                              && await ClaimGiftVouchers(details, claim)
                              && await ClaimLoyaltyPoints(details, claim);
        }
        catch (ResourceLockTimeoutException ex)
        {
            //another checkout held a resource for the whole wait: a refusal, so the buyer is asked to try again; a
            //database timeout is a failure and goes on as one
            _logger.LogWarning(ex, "A resource of order {OrderId} stayed in use by another checkout", claim.OrderId);
            claim.Succeeded = false;
        }
        catch
        {
            await Release(claim);
            throw;
        }

        if (!claim.Succeeded)
            await Release(claim);

        return claim;
    }

    public virtual async Task Release(CheckoutClaim claim)
    {
        ArgumentNullException.ThrowIfNull(claim);

        //in the opposite order of the claim
        if (claim.LoyaltyPoints > 0)
            await GiveBack(claim, "loyalty points", () => _loyaltyPointsService.AddLoyaltyPointsHistory(
                claim.CustomerId, claim.LoyaltyPoints, claim.StoreId,
                $"Loyalty points returned for order {claim.OrderCode}"));
        claim.LoyaltyPoints = 0;

        foreach (var giftVoucherId in claim.GiftVoucherIds.Reverse())
            await GiveBack(claim, "gift voucher",
                () => _giftVoucherService.CancelRedemption(giftVoucherId, claim.OrderId));
        claim.GiftVoucherIds.Clear();

        foreach (var usage in claim.DiscountUsages.Reverse())
            await GiveBack(claim, "discount", () => _discountService.ReleaseDiscountUsageHistory(usage));
        claim.DiscountUsages.Clear();

        //the slots carry the order id, which no inserted order holds; the lines are still in the cart, so their
        //slots are held for them again instead of being left free for anyone
        if (claim.ReservationSlotsBooked)
            await GiveBack(claim, "reservation slots",
                () => _productReservationService.CancelReservationsByOrderId(claim.OrderId));
        foreach (var reservation in claim.Reservations)
            await GiveBack(claim, "reservation hold", () => _productReservationService.TryHold(reservation.Product,
                reservation.ShoppingCartItem, claim.CustomerId));
        claim.ReservationSlotsBooked = false;
        claim.Reservations.Clear();

        foreach (var stock in claim.Stock.Reverse())
            await GiveBack(claim, "stock", () => _inventoryManageService.CancelReservation(stock.Product,
                stock.Quantity, stock.Attributes, stock.WarehouseId));
        claim.Stock.Clear();
    }

    private async Task<bool> ClaimStock(PlaceOrderContainer details, CheckoutClaim claim)
    {
        foreach (var sc in details.Cart)
        {
            var product = await _productService.GetProductById(sc.ProductId);
            //a product deleted meanwhile cannot be ordered, so nothing is claimed for the order
            if (product == null)
                return false;
            var warehouseId = OrderItemWarehouse.Resolve(sc, product, details.Store.DefaultWarehouseId);
            if (!await _inventoryManageService.TryReserve(product, sc.Quantity, sc.Attributes, warehouseId))
                return false;

            claim.Stock.Add(new ClaimedStock(product, sc.Quantity, sc.Attributes, warehouseId));
        }

        return true;
    }

    private async Task<bool> ClaimReservations(PlaceOrderContainer details, CheckoutClaim claim,
        IReadOnlyDictionary<string, string> orderItemIds)
    {
        //the stock was claimed line by line, so each line's product is already loaded
        foreach (var (sc, stock) in details.Cart.Zip(claim.Stock))
        {
            if (stock.Product.ProductTypeId != ProductType.Reservation)
                continue;

            //a line without its order item could not be booked for it; refused, so what was taken is given back
            if (!orderItemIds.TryGetValue(sc.Id, out var orderItemId))
                return false;

            claim.ReservationSlotsBooked = true;
            claim.Reservations.Add(new ClaimedReservation(stock.Product, sc));
            //the slots are booked for their order item, so a reservation belongs to a line of the order
            if (await _productReservationService.TryBook(stock.Product, sc, claim.OrderId, orderItemId) != null)
                continue;

            claim.Refusal = sc.SlotsTakenResource();
            return false;
        }

        return true;
    }

    private async Task<bool> ClaimDiscounts(PlaceOrderContainer details, CheckoutClaim claim)
    {
        foreach (var appliedDiscount in details.AppliedDiscounts)
        {
            //a discount deleted meanwhile has no limit left to keep
            var discount = await _discountService.GetDiscountById(appliedDiscount.DiscountId);
            if (discount == null)
                continue;

            var usage = new DiscountUsageHistory {
                DiscountId = appliedDiscount.DiscountId,
                CouponCode = appliedDiscount.CouponCode,
                OrderId = details.OrderId,
                CustomerId = details.Customer.Id
            };
            if (!await _discountService.TryInsertDiscountUsageHistory(discount, usage))
                return false;

            claim.DiscountUsages.Add(usage);
        }

        return true;
    }

    private async Task<bool> ClaimGiftVouchers(PlaceOrderContainer details, CheckoutClaim claim)
    {
        foreach (var appliedGiftVoucher in details.AppliedGiftVouchers ?? [])
        {
            if (!await _giftVoucherService.TryRedeem(appliedGiftVoucher.GiftVoucher.Id,
                    appliedGiftVoucher.AmountCanBeUsed, claim.OrderId))
                return false;

            claim.GiftVoucherIds.Add(appliedGiftVoucher.GiftVoucher.Id);
        }

        return true;
    }

    private async Task<bool> ClaimLoyaltyPoints(PlaceOrderContainer details, CheckoutClaim claim)
    {
        if (details.RedeemedLoyaltyPointsAmount <= 0)
            return true;

        var redeemed = await _loyaltyPointsService.TryRedeemLoyaltyPoints(details.Customer.Id,
            details.RedeemedLoyaltyPoints, details.Store.Id, $"Loyalty points redeemed for order {claim.OrderCode}",
            claim.OrderId, details.RedeemedLoyaltyPointsAmount);
        if (redeemed == null)
            return false;

        claim.LoyaltyPoints = details.RedeemedLoyaltyPoints;
        return true;
    }

    private async Task GiveBack(CheckoutClaim claim, string resource, Func<Task> step)
    {
        try
        {
            await step();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not give back the {Resource} claimed for order {OrderId}", resource,
                claim.OrderId);
        }
    }
}
