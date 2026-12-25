using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Events.Checkout.ShoppingCart;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;

namespace Grand.Business.Checkout.Services.Orders;

/// <summary>
///     Shopping cart service
/// </summary>
public class ShoppingCartService : IShoppingCartService
{
    #region Ctor

    public ShoppingCartService(
        IProductService productService,
        ICustomerService customerService,
        IMediator mediator,
        IShoppingCartValidator shoppingCartValidator,
        ITranslationService translationService,
        ShoppingCartSettings shoppingCartSettings,
        IProductReservationService productReservationService)
    {
        _productService = productService;
        _customerService = customerService;
        _mediator = mediator;
        _shoppingCartValidator = shoppingCartValidator;
        _translationService = translationService;
        _shoppingCartSettings = shoppingCartSettings;
        _productReservationService = productReservationService;
    }

    #endregion

    #region Fields

    private readonly IProductService _productService;
    private readonly ICustomerService _customerService;
    private readonly IMediator _mediator;
    private readonly IShoppingCartValidator _shoppingCartValidator;
    private readonly ITranslationService _translationService;
    private readonly ShoppingCartSettings _shoppingCartSettings;
    private readonly IProductReservationService _productReservationService;

    #endregion

    #region Methods

    /// <summary>
    ///     Gets shopping cart
    /// </summary>
    /// <param name="customer">Customer whose cart is read</param>
    /// <param name="storeId">Store identifier; pass null to load all records</param>
    /// <param name="shoppingCartType">Shopping cart type; pass null to load all records</param>
    /// <returns>Shopping Cart</returns>
    public virtual async Task<IList<ShoppingCartItem>> GetShoppingCart(Customer customer, string? storeId = null,
        params ShoppingCartType[] shoppingCartType)
    {
        ArgumentNullException.ThrowIfNull(customer);

        var model = new List<ShoppingCartItem>();
        var cart = customer.ShoppingCartItems.ToList();

        if (!string.IsNullOrEmpty(storeId))
            cart = cart.LimitPerStore(_shoppingCartSettings.SharedCartBetweenStores, storeId).ToList();

        if (shoppingCartType.Length > 0)
            cart = cart.Where(sci => shoppingCartType.Contains(sci.ShoppingCartTypeId)).ToList();

        foreach (var item in cart)
        {
            var product = await _productService.GetProductById(item.ProductId);
            if (product == null)
                continue;

            model.Add(item);
        }

        return model;
    }

    /// <summary>
    ///     Finds a shopping cart item in the cart
    /// </summary>
    /// <param name="shoppingCart">Shopping cart</param>
    /// <param name="shoppingCartType">Shopping cart type</param>
    /// <param name="warehouseId"></param>
    /// <param name="attributes">Attributes</param>
    /// <param name="customerEnteredPrice">Price entered by a customer</param>
    /// <param name="rentalStartDate">Rental start date</param>
    /// <param name="rentalEndDate">Rental end date</param>
    /// <param name="productId"></param>
    /// <returns>Found shopping cart item</returns>
    public virtual async Task<ShoppingCartItem?> FindShoppingCartItem(IList<ShoppingCartItem> shoppingCart,
        ShoppingCartType shoppingCartType,
        string productId,
        string? warehouseId = null,
        IList<CustomAttribute>? attributes = null,
        double? customerEnteredPrice = null,
        DateTime? rentalStartDate = null,
        DateTime? rentalEndDate = null)
    {
        ArgumentNullException.ThrowIfNull(shoppingCart);

        foreach (var sci in shoppingCart.Where(a => a.ShoppingCartTypeId == shoppingCartType))
        {
            if (sci.ProductId != productId || sci.WarehouseId != warehouseId) continue;
            //attributes
            var product = await _productService.GetProductById(sci.ProductId);
            if (product == null) continue;
            var attributesEqual =
                ProductExtensions.AreProductAttributesEqual(product, sci.Attributes, attributes ?? [], false);
            if (product.ProductTypeId == ProductType.BundledProduct)
                foreach (var bundle in product.BundleProducts)
                {
                    var p1 = await _productService.GetProductById(bundle.ProductId);
                    if (p1 == null) continue;
                    if (!ProductExtensions.AreProductAttributesEqual(p1, sci.Attributes, attributes ?? [], false))
                        attributesEqual = false;
                }

            //gift vouchers
            var giftVoucherInfoSame = true;
            if (product.IsGiftVoucher)
            {
                GiftVoucherExtensions.GetGiftVoucherAttribute(attributes ?? [],
                    out var giftVoucherRecipientName1, out _,
                    out var giftVoucherSenderName1, out _, out _);

                GiftVoucherExtensions.GetGiftVoucherAttribute(sci.Attributes,
                    out var giftVoucherRecipientName2, out _,
                    out var giftVoucherSenderName2, out _, out _);

                if (!string.Equals(giftVoucherRecipientName1, giftVoucherRecipientName2,
                        StringComparison.InvariantCultureIgnoreCase) ||
                    !string.Equals(giftVoucherSenderName1, giftVoucherSenderName2,
                        StringComparison.InvariantCultureIgnoreCase))
                    giftVoucherInfoSame = false;
            }

            //price is the same (for products which require customers to enter a price)
            var customerEnteredPricesEqual = true;
            if (sci.EnteredPrice.HasValue)
            {
                if (customerEnteredPrice.HasValue)
                    customerEnteredPricesEqual = Math.Round(sci.EnteredPrice.Value, 2) ==
                                                 Math.Round(customerEnteredPrice.Value, 2);
                else
                    customerEnteredPricesEqual = false;
            }
            else
            {
                if (customerEnteredPrice.HasValue)
                    customerEnteredPricesEqual = false;
            }

            //found?
            if (attributesEqual && giftVoucherInfoSame && customerEnteredPricesEqual)
                return sci;
        }

        return null;
    }

