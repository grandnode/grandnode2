using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.AdminShared.Models.Orders;
using Grand.Web.AdminShared.Services;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Services;

[TestClass]
public class OrderProductViewModelServiceTests
{
    private Mock<IMediator> _mediator;
    private Mock<IOrderService> _orderService;
    private Mock<IProductReservationService> _productReservationService;
    private Mock<IShoppingCartValidator> _validator;
    private OrderProductViewModelService _service;
    private readonly Order _order = new() { Id = "o1", CustomerId = "c1", StoreId = "s1", CustomerCurrencyCode = "USD" };
    private readonly Product _product = new() { Id = "p1" };

    private readonly Product _hourProduct = new() {
        Id = "p2", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour
    };

    private readonly Product _dayProduct = new() {
        Id = "p3", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day
    };

    private readonly ProductReservation _slot = new() {
        Id = "r1", ProductId = "p2", Date = new DateTime(2030, 1, 9, 9, 0, 0, DateTimeKind.Utc), Parameter = "Wall A",
        Duration = "1 hour"
    };

    public OrderProductViewModelServiceTests()
    {
        var customerService = new Mock<ICustomerService>();
        customerService.Setup(s => s.GetCustomerById("c1")).ReturnsAsync(new Customer());
        var storeService = new Mock<IStoreService>();
        storeService.Setup(s => s.GetStoreById("s1")).ReturnsAsync(new Store());
        var currencyService = new Mock<ICurrencyService>();
        currencyService.Setup(s => s.GetCurrencyByCode("USD")).ReturnsAsync(new Currency());
        var languageService = new Mock<ILanguageService>();
        languageService.Setup(s => s.GetLanguageById(It.IsAny<string>())).ReturnsAsync(new Language());
        _validator = new Mock<IShoppingCartValidator>();
        _validator.Setup(v => v.GetShoppingCartItemAttributeWarnings(It.IsAny<Customer>(), It.IsAny<Product>(),
            It.IsAny<ShoppingCartItem>(), It.IsAny<Language>(), It.IsAny<bool>())).ReturnsAsync(new List<string>());
        _validator.Setup(v => v.GetShoppingCartItemGiftVoucherWarnings(It.IsAny<Customer>(), It.IsAny<Product>(),
            It.IsAny<ShoppingCartItem>(), It.IsAny<Language>())).ReturnsAsync(new List<string>());
        _validator.Setup(v => v.GetReservationProductWarnings(It.IsAny<Customer>(), It.IsAny<Product>(),
            It.IsAny<ShoppingCartItem>(), It.IsAny<Language>(), false)).ReturnsAsync(new List<string>());
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(c => c.WorkContext).Returns(new Mock<IWorkContext>().Object);
        var translationService = new Mock<IRequestTranslationService>();
        translationService.Setup(t => t.GetResource(It.IsAny<string>())).Returns<string>(name => name);
        _productReservationService = new Mock<IProductReservationService>();
        _productReservationService.Setup(s => s.GetTimeZone(It.IsAny<Product>())).ReturnsAsync(TimeZoneInfo.Utc);
        _productReservationService.Setup(s => s.GetProductReservation("r1")).ReturnsAsync(_slot);
        var settingService = new Mock<ISettingService>();
        settingService.Setup(s => s.LoadSetting<ShoppingCartSettings>("s1"))
            .ReturnsAsync(new ShoppingCartSettings { ReservationDateFormat = "yyyy-MM-dd" });
        _mediator = new Mock<IMediator>();
        _orderService = new Mock<IOrderService>();
        _service = new OrderProductViewModelService(
            new Mock<IProductAttributeService>().Object, new Mock<IProductAttributeFormatter>().Object,
            customerService.Object, currencyService.Object, storeService.Object, languageService.Object,
            new Mock<IPricingService>().Object, new Mock<ITaxService>().Object, _validator.Object,
            translationService.Object, new Mock<IEnumTranslationService>().Object,
            contextAccessor.Object, _mediator.Object, _productReservationService.Object, settingService.Object,
            _orderService.Object);
    }

