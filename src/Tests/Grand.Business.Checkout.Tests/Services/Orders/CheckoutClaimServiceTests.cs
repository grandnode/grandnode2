using Grand.Business.Checkout.Extensions;
using Grand.Business.Checkout.Services.Orders;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Data;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Discounts;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Domain.Tax;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Services.Orders;

[TestClass]
public class CheckoutClaimServiceTests
{
    private Mock<IDiscountService> _discountServiceMock;
    private Mock<IGiftVoucherService> _giftVoucherServiceMock;
    private Mock<IInventoryManageService> _inventoryManageServiceMock;
    private Mock<ILoyaltyPointsService> _loyaltyPointsServiceMock;
    private Mock<IProductService> _productServiceMock;
    private Mock<IProductReservationService> _productReservationServiceMock;
    private CheckoutClaimService _service;
    private Product _product;
    private Discount _discount;
    private List<CustomAttribute> _attributes;
    private PlaceOrderContainer _details;

    public CheckoutClaimServiceTests()
    {
        _inventoryManageServiceMock = new Mock<IInventoryManageService>();
        _discountServiceMock = new Mock<IDiscountService>();
        _giftVoucherServiceMock = new Mock<IGiftVoucherService>();
        _loyaltyPointsServiceMock = new Mock<ILoyaltyPointsService>();
        _productServiceMock = new Mock<IProductService>();
        _productReservationServiceMock = new Mock<IProductReservationService>();

        _product = new Product { Id = "p1" };
        _productServiceMock.Setup(x => x.GetProductById("p1", false)).ReturnsAsync(_product);
        _discount = new Discount { Id = "d1" };
        _discountServiceMock.Setup(x => x.GetDiscountById("d1")).ReturnsAsync(_discount);

        _inventoryManageServiceMock.Setup(x => x.TryReserve(It.IsAny<Product>(), It.IsAny<int>(),
            It.IsAny<IList<CustomAttribute>>(), It.IsAny<string>())).ReturnsAsync(true);
        _discountServiceMock.Setup(x => x.TryInsertDiscountUsageHistory(It.IsAny<Discount>(),
            It.IsAny<DiscountUsageHistory>())).ReturnsAsync(true);
        _giftVoucherServiceMock.Setup(x => x.TryRedeem(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<string>()))
            .ReturnsAsync(true);
        _loyaltyPointsServiceMock.Setup(x => x.TryRedeemLoyaltyPoints(It.IsAny<string>(), It.IsAny<int>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<double>()))
            .ReturnsAsync(new LoyaltyPointsHistory());

        _attributes = [new CustomAttribute { Key = "a", Value = "b" }];
        var customer = new Customer { Id = "c1" };
        var store = new Store { Id = "s1" };
        _details = new PlaceOrderContainer {
            Context = new CalculationContext(customer, store, new Currency(), TaxDisplayType.IncludingTax),
            Host = new DomainHost(),
            WorkingLanguage = new Language(),
            OrderId = "o1",
            Customer = customer,
            Store = store,
            Cart = [new ShoppingCartItem { ProductId = "p1", Quantity = 2, WarehouseId = "w1", Attributes = _attributes }],
            AppliedDiscounts = [new ApplyDiscount { DiscountId = "d1", CouponCode = "COUPON" }],
            AppliedGiftVouchers = [
                new AppliedGiftVoucher { GiftVoucher = new GiftVoucher { Id = "g1" }, AmountCanBeUsed = 30 }
            ],
            RedeemedLoyaltyPoints = 100,
            RedeemedLoyaltyPointsAmount = 10
        };

        _service = new CheckoutClaimService(_inventoryManageServiceMock.Object, _discountServiceMock.Object,
            _giftVoucherServiceMock.Object, _loyaltyPointsServiceMock.Object, _productServiceMock.Object,
            _productReservationServiceMock.Object, Mock.Of<ILogger<CheckoutClaimService>>());
    }