    /// <summary>
    ///     Add a product to shopping cart
    /// </summary>
    /// <param name="customer">Customer</param>
    /// <param name="productId">Product id</param>
    /// <param name="shoppingCartType">ShoppingCartType</param>
    /// <param name="storeId">Store id</param>
    /// <param name="language">Language the warnings are written in</param>
    /// <param name="warehouseId">Warehouse id</param>
    /// <param name="attributes">Attributes</param>
    /// <param name="customerEnteredPrice">EnteredPrice</param>
    /// <param name="rentalStartDate">RentalStartDate</param>
    /// <param name="rentalEndDate">RentalEndDate</param>
    /// <param name="quantity">Quantity</param>
    /// <param name="automaticallyAddRequiredProductsIfEnabled">AutomaticallyAddRequiredProductsIfEnabled</param>
    /// <param name="reservationId">ReservationId</param>
    /// <param name="parameter">Parameter for reservation</param>
    /// <param name="duration">Duration for reservation</param>
    /// <param name="validator">ShoppingCartValidatorOptions</param>
    /// <returns>(warnings, shoppingCartItem)</returns>
    public virtual async Task<(IList<string> warnings, ShoppingCartItem? shoppingCartItem)> AddToCart(Customer customer,
        Language language, string? productId,
        ShoppingCartType shoppingCartType, string? storeId,
        string? warehouseId = null, IList<CustomAttribute>? attributes = null,
        double? customerEnteredPrice = null,
        DateTime? rentalStartDate = null, DateTime? rentalEndDate = null,
        int quantity = 1, bool automaticallyAddRequiredProductsIfEnabled = true,
        string? reservationId = "", string? parameter = "", string? duration = "",
        ShoppingCartValidatorOptions? validator = null)
    {
        ArgumentNullException.ThrowIfNull(customer);

        validator ??= new ShoppingCartValidatorOptions();

        var product = await _productService.GetProductById(productId);
        ArgumentNullException.ThrowIfNull(product);

        var cart = customer.ShoppingCartItems
            .Where(sci => sci.ShoppingCartTypeId == shoppingCartType)
            .LimitPerStore(_shoppingCartSettings.SharedCartBetweenStores, storeId)
            .ToList();

        var warnings = (await _shoppingCartValidator.CheckCommonWarnings(customer, cart, product, shoppingCartType,
            rentalStartDate,
            rentalEndDate, quantity, reservationId, language)).ToList();

        if (warnings.Any())
            return (warnings, null);

        var shoppingCartItem = await FindShoppingCartItem(cart,
            shoppingCartType, product.Id, warehouseId, attributes, customerEnteredPrice,
            rentalStartDate, rentalEndDate);

        var update = shoppingCartItem != null && product.ProductTypeId != ProductType.Reservation
                                              && string.IsNullOrEmpty(product.AllowedQuantities);

        if (update && shoppingCartItem != null) shoppingCartItem.Quantity += quantity;
        else
            shoppingCartItem = new ShoppingCartItem {
                ShoppingCartTypeId = shoppingCartType,
                StoreId = storeId,
                WarehouseId = warehouseId,
                ProductId = product.Id,
                Attributes = attributes ?? [],
                EnteredPrice = customerEnteredPrice,
                Quantity = quantity,
                RentalStartDateUtc = rentalStartDate,
                RentalEndDateUtc = rentalEndDate,
                AdditionalShippingChargeProduct = product.AdditionalShippingCharge,
                IsFreeShipping = product.IsFreeShipping,
                IsShipEnabled = product.IsShipEnabled,
                IsTaxExempt = product.IsTaxExempt,
                IsGiftVoucher = product.IsGiftVoucher,
                CreatedOnUtc = DateTime.UtcNow,
                ReservationId = reservationId,
                Parameter = parameter,
                Duration = duration
            };
        //a cart item holds its slots once all checks pass, and the hold checks that they are free; a caller that
        //skips the reservation check holds them itself
        var holdsSlots = product.ProductTypeId == ProductType.Reservation &&
                         shoppingCartType == ShoppingCartType.ShoppingCart && validator.GetReservationWarnings;
        warnings.AddRange(
            await _shoppingCartValidator.GetShoppingCartItemWarnings(customer, shoppingCartItem, product,
                holdsSlots ? validator.WithoutReservationHold() : validator, language));

        if (warnings.Any()) return (warnings, shoppingCartItem);

        //held before the item is saved: a slot another cart took is not added at all
        if (holdsSlots && !await _productReservationService.TryHold(product, shoppingCartItem, customer.Id))
        {
            warnings.Add(_translationService.GetResource(shoppingCartItem.SlotsTakenResource(), language.Id));
            return (warnings, shoppingCartItem);
        }

        if (update) await UpdateExistingShoppingCartItem(shoppingCartItem, customer, attributes ?? []);
        else
            shoppingCartItem = await InsertNewItem(customer, product, shoppingCartItem, language,
                automaticallyAddRequiredProductsIfEnabled);
        //reset checkout info
        await _customerService.ResetCheckoutData(customer, storeId);

        return (warnings, shoppingCartItem);
    }

