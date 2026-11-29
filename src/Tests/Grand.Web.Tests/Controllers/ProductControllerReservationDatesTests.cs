using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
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
///     The reservation calendar asks for the free dates of one month. It reads only that month, and answers only for
///     a product the customer may see on the storefront.
/// </summary>
[TestClass]
public class ProductControllerReservationDatesTests
{
    private static readonly DateTime MonthStart = new(2030, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IAclService> _aclServiceMock = new();
    private readonly CatalogSettings _catalogSettings = new() { AllowViewUnpublishedProductPage = false };
    private readonly IList<ShoppingCartItem> _cart = new List<ShoppingCartItem>();
    private readonly ProductController _controller;
    private readonly Customer _customer = new() { Id = "c1" };
    private readonly Mock<IPermissionService> _permissionServiceMock = new();
    private readonly Product _product = new() { Id = "p1", Published = true, ProductTypeId = ProductType.Reservation };
    private readonly Mock<IProductReservationService> _reservationServiceMock = new();

    public ProductControllerReservationDatesTests()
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
        var shoppingCartServiceMock = new Mock<IShoppingCartService>();
        shoppingCartServiceMock.Setup(x => x.GetShoppingCart(_customer, "s1"))
            .ReturnsAsync(() => _cart);
        _reservationServiceMock
            .Setup(x => x.GetProductReservationsByProductId(It.IsAny<string>(), It.IsAny<bool?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>()))
            .ReturnsAsync(new PagedList<ProductReservation>());

        _controller = new ProductController(
            productServiceMock.Object,
            contextAccessorMock.Object,
            new Mock<IRequestTranslationService>().Object,
            new Mock<IRecentlyViewedProductsService>().Object,
            shoppingCartServiceMock.Object,
            _aclServiceMock.Object,
            _permissionServiceMock.Object,
            new Mock<IMediator>().Object,
            _catalogSettings,
            new CaptchaSettings(),
            new Mock<IGuestCustomerPersistence>().Object,
            new Mock<ILogger<ProductController>>().Object) {
            ControllerContext = new ControllerContext {
                HttpContext = new DefaultHttpContext { Request = { Method = "POST" } }
            }
        };
    }

    private void GivenMonthSlots(string? parameter, params ProductReservation[] slots)
    {
        _reservationServiceMock
            .Setup(x => x.GetProductReservationsByProductId("p1", true, MonthStart, MonthStart.AddMonths(1), 0,
                int.MaxValue, parameter))
            .ReturnsAsync(new PagedList<ProductReservation>(slots, 0, int.MaxValue));
    }

    private async Task<JsonElement> GetDates(string productId = "p1", int month = 3, int year = 2030,
        string? parameter = null)
    {
        var result = await _controller.GetDatesForMonth(productId, month, parameter, year,
            _reservationServiceMock.Object);
        var json = JsonSerializer.Serialize(((JsonResult)result).Value);
        return JsonDocument.Parse(json).RootElement;
    }

    private void AssertNoSlotQueried()
    {
        _reservationServiceMock.Verify(x => x.GetProductReservationsByProductId(It.IsAny<string>(),
            It.IsAny<bool?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>()),
            Times.Never);
    }

    [TestMethod]
    public async Task UnknownProduct_ReturnsNoDates()
    {
        var dates = await GetDates("unknown");

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNoSlotQueried();
    }

    [TestMethod]
    public async Task UnpublishedProduct_ReturnsNoDates()
    {
        _product.Published = false;

        var dates = await GetDates();

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNoSlotQueried();
    }

    [TestMethod]
    public async Task UnpublishedProduct_CatalogManagerPreviewGetsDates()
    {
        _product.Published = false;
        _permissionServiceMock.Setup(x => x.Authorize(StandardPermission.ManageProducts, _customer))
            .ReturnsAsync(true);
        GivenMonthSlots(null, new ProductReservation { Id = "r1", ProductId = "p1", Date = MonthStart.AddDays(2) });

        var dates = await GetDates();

        Assert.AreEqual(1, dates.GetArrayLength());
    }