    [TestMethod]
    public async Task Claim_EverythingAvailable_Succeeds()
    {
        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsTrue(claim.Succeeded);
        Assert.AreEqual("o1", claim.OrderId);
        _inventoryManageServiceMock.Verify(x => x.TryReserve(_product, 2, _attributes, "w1"), Times.Once);
        _discountServiceMock.Verify(x => x.TryInsertDiscountUsageHistory(_discount,
            It.Is<DiscountUsageHistory>(h => h.DiscountId == "d1" && h.CouponCode == "COUPON" &&
                                             h.OrderId == "o1" && h.CustomerId == "c1")), Times.Once);
        _giftVoucherServiceMock.Verify(x => x.TryRedeem("g1", 30, "o1"), Times.Once);
        _loyaltyPointsServiceMock.Verify(x => x.TryRedeemLoyaltyPoints("c1", 100, "s1",
            "Loyalty points redeemed for order CODE1", "o1", 10), Times.Once);
        _inventoryManageServiceMock.Verify(x => x.CancelReservation(It.IsAny<Product>(), It.IsAny<int>(),
            It.IsAny<IList<CustomAttribute>>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Claim_VoucherRefused_ReleasesStockAndDiscountOnly()
    {
        _giftVoucherServiceMock.Setup(x => x.TryRedeem("g1", 30, "o1")).ReturnsAsync(false);

        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsFalse(claim.Succeeded);
        _inventoryManageServiceMock.Verify(x => x.CancelReservation(_product, 2, _attributes, "w1"), Times.Once);
        _discountServiceMock.Verify(x => x.ReleaseDiscountUsageHistory(
            It.Is<DiscountUsageHistory>(h => h.DiscountId == "d1" && h.OrderId == "o1")), Times.Once);
        _giftVoucherServiceMock.Verify(x => x.CancelRedemption(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
        _loyaltyPointsServiceMock.Verify(x => x.TryRedeemLoyaltyPoints(It.IsAny<string>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<double>()), Times.Never);
        _loyaltyPointsServiceMock.Verify(x => x.AddLoyaltyPointsHistory(It.IsAny<string>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<double>()), Times.Never);
    }

    [TestMethod]
    public async Task Claim_StockRefused_TouchesNothingElse()
    {
        _inventoryManageServiceMock.Setup(x => x.TryReserve(_product, 2, _attributes, "w1")).ReturnsAsync(false);

        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsFalse(claim.Succeeded);
        _discountServiceMock.Verify(x => x.TryInsertDiscountUsageHistory(It.IsAny<Discount>(),
            It.IsAny<DiscountUsageHistory>()), Times.Never);
        _giftVoucherServiceMock.Verify(x => x.TryRedeem(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<string>()),
            Times.Never);
        _loyaltyPointsServiceMock.Verify(x => x.TryRedeemLoyaltyPoints(It.IsAny<string>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<double>()), Times.Never);
        _inventoryManageServiceMock.Verify(x => x.CancelReservation(It.IsAny<Product>(), It.IsAny<int>(),
            It.IsAny<IList<CustomAttribute>>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Claim_SecondLineRefused_ReleasesFirstLine()
    {
        var other = new Product { Id = "p2" };
        _productServiceMock.Setup(x => x.GetProductById("p2", false)).ReturnsAsync(other);
        _inventoryManageServiceMock.Setup(x => x.TryReserve(other, 1, It.IsAny<IList<CustomAttribute>>(),
            It.IsAny<string>())).ReturnsAsync(false);
        _details.Cart.Add(new ShoppingCartItem { ProductId = "p2", Quantity = 1 });

        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsFalse(claim.Succeeded);
        _inventoryManageServiceMock.Verify(x => x.CancelReservation(_product, 2, _attributes, "w1"), Times.Once);
        _inventoryManageServiceMock.Verify(x => x.CancelReservation(other, It.IsAny<int>(),
            It.IsAny<IList<CustomAttribute>>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Claim_NoPointsRedeemed_DoesNotTouchPoints()
    {
        _details.RedeemedLoyaltyPoints = 0;
        _details.RedeemedLoyaltyPointsAmount = 0;

        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsTrue(claim.Succeeded);
        _loyaltyPointsServiceMock.Verify(x => x.TryRedeemLoyaltyPoints(It.IsAny<string>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<double>()), Times.Never);
    }

    [TestMethod]
    public async Task Claim_DiscountNoLongerExists_IsNotRecorded()
    {
        _discountServiceMock.Setup(x => x.GetDiscountById("d1")).ReturnsAsync((Discount?)null);

        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsTrue(claim.Succeeded);
        _discountServiceMock.Verify(x => x.TryInsertDiscountUsageHistory(It.IsAny<Discount>(),
            It.IsAny<DiscountUsageHistory>()), Times.Never);
    }

    [TestMethod]
    public async Task Claim_ResourceBusyForTheWholeWait_RefusesAndReleases()
    {
        _giftVoucherServiceMock.Setup(x => x.TryRedeem("g1", 30, "o1"))
            .ThrowsAsync(new ResourceLockTimeoutException("GiftVoucher:g1"));

        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsFalse(claim.Succeeded);
        _inventoryManageServiceMock.Verify(x => x.CancelReservation(_product, 2, _attributes, "w1"), Times.Once);
        _discountServiceMock.Verify(x => x.ReleaseDiscountUsageHistory(It.IsAny<DiscountUsageHistory>()),
            Times.Once);
    }

    [TestMethod]
    public async Task Claim_DatabaseTimeout_ReleasesAndThrows()
    {
        _giftVoucherServiceMock.Setup(x => x.TryRedeem("g1", 30, "o1"))
            .ThrowsAsync(new TimeoutException("No server is available"));

        await Assert.ThrowsExactlyAsync<TimeoutException>(() => _service.Claim(_details, "CODE1", OrderItemIds()));

        _inventoryManageServiceMock.Verify(x => x.CancelReservation(_product, 2, _attributes, "w1"), Times.Once);
        _discountServiceMock.Verify(x => x.ReleaseDiscountUsageHistory(It.IsAny<DiscountUsageHistory>()),
            Times.Once);
    }

    [TestMethod]
    public async Task Release_ReturnsEveryClaimedResource()
    {
        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        await _service.Release(claim);

        _inventoryManageServiceMock.Verify(x => x.CancelReservation(_product, 2, _attributes, "w1"), Times.Once);
        _discountServiceMock.Verify(x => x.ReleaseDiscountUsageHistory(
            It.Is<DiscountUsageHistory>(h => h.DiscountId == "d1" && h.OrderId == "o1")), Times.Once);
        _giftVoucherServiceMock.Verify(x => x.CancelRedemption("g1", "o1"), Times.Once);
        _loyaltyPointsServiceMock.Verify(x => x.AddLoyaltyPointsHistory("c1", 100, "s1",
            "Loyalty points returned for order CODE1", It.IsAny<string>(), It.IsAny<double>()), Times.Once);
    }

    [TestMethod]
    public async Task Release_OneStepThrows_OthersStillRun()
    {
        _giftVoucherServiceMock.Setup(x => x.CancelRedemption("g1", "o1")).ThrowsAsync(new Exception("down"));
        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        await _service.Release(claim);

        _inventoryManageServiceMock.Verify(x => x.CancelReservation(_product, 2, _attributes, "w1"), Times.Once);
        _discountServiceMock.Verify(x => x.ReleaseDiscountUsageHistory(It.IsAny<DiscountUsageHistory>()),
            Times.Once);
        _loyaltyPointsServiceMock.Verify(x => x.AddLoyaltyPointsHistory("c1", 100, "s1", It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<double>()), Times.Once);
    }

    private IReadOnlyDictionary<string, string> OrderItemIds()
    {
        return _details.Cart.ToDictionary(x => x.Id, x => "oi-" + x.Id);
    }

    [TestMethod]
    public async Task Claim_ReservationLineWithoutItsOrderItem_RefusesAndBooksNothing()
    {
        AddReservationLine("slot1");

        var claim = await _service.Claim(_details, "CODE1", new Dictionary<string, string>());

        Assert.IsFalse(claim.Succeeded);
        _productReservationServiceMock.Verify(x => x.TryBook(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>(),
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _inventoryManageServiceMock.Verify(x => x.CancelReservation(_product, 2, _attributes, "w1"), Times.Once);
    }

    private ShoppingCartItem AddReservationLine(string reservationId)
    {
        var product = new Product { Id = "r1", ProductTypeId = ProductType.Reservation };
        _productServiceMock.Setup(x => x.GetProductById("r1", false)).ReturnsAsync(product);
        var line = new ShoppingCartItem { ProductId = "r1", Quantity = 1, ReservationId = reservationId };
        _details.Cart.Add(line);
        return line;
    }

    [TestMethod]
    public async Task Claim_ReservationItem_BooksItsSlots()
    {
        var line = AddReservationLine("slot1");
        var slot = new ProductReservation { Id = "slot1", ProductId = "r1", OrderId = "o1" };
        _productReservationServiceMock.Setup(x => x.TryBook(It.Is<Product>(p => p.Id == "r1"), line, "o1",
                "oi-" + line.Id))
            .ReturnsAsync([slot]);

        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsTrue(claim.Succeeded);
        Assert.IsTrue(claim.ReservationSlotsBooked);
        //booked for the order item of its line
        _productReservationServiceMock.Verify(x => x.TryBook(It.IsAny<Product>(), line, "o1", "oi-" + line.Id),
            Times.Once);
    }

    [TestMethod]
    public async Task Claim_ReservationSlotGone_RefusesAndReleasesStock()
    {
        AddReservationLine("slot1");
        _productReservationServiceMock.Setup(x => x.TryBook(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>(),
            It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync((IList<ProductReservation>?)null);

        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsFalse(claim.Succeeded);
        _inventoryManageServiceMock.Verify(x => x.CancelReservation(_product, 2, _attributes, "w1"), Times.Once);
        _discountServiceMock.Verify(x => x.TryInsertDiscountUsageHistory(It.IsAny<Discount>(),
            It.IsAny<DiscountUsageHistory>()), Times.Never);
        Assert.AreEqual("ShoppingCart.Reservation.AlreadyReserved", claim.Refusal);
    }

    [TestMethod]
    public async Task Claim_DayRangeGone_NamesThePeriod()
    {
        var line = AddReservationLine("");
        line.RentalStartDateUtc = DateTime.UtcNow.AddDays(1);
        line.RentalEndDateUtc = DateTime.UtcNow.AddDays(2);
        _productReservationServiceMock.Setup(x => x.TryBook(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>(),
            It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync((IList<ProductReservation>?)null);

        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsFalse(claim.Succeeded);
        Assert.AreEqual("ShoppingCart.Reservation.NoFreeReservationsInThisPeriod", claim.Refusal);
    }

    [TestMethod]
    public async Task Claim_StockGone_NamesNoReason()
    {
        _inventoryManageServiceMock.Setup(x => x.TryReserve(It.IsAny<Product>(), It.IsAny<int>(),
            It.IsAny<IList<CustomAttribute>>(), It.IsAny<string>())).ReturnsAsync(false);

        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsFalse(claim.Succeeded);
        Assert.IsNull(claim.Refusal);
    }

    [TestMethod]
    public async Task Claim_BookingFailsPartway_GivesBackWhatWasWritten()
    {
        AddReservationLine("slot1");
        _productReservationServiceMock.Setup(x => x.TryBook(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>(),
            It.IsAny<string>(), It.IsAny<string>())).ThrowsAsync(new InvalidOperationException("write failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.Claim(_details, "CODE1", OrderItemIds()));

        //the write may have reached some slots before it threw
        _productReservationServiceMock.Verify(x => x.CancelReservationsByOrderId("o1"), Times.Once);
        _inventoryManageServiceMock.Verify(x => x.CancelReservation(_product, 2, _attributes, "w1"), Times.Once);
    }

    [TestMethod]
    public async Task Claim_SimpleProductWithReservationId_BooksNothing()
    {
        _details.Cart[0].ReservationId = "slot1";

        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        Assert.IsTrue(claim.Succeeded);
        _productReservationServiceMock.Verify(x => x.TryBook(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>(),
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Release_GivesBackBookedSlots()
    {
        AddReservationLine("slot1");
        _productReservationServiceMock.Setup(x => x.TryBook(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>(),
            It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync([new ProductReservation { Id = "slot1", ProductId = "r1" }]);
        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        await _service.Release(claim);

        _productReservationServiceMock.Verify(x => x.CancelReservationsByOrderId("o1"), Times.Once);
        //the line is still in the cart, so its slot is held for it again
        _productReservationServiceMock.Verify(x => x.TryHold(It.Is<Product>(p => p.Id == "r1"),
            It.Is<ShoppingCartItem>(s => s.ReservationId == "slot1"), _details.Customer.Id), Times.Once);
        Assert.IsFalse(claim.ReservationSlotsBooked);
    }

    [TestMethod]
    public async Task Release_NothingBooked_DoesNotTouchSlots()
    {
        var claim = await _service.Claim(_details, "CODE1", OrderItemIds());

        await _service.Release(claim);

        _productReservationServiceMock.Verify(x => x.CancelReservationsByOrderId(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void OrderItemWarehouse_Resolve_CartItemWarehouseWins()
    {
        var warehouseId = OrderItemWarehouse.Resolve(new ShoppingCartItem { WarehouseId = "w1" },
            new Product { WarehouseId = "wp" }, "ws");

        Assert.AreEqual("w1", warehouseId);
    }

    [TestMethod]
    public void OrderItemWarehouse_Resolve_StoreDefaultWhenCartItemHasNone()
    {
        var warehouseId = OrderItemWarehouse.Resolve(new ShoppingCartItem(), new Product { WarehouseId = "wp" },
            "ws");

        Assert.AreEqual("ws", warehouseId);
    }

    [TestMethod]
    public void OrderItemWarehouse_Resolve_ProductWarehouseWhenSingleWarehouse()
    {
        var warehouseId = OrderItemWarehouse.Resolve(new ShoppingCartItem(), new Product { WarehouseId = "wp" },
            "");

        Assert.AreEqual("wp", warehouseId);
    }

    [TestMethod]
    public void OrderItemWarehouse_Resolve_NoFallbackForMultipleWarehouses()
    {
        var warehouseId = OrderItemWarehouse.Resolve(new ShoppingCartItem(),
            new Product { WarehouseId = "wp", UseMultipleWarehouses = true }, "");

        Assert.IsTrue(string.IsNullOrEmpty(warehouseId));
    }
}