    private async Task UpdateExistingShoppingCartItem(ShoppingCartItem shoppingCartItem, Customer customer,
        IList<CustomAttribute> attributes)
    {
        shoppingCartItem.Attributes = attributes;
        shoppingCartItem.UpdatedOnUtc = DateTime.UtcNow;
        await _customerService.UpdateShoppingCartItem(customer.Id, shoppingCartItem);

        //event notification
        await _mediator.EntityUpdated(shoppingCartItem);
    }

    private async Task<ShoppingCartItem> InsertNewItem(
        Customer customer, Product product, ShoppingCartItem shoppingCartItem, Language language,
        bool automaticallyAddRequiredProductsIfEnabled)
    {
        customer.ShoppingCartItems.Add(shoppingCartItem);
        await _customerService.InsertShoppingCartItem(customer.Id, shoppingCartItem);

        //event notification
        await _mediator.Publish(new AddToCartEvent(customer, shoppingCartItem, product));
        if (automaticallyAddRequiredProductsIfEnabled)
            await _mediator.Send(new AddRequiredProductsCommand {
                Customer = customer,
                Product = product,
                ShoppingCartType = shoppingCartItem.ShoppingCartTypeId,
                StoreId = shoppingCartItem.StoreId,
                Language = language
            });

        return shoppingCartItem;
    }