    [TestMethod]
    public async Task AddProductToOrderDetails_KeepsInclAndExclTaxUnitPrices()
    {
        InsertOrderItemCommand? sent = null;
        _mediator.Setup(m => m.Send(It.IsAny<InsertOrderItemCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<bool>, CancellationToken>((c, _) => sent = (InsertOrderItemCommand)c)
            .ReturnsAsync(true);

        var warnings = await _service.AddProductToOrderDetails(_order, _product,
            new AddProductToOrderModel("o1", "p1", UnitPriceInclTax: 123, UnitPriceExclTax: 100, Quantity: 2,
                TaxRate: 23));

        Assert.AreEqual(0, warnings.Count);
        Assert.IsNotNull(sent);
        Assert.AreEqual(123, sent.OrderItem.UnitPriceInclTax);
        Assert.AreEqual(100, sent.OrderItem.UnitPriceExclTax);
        Assert.AreEqual(246, sent.OrderItem.PriceInclTax);
        Assert.AreEqual(200, sent.OrderItem.PriceExclTax);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public async Task AddProductToOrderDetails_QuantityNotPositive_ReturnsWarning_NothingAdded(int quantity)
    {
        var warnings = await _service.AddProductToOrderDetails(_order, _product,
            new AddProductToOrderModel("o1", "p1", 10, 10, quantity, 0));

        CollectionAssert.AreEqual(new[] { "ShoppingCart.QuantityShouldPositive" }, warnings.ToArray());
        _mediator.Verify(m => m.Send(It.IsAny<InsertOrderItemCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task AddProductToOrderDetails_FreeSlot_BooksItForTheNewItem_ThenAddsIt()
    {
        InsertOrderItemCommand? sent = null;
        _mediator.Setup(m => m.Send(It.IsAny<InsertOrderItemCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<bool>, CancellationToken>((c, _) => sent = (InsertOrderItemCommand)c)
            .ReturnsAsync(true);
        ShoppingCartItem? booked = null;
        string? bookedFor = null;
        _productReservationService.Setup(s => s.TryBook(_hourProduct, It.IsAny<ShoppingCartItem>(), "o1",
                It.IsAny<string>()))
            .Callback<Product, ShoppingCartItem, string, string>((_, item, _, orderItemId) =>
            {
                booked = item;
                bookedFor = orderItemId;
            })
            .ReturnsAsync([_slot]);

        var warnings = await _service.AddProductToOrderDetails(_order, _hourProduct,
            new AddProductToOrderModel("o1", "p2", 50, 40, 1, 25) { ReservationId = "r1" });

        Assert.AreEqual(0, warnings.Count);
        Assert.IsNotNull(sent);
        Assert.AreEqual("r1", booked!.ReservationId);
        Assert.AreEqual(sent.OrderItem.Id, bookedFor);
        Assert.AreEqual(_slot.Date, sent.OrderItem.RentalStartDateUtc);
        Assert.IsNull(sent.OrderItem.RentalEndDateUtc);
        Assert.AreEqual("2030-01-09<br>Wall A<br>1 hour", sent.OrderItem.AttributeDescription);
        //a slot is priced as one, whatever it lasts
        Assert.AreEqual(50, sent.OrderItem.UnitPriceInclTax);
    }

    [TestMethod]
    public async Task AddProductToOrderDetails_SlotTakenMeanwhile_ReturnsWarning_NothingAdded()
    {
        _productReservationService.Setup(s => s.TryBook(_hourProduct, It.IsAny<ShoppingCartItem>(), "o1",
            It.IsAny<string>())).ReturnsAsync((IList<ProductReservation>?)null);

        var warnings = await _service.AddProductToOrderDetails(_order, _hourProduct,
            new AddProductToOrderModel("o1", "p2", 50, 40, 1, 25) { ReservationId = "r1" });

        CollectionAssert.AreEqual(new[] { "ShoppingCart.Reservation.AlreadyReserved" }, warnings.ToArray());
        _mediator.Verify(m => m.Send(It.IsAny<InsertOrderItemCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task AddProductToOrderDetails_InsertFailsBeforeTheOrderIsSaved_FreesTheSlots()
    {
        string? bookedFor = null;
        _productReservationService.Setup(s => s.TryBook(_hourProduct, It.IsAny<ShoppingCartItem>(), "o1",
                It.IsAny<string>()))
            .Callback<Product, ShoppingCartItem, string, string>((_, _, _, orderItemId) => bookedFor = orderItemId)
            .ReturnsAsync([_slot]);
        _mediator.Setup(m => m.Send(It.IsAny<InsertOrderItemCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException());
        //the stored order has no such item
        _orderService.Setup(s => s.GetOrderById("o1")).ReturnsAsync(new Order { Id = "o1" });

        await Assert.ThrowsExactlyAsync<TimeoutException>(() => _service.AddProductToOrderDetails(_order,
            _hourProduct, new AddProductToOrderModel("o1", "p2", 50, 40, 1, 25) { ReservationId = "r1" }));

        Assert.IsNotNull(bookedFor);
        _productReservationService.Verify(s => s.CancelReservationsByOrderItemId(bookedFor), Times.Once);
    }

    [TestMethod]
    public async Task AddProductToOrderDetails_InsertFailsAfterTheOrderIsSaved_KeepsTheSlots()
    {
        string? bookedFor = null;
        _productReservationService.Setup(s => s.TryBook(_hourProduct, It.IsAny<ShoppingCartItem>(), "o1",
                It.IsAny<string>()))
            .Callback<Product, ShoppingCartItem, string, string>((_, _, _, orderItemId) => bookedFor = orderItemId)
            .ReturnsAsync([_slot]);
        _mediator.Setup(m => m.Send(It.IsAny<InsertOrderItemCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException());
        //the order was saved with the item before a later step failed
        _orderService.Setup(s => s.GetOrderById("o1")).ReturnsAsync(() =>
        {
            var saved = new Order { Id = "o1" };
            saved.OrderItems.Add(new OrderItem { Id = bookedFor });
            return saved;
        });

        await Assert.ThrowsExactlyAsync<TimeoutException>(() => _service.AddProductToOrderDetails(_order,
            _hourProduct, new AddProductToOrderModel("o1", "p2", 50, 40, 1, 25) { ReservationId = "r1" }));

        _productReservationService.Verify(s => s.CancelReservationsByOrderItemId(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task AddProductToOrderDetails_ReservationWarning_BooksNothing()
    {
        _validator.Setup(v => v.GetReservationProductWarnings(It.IsAny<Customer>(), _dayProduct,
            It.IsAny<ShoppingCartItem>(), It.IsAny<Language>(), false)).ReturnsAsync(["MinimumDays"]);

        var warnings = await _service.AddProductToOrderDetails(_order, _dayProduct,
            new AddProductToOrderModel("o1", "p3", 30, 30, 1, 0) {
                ReservationStartDate = "2030-01-09", ReservationEndDate = "2030-01-10"
            });

        CollectionAssert.AreEqual(new[] { "MinimumDays" }, warnings.ToArray());
        _productReservationService.Verify(s => s.TryBook(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>(),
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _mediator.Verify(m => m.Send(It.IsAny<InsertOrderItemCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task AddProductToOrderDetails_DayRange_PricedPerDay_KeepsTheStoreDates()
    {
        InsertOrderItemCommand? sent = null;
        _mediator.Setup(m => m.Send(It.IsAny<InsertOrderItemCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<bool>, CancellationToken>((c, _) => sent = (InsertOrderItemCommand)c)
            .ReturnsAsync(true);
        ShoppingCartItem? booked = null;
        _productReservationService.Setup(s => s.TryBook(_dayProduct, It.IsAny<ShoppingCartItem>(), "o1",
                It.IsAny<string>()))
            .Callback<Product, ShoppingCartItem, string, string>((_, item, _, _) => booked = item)
            .ReturnsAsync([new ProductReservation()]);

        var warnings = await _service.AddProductToOrderDetails(_order, _dayProduct,
            new AddProductToOrderModel("o1", "p3", 30, 25, 1, 20) {
                ReservationStartDate = "2030-01-09", ReservationEndDate = "2030-01-12"
            });

        Assert.AreEqual(0, warnings.Count);
        Assert.IsNotNull(sent);
        Assert.IsTrue(string.IsNullOrEmpty(booked!.ReservationId));
        Assert.AreEqual(new DateTime(2030, 1, 9), booked.RentalStartDateUtc);
        Assert.AreEqual(new DateTime(2030, 1, 12), booked.RentalEndDateUtc);
        Assert.AreEqual(booked.RentalStartDateUtc, sent.OrderItem.RentalStartDateUtc);
        Assert.AreEqual(booked.RentalEndDateUtc, sent.OrderItem.RentalEndDateUtc);
        //three nights at a day's price
        Assert.AreEqual(90, sent.OrderItem.UnitPriceInclTax);
        Assert.AreEqual(75, sent.OrderItem.UnitPriceExclTax);
        Assert.AreEqual(90, sent.OrderItem.PriceInclTax);
        Assert.AreEqual("2030-01-09 - 2030-01-12", sent.OrderItem.AttributeDescription);
    }
}
