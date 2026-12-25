using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Permissions;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Common.RequestCustomerResolvers;
using Grand.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Text.Json;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     The reservation availability answers what the customer can book of a product the customer may see on the
///     storefront, in store dates and times
/// </summary>
[TestClass]
public class ProductControllerReservationAvailabilityTests
{
    private static readonly DateTime From = new(2030, 3, 1);
    private static readonly DateTime To = new(2030, 3, 31);

    private readonly Mock<IAclService> _aclServiceMock = new();
    private readonly ProductController _controller;
    private readonly Customer _customer = new() { Id = "c1" };
    private readonly Mock<IPermissionService> _permissionServiceMock = new();

    private readonly Product _product = new() {
        Id = "p1", Published = true, ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day
    };

    private readonly Mock<IProductReservationService> _reservationServiceMock = new();

    public ProductControllerReservationAvailabilityTests()
    {
        var store = new Grand.Domain.Stores.Store { Id = "s1" };
        var workContextMock = new Mock<IWorkContext>();
        workContextMock.Setup(x => x.CurrentCustomer).Returns(_customer);
        var storeContextMock = new Mock<IStoreContext>();
        storeContextMock.Setup(x => x.CurrentStore).Returns(store);
        var contextAccessorMock = new Mock<IContextAccessor>();
        contextAccessorMock.Setup(x => x.WorkContext).Returns(workContextMock.Object);
        contextAccessorMock.Setup(x => x.StoreContext).Returns(storeContextMock.Object);

        var productServiceMock = new Mock<IProductService>();
        productServiceMock.Setup(x => x.GetProductById("p1", false)).ReturnsAsync(_product);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(true);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(true);
        _reservationServiceMock
            .Setup(x => x.GetAvailability(It.IsAny<Product>(), It.IsAny<Customer>(), It.IsAny<DateTime>(),
                It.IsAny<DateTime>(), It.IsAny<string?>(), It.IsAny<string?>()))
            .ReturnsAsync([]);
        var catalogSettings = new CatalogSettings { AllowViewUnpublishedProductPage = false };
        var mediatorMock = new Mock<IMediator>();
        mediatorMock.AnswerStorefrontProduct(productServiceMock.Object, contextAccessorMock.Object,
            _aclServiceMock.Object, _permissionServiceMock.Object, catalogSettings);

        _controller = new ProductController(
            productServiceMock.Object,
            contextAccessorMock.Object,
            new Mock<IRequestTranslationService>().Object,
            new Mock<IRecentlyViewedProductsService>().Object,
            _permissionServiceMock.Object,
            mediatorMock.Object,
            catalogSettings,
            new CaptchaSettings(),
            new Mock<IGuestCustomerPersistence>().Object,
            new Mock<ILogger<ProductController>>().Object) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private void GivenAvailability(params ReservationAvailableDate[] dates)
    {
        _reservationServiceMock
            .Setup(x => x.GetAvailability(_product, _customer, From, To, "Room A", "item"))
            .ReturnsAsync(dates);
    }

    private async Task<JsonElement> GetAvailability(string productId = "p1", DateTime? from = null,
        DateTime? to = null)
    {
        var result = await _controller.ReservationAvailability(productId, from ?? From, to ?? To, "Room A", "item",
            _reservationServiceMock.Object);
        var json = JsonSerializer.Serialize(((JsonResult)result).Value);
        return JsonDocument.Parse(json).RootElement;
    }

    private void AssertNotAsked()
    {
        _reservationServiceMock.Verify(x => x.GetAvailability(It.IsAny<Product>(), It.IsAny<Customer>(),
            It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [TestMethod]
    public async Task UnknownProduct_ReturnsNothing()
    {
        var dates = await GetAvailability("unknown");

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNotAsked();
    }

    [TestMethod]
    public async Task NotAReservationProduct_ReturnsNothing()
    {
        _product.ProductTypeId = ProductType.SimpleProduct;

        var dates = await GetAvailability();

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNotAsked();
    }

    [TestMethod]
    public async Task UnpublishedProduct_ReturnsNothing()
    {
        _product.Published = false;

        var dates = await GetAvailability();

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNotAsked();
    }

    [TestMethod]
    public async Task UnpublishedProduct_CatalogManagerPreviewIsAnswered()
    {
        _product.Published = false;
        _permissionServiceMock.Setup(x => x.Authorize(StandardPermission.ManageProducts, _customer))
            .ReturnsAsync(true);
        GivenAvailability(new ReservationAvailableDate(new DateTime(2030, 3, 10), new DateTime(2030, 3, 11),
            new DateTime(2030, 3, 11), []));

        var dates = await GetAvailability();

        Assert.AreEqual(1, dates.GetArrayLength());
    }

    [TestMethod]
    public async Task ProductOutsideItsAvailabilityWindow_ReturnsNothing()
    {
        _product.AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(-1);

        var dates = await GetAvailability();

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNotAsked();
    }

    [TestMethod]
    public async Task ProductOutsideItsAvailabilityWindow_CatalogManagerPreviewIsAnswered()
    {
        _product.AvailableStartDateTimeUtc = DateTime.UtcNow.AddDays(30);
        _permissionServiceMock.Setup(x => x.Authorize(StandardPermission.ManageProducts, _customer))
            .ReturnsAsync(true);
        GivenAvailability(new ReservationAvailableDate(new DateTime(2030, 3, 10), new DateTime(2030, 3, 11),
            new DateTime(2030, 3, 11), []));

        var dates = await GetAvailability();

        Assert.AreEqual(1, dates.GetArrayLength());
    }

    [TestMethod]
    public async Task ProductHiddenFromCustomerGroups_ReturnsNothing()
    {
        _aclServiceMock.Setup(x => x.Authorize(_product, _customer)).Returns(false);

        var dates = await GetAvailability();

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNotAsked();
    }

    [TestMethod]
    public async Task ProductNotInCurrentStore_ReturnsNothing()
    {
        _aclServiceMock.Setup(x => x.Authorize(_product, "s1")).Returns(false);

        var dates = await GetAvailability();

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNotAsked();
    }

    [TestMethod]
    public async Task EndBeforeStart_ReturnsNothing()
    {
        var dates = await GetAvailability(from: To, to: From);

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNotAsked();
    }

    [TestMethod]
    public async Task MoreThanAYear_ReturnsNothing()
    {
        var dates = await GetAvailability(to: From.AddDays(367));

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNotAsked();
    }

    [TestMethod]
    public async Task HourProduct_AMonthAtMost()
    {
        _product.IntervalUnitId = IntervalUnit.Hour;

        var month = await GetAvailability(from: From, to: From.AddDays(30));
        var more = await GetAvailability(from: From, to: From.AddDays(31));

        Assert.AreEqual(0, more.GetArrayLength());
        Assert.AreEqual(0, month.GetArrayLength());
        //31 dates are read, 32 are not
        _reservationServiceMock.Verify(x => x.GetAvailability(_product, _customer, From, From.AddDays(30), "Room A",
            "item"), Times.Once);
        _reservationServiceMock.Verify(x => x.GetAvailability(It.IsAny<Product>(), It.IsAny<Customer>(),
            It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Once);
    }

    [TestMethod]
    public async Task DayProduct_ReturnsEachDateWithItsFirstAndLastEndDate()
    {
        GivenAvailability(new ReservationAvailableDate(new DateTime(2030, 3, 10), new DateTime(2030, 3, 11),
            new DateTime(2030, 3, 13), []));

        var dates = await GetAvailability();

        Assert.AreEqual(1, dates.GetArrayLength());
        CollectionAssert.AreEquivalent(new[] { "Date", "FirstEndDate", "LastEndDate" },
            dates[0].EnumerateObject().Select(x => x.Name).ToArray());
        Assert.AreEqual("2030-03-10", dates[0].GetProperty("Date").GetString());
        Assert.AreEqual("2030-03-11", dates[0].GetProperty("FirstEndDate").GetString());
        Assert.AreEqual("2030-03-13", dates[0].GetProperty("LastEndDate").GetString());
    }

    [TestMethod]
    public async Task HourProduct_ReturnsEachDateWithItsSlotsAtStoreTime()
    {
        _product.IntervalUnitId = IntervalUnit.Hour;
        GivenAvailability(new ReservationAvailableDate(new DateTime(2030, 3, 10), null, null, [
            new ReservationAvailableSlot("r1", new DateTime(2030, 3, 10, 8, 30, 0), "Room A", "1 hour")
        ]));

        var dates = await GetAvailability();

        Assert.AreEqual(1, dates.GetArrayLength());
        CollectionAssert.AreEquivalent(new[] { "Date", "Slots" },
            dates[0].EnumerateObject().Select(x => x.Name).ToArray());
        Assert.AreEqual("2030-03-10", dates[0].GetProperty("Date").GetString());
        var slot = dates[0].GetProperty("Slots")[0];
        Assert.AreEqual("r1", slot.GetProperty("Id").GetString());
        Assert.AreEqual("08:30", slot.GetProperty("Time").GetString());
        Assert.AreEqual("Room A", slot.GetProperty("Parameter").GetString());
        Assert.AreEqual("1 hour", slot.GetProperty("Duration").GetString());
    }
}