    /// <summary>
    ///     Updates the shopping cart item
    /// </summary>
    /// <param name="customer">Customer</param>
    /// <param name="shoppingCartItemId">Shopping cart item identifier</param>
    /// <param name="warehouseId"></param>
    /// <param name="attributes">Attributes</param>
    /// <param name="language">Language the warnings are written in</param>
    /// <param name="customerEnteredPrice">New customer entered price</param>
    /// <param name="rentalStartDate">Rental start date</param>
    /// <param name="rentalEndDate">Rental end date</param>
    /// <param name="quantity">New shopping cart item quantity</param>
    /// <param name="resetCheckoutData">A value indicating whether to reset checkout data</param>
    /// <param name="reservationId">Reservation slot ident; null keeps the item's slot, parameter and duration</param>
    /// <param name="parameter">Parameter for reservation</param>
    /// <param name="duration">Duration for reservation</param>
    /// <returns>Warnings</returns>
    public virtual async Task<IList<string>> UpdateShoppingCartItem(Customer customer, Language language,
        string shoppingCartItemId, string? warehouseId, IList<CustomAttribute> attributes,
        double? customerEnteredPrice = null,
        DateTime? rentalStartDate = null, DateTime? rentalEndDate = null,
        int quantity = 1, bool resetCheckoutData = true,
        string? reservationId = null, string? parameter = null, string? duration = null)
    {
        ArgumentNullException.ThrowIfNull(customer);

        var warnings = new List<string>();

        var shoppingCartItem = customer.ShoppingCartItems.FirstOrDefault(sci => sci.Id == shoppingCartItemId);
        if (shoppingCartItem == null) return warnings;
        if (resetCheckoutData)
            //reset checkout data
            await _customerService.ResetCheckoutData(customer, shoppingCartItem.StoreId);
        if (quantity > 0)
        {
            var product = await _productService.GetProductById(shoppingCartItem.ProductId);
            ArgumentNullException.ThrowIfNull(product);
            if (reservationId != null)
            {
                shoppingCartItem.ReservationId = reservationId;
                shoppingCartItem.Parameter = parameter;
                shoppingCartItem.Duration = duration;
            }

            shoppingCartItem.Quantity = quantity;
            shoppingCartItem.WarehouseId = warehouseId;
            shoppingCartItem.Attributes = attributes;
            shoppingCartItem.EnteredPrice = customerEnteredPrice;
            shoppingCartItem.RentalStartDateUtc = rentalStartDate;
            shoppingCartItem.RentalEndDateUtc = rentalEndDate;
            shoppingCartItem.UpdatedOnUtc = DateTime.UtcNow;
            shoppingCartItem.AdditionalShippingChargeProduct = product.AdditionalShippingCharge;
            shoppingCartItem.IsFreeShipping = product.IsFreeShipping;
            shoppingCartItem.IsShipEnabled = product.IsShipEnabled;
            shoppingCartItem.IsTaxExempt = product.IsTaxExempt;
            shoppingCartItem.IsGiftVoucher = product.IsGiftVoucher;
            //check warnings; the item's new slots are held only once every check passed, so an edit refused for
            //any reason leaves the old holds as they are
            var holdsSlots = product.ProductTypeId == ProductType.Reservation &&
                             shoppingCartItem.ShoppingCartTypeId == ShoppingCartType.ShoppingCart;
            var options = new ShoppingCartValidatorOptions();
            warnings.AddRange(await _shoppingCartValidator.GetShoppingCartItemWarnings(customer, shoppingCartItem,
                product, holdsSlots ? options.WithoutReservationHold() : options, language));
            if (warnings.Any()) return warnings;

            //the order books what the cart shows; when the new slots were taken, the item keeps its old holds
            if (holdsSlots && !await _productReservationService.TryHold(product, shoppingCartItem, customer.Id))
            {
                warnings.Add(_translationService.GetResource(shoppingCartItem.SlotsTakenResource(), language.Id));
                return warnings;
            }

            //if everything is OK, then update a shopping cart item
            await _customerService.UpdateShoppingCartItem(customer.Id, shoppingCartItem);

            //event notification
            await _mediator.EntityUpdated(shoppingCartItem);
        }
        else
        {
            //delete a shopping cart item
            await DeleteShoppingCartItem(customer, shoppingCartItem, resetCheckoutData, true);
        }

        return warnings;
    }

    /// <summary>
    ///     Delete shopping cart item
    /// </summary>
    /// <param name="customer"></param>
    /// <param name="shoppingCartItem">Shopping cart item</param>
    /// <param name="resetCheckoutData">A value indicating whether to reset checkout data</param>
    /// <param name="ensureOnlyActiveCheckoutAttributes">
    ///     A value indicating whether to ensure that only active checkout
    ///     attributes are attached to the current customer
    /// </param>
    public virtual async Task DeleteShoppingCartItem(Customer customer, ShoppingCartItem shoppingCartItem,
        bool resetCheckoutData = true,
        bool ensureOnlyActiveCheckoutAttributes = false)
    {
        ArgumentNullException.ThrowIfNull(shoppingCartItem);

        //reset checkout data
        if (resetCheckoutData) await _customerService.ResetCheckoutData(customer, shoppingCartItem.StoreId);

        //delete item
        var item = customer.ShoppingCartItems.FirstOrDefault(x => x.Id == shoppingCartItem.Id);
        if (item != null)
            customer.ShoppingCartItems.Remove(item);
        await _customerService.DeleteShoppingCartItem(customer.Id, shoppingCartItem);

        //event notification
        await _mediator.EntityDeleted(shoppingCartItem);
    }