    [TestMethod]
    public async Task ProductOutsideItsAvailabilityWindow_ReturnsNoDates()
    {
        _product.AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(-1);

        var dates = await GetDates();

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNoSlotQueried();
    }

    [TestMethod]
    public async Task ProductOutsideItsAvailabilityWindow_CatalogManagerPreviewGetsDates()
    {
        _product.AvailableStartDateTimeUtc = DateTime.UtcNow.AddDays(30);
        _permissionServiceMock.Setup(x => x.Authorize(StandardPermission.ManageProducts, _customer))
            .ReturnsAsync(true);
        GivenMonthSlots(null, new ProductReservation { Id = "r1", ProductId = "p1", Date = MonthStart.AddDays(2) });

        var dates = await GetDates();

        Assert.AreEqual(1, dates.GetArrayLength());
    }

    [TestMethod]
    public async Task ProductHiddenFromCustomerGroups_ReturnsNoDates()
    {
        _aclServiceMock.Setup(x => x.Authorize(_product, _customer)).Returns(false);

        var dates = await GetDates();

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNoSlotQueried();
    }

    [TestMethod]
    public async Task ProductNotInCurrentStore_ReturnsNoDates()
    {
        _aclServiceMock.Setup(x => x.Authorize(_product, "s1")).Returns(false);

        var dates = await GetDates();

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNoSlotQueried();
    }

    [TestMethod]
    public async Task InvalidMonth_ReturnsNoDates()
    {
        var dates = await GetDates(month: 13);

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNoSlotQueried();
    }

    [TestMethod]
    public async Task MonthInThePast_ReturnsNoDates()
    {
        var dates = await GetDates(month: 1, year: 2020);

        Assert.AreEqual(0, dates.GetArrayLength());
        AssertNoSlotQueried();
    }

    [TestMethod]
    public async Task CurrentMonth_QueriesFromNowToTheMonthEnd()
    {
        var now = DateTime.UtcNow;
        var nextMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);
        //a month that ends while the test runs has nothing left to query
        if (nextMonth - now < TimeSpan.FromMinutes(1))
            Assert.Inconclusive("The current month ends while the test runs.");

        await GetDates(month: now.Month, year: now.Year);

        _reservationServiceMock.Verify(x => x.GetProductReservationsByProductId("p1", true,
            It.Is<DateTime?>(from => from >= now && from <= DateTime.UtcNow), nextMonth, 0, int.MaxValue, null),
            Times.Once);
    }

    [TestMethod]
    public async Task ReturnsIdAndDateOfOneSlotPerDate_OfTheParameter_WithoutCartSlots()
    {
        var day = MonthStart.AddDays(4).AddHours(10);
        //the parameter is filtered in the query, so only its slots come back
        GivenMonthSlots("Room A",
            new ProductReservation { Id = "inCart", ProductId = "p1", Date = day.AddHours(-1), Parameter = "Room A" },
            new ProductReservation { Id = "r1", ProductId = "p1", Date = day, Parameter = "Room A", Resource = "x" },
            new ProductReservation { Id = "r2", ProductId = "p1", Date = day, Parameter = "Room A" });
        _cart.Add(new ShoppingCartItem { ReservationId = "inCart" });

        var dates = await GetDates(parameter: "Room A");

        Assert.AreEqual(1, dates.GetArrayLength());
        var slot = dates[0];
        CollectionAssert.AreEquivalent(new[] { "Id", "Date" },
            slot.EnumerateObject().Select(x => x.Name).ToArray());
        Assert.AreEqual("r1", slot.GetProperty("Id").GetString());
        Assert.AreEqual(day, slot.GetProperty("Date").GetDateTime().ToUniversalTime());
    }
}