    /// <summary>
    ///     Migrate shopping cart
    /// </summary>
    /// <param name="fromCustomer">From customer</param>
    /// <param name="toCustomer">To customer</param>
    /// <param name="storeId">
    ///     Store whose selected checkout attributes move along, when the source customer has selected any there
    /// </param>
    /// <param name="language">Language the items are validated in</param>
    /// <param name="includeCouponCodes">
    ///     A value indicating whether to coupon codes (discount and gift voucher) should be also
    ///     re-applied
    /// </param>
    public virtual async Task MigrateShoppingCart(Customer fromCustomer, Customer toCustomer, string storeId,
        Language language, bool includeCouponCodes)
    {
        ArgumentNullException.ThrowIfNull(fromCustomer);
        ArgumentNullException.ThrowIfNull(toCustomer);

        if (fromCustomer.Id == toCustomer.Id)
            return; //the same customer

        //shopping cart items; the whole cart moves together, so a product's required products
        //may not be in the target cart yet when the product itself is added - they are checked
        //against the source cart instead, which holds the whole set being moved
        var fromCart = fromCustomer.ShoppingCartItems.ToList();
        foreach (var sci in fromCart)
        {
            var product = await _productService.GetProductById(sci.ProductId);
            if (product != null &&
                (await _shoppingCartValidator.GetRequiredProductWarnings(fromCustomer, sci, product, sci.StoreId,
                    language)).Any())
                continue;

            //the slots the item holds move with it: checked again, they would be refused as held by the old item
            var isReservation = product?.ProductTypeId == ProductType.Reservation;
            var (warnings, moved) = await AddToCart(toCustomer, language, sci.ProductId, sci.ShoppingCartTypeId,
                sci.StoreId, sci.WarehouseId, sci.Attributes, sci.EnteredPrice,
                sci.RentalStartDateUtc, sci.RentalEndDateUtc, sci.Quantity, false, sci.ReservationId, sci.Parameter,
                sci.Duration,
                new ShoppingCartValidatorOptions {
                    GetRequiredProductWarnings = false, GetReservationWarnings = !isReservation
                });
            if (isReservation && !warnings.Any() && moved != null)
                await _productReservationService.MoveHolds(sci, moved, toCustomer.Id);
        }

        foreach (var sci in fromCart) await DeleteShoppingCartItem(fromCustomer, sci);

        //copy discount and gift voucher coupon codes
        if (includeCouponCodes)
        {
            //discount
            var coupons = fromCustomer.ParseAppliedCouponCodes(SystemCustomerFieldNames.DiscountCoupons);
            var resultCoupons = toCustomer.ApplyCouponCode(SystemCustomerFieldNames.DiscountCoupons, coupons);
            await _customerService.UpdateUserField(toCustomer, SystemCustomerFieldNames.DiscountCoupons, resultCoupons);

            //gift voucher
            var giftVoucher = fromCustomer.ParseAppliedCouponCodes(SystemCustomerFieldNames.GiftVoucherCoupons);
            var resultGift = toCustomer.ApplyCouponCode(SystemCustomerFieldNames.GiftVoucherCoupons, giftVoucher);
            await _customerService.UpdateUserField(toCustomer, SystemCustomerFieldNames.GiftVoucherCoupons, resultGift);
        }

        //move selected checkout attributes; the source customer's selection is the most recent one,
        //but when it has none, the target keeps its own, so logging in from a fresh browser
        //does not clear a choice saved on the account
        var checkoutAttributes = fromCustomer.GetUserFieldFromEntity<List<CustomAttribute>>(SystemCustomerFieldNames.CheckoutAttributes, storeId);
        if (checkoutAttributes is { Count: > 0 })
            await _customerService.UpdateUserField(toCustomer, SystemCustomerFieldNames.CheckoutAttributes, checkoutAttributes,
                storeId);
    }

    #endregion
}