using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Web.AdminShared.Controllers;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Models.Orders;
using Grand.Web.Common.DataSource;
using Grand.Web.Common.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Linq.Expressions;

namespace Grand.Web.Admin.Tests.Controllers;

[TestClass]
public class BaseProductReservationControllerTests : ProductControllerTestsBase<BaseProductReservationControllerTests.TestProductReservationController>
{
    // BaseProductReservationController is abstract. This minimal subclass exists only so the actions under test
    // can be invoked directly.
    public class TestProductReservationController(
        IProductService productService,
        IRequestTranslationService translationService,
        IProductReservationService productReservationService,
        IEnumTranslationService enumTranslationService,
        IOrderService orderService,
        IAdminDataScope<Product> scope)
        : BaseProductReservationController(productService, translationService, productReservationService,
            enumTranslationService, orderService, scope);

    private readonly Mock<IOrderService> _orderServiceMock = new();

    protected override TestProductReservationController CreateController()
    {
        //slots shown in UTC unless a test gives the product another zone
        _productReservationServiceMock.Setup(s => s.GetTimeZone(It.IsAny<Product>())).ReturnsAsync(TimeZoneInfo.Utc);
        return new TestProductReservationController(
            _productServiceMock.Object,
            _translationServiceMock.Object,
            _productReservationServiceMock.Object,
            _enumTranslationServiceMock.Object,
            _orderServiceMock.Object,
            _scopeMock.Object);
    }

    private static ProductReservation NewReservation(string id, string productId, string orderId = "") =>
        new() { Id = id, ProductId = productId, OrderId = orderId, Date = DateTime.UtcNow };

    private void SearchReturns(params ProductReservation[] slots) =>
        _productReservationServiceMock
            .Setup(s => s.SearchProductReservations("p1", It.IsAny<DateTime?>(), It.IsAny<DateTime?>(),
                It.IsAny<ReservationState?>(), It.IsAny<string?>(), It.IsAny<string?>(), 0, 10))
            .ReturnsAsync(new PagedList<ProductReservation>(slots, 0, 10));

    private async Task<ProductModel.ReservationModel[]> ListRows(ProductModel.ReservationListModel? filter = null)
    {
        var result = await _controller.ListReservations(
            new DataSourceRequest { Page = 1, PageSize = 10 }, "p1", filter ?? new ProductModel.ReservationListModel());
        var gridModel = (DataSourceResult)((JsonResult)result).Value!;
        return ((IEnumerable<ProductModel.ReservationModel>)gridModel.Data!).ToArray();
    }

    private Product ViewableProduct()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.CanView(product)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(true);
        return product;
    }

    // --- ListReservations ----------------------------------------------------------------------------

    [TestMethod]
    public async Task ListReservations_ScopeDeniesAccess_ReturnsKendoGridError_DoesNotQuery()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.CanView(product)).ReturnsAsync(false);

        var result = await _controller.ListReservations(new DataSourceRequest(), "p1",
            new ProductModel.ReservationListModel());

        Assert.IsInstanceOfType<JsonResult>(result);
        _translationServiceMock.Verify(t => t.GetResource("Admin.Catalog.Products.Permissions"), Times.Once);
        _productReservationServiceMock.Verify(
            s => s.SearchProductReservations(It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(),
                It.IsAny<ReservationState?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(),
                It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public async Task ListReservations_ScopeGrantsAccess_ReturnsGrid()
    {
        ViewableProduct();
        SearchReturns(NewReservation("r1", "p1"));

        var rows = await ListRows();

        Assert.HasCount(1, rows);
    }

    [TestMethod]
    public async Task ListReservations_ShowsTheDateInStoreTime()
    {
        var product = ViewableProduct();
        _productReservationServiceMock.Setup(s => s.GetTimeZone(product))
            .ReturnsAsync(TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw"));
        var slot = NewReservation("r1", "p1");
        slot.Date = new DateTime(2030, 1, 6, 23, 0, 0, DateTimeKind.Utc);
        SearchReturns(slot);

        var row = (await ListRows()).Single();

        Assert.AreEqual(new DateTime(2030, 1, 7), row.Date);
        Assert.AreEqual(DateTimeKind.Unspecified, row.Date.Kind);
    }

    [TestMethod]
    public async Task ListReservations_Filters_PassesTheStoreDaysAndCriteria()
    {
        var product = ViewableProduct();
        _productReservationServiceMock.Setup(s => s.GetTimeZone(product))
            .ReturnsAsync(TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw"));
        SearchReturns();

        await ListRows(new ProductModel.ReservationListModel {
            SearchFrom = new DateTime(2030, 1, 7, 15, 0, 0),
            SearchTo = new DateTime(2030, 1, 8),
            SearchState = (int)ReservationState.Held,
            SearchResource = " Tent 1 ",
            SearchParameter = "Room A"
        });

        //from the store's midnight of the first day to the one after the last day
        _productReservationServiceMock.Verify(s => s.SearchProductReservations("p1",
            new DateTime(2030, 1, 6, 23, 0, 0, DateTimeKind.Utc), new DateTime(2030, 1, 8, 23, 0, 0, DateTimeKind.Utc),
            ReservationState.Held, "Tent 1", "Room A", 0, 10), Times.Once);
    }

    [TestMethod]
    public async Task ListReservations_NoFilters_SearchesEverySlot()
    {
        ViewableProduct();
        SearchReturns();

        await ListRows();

        _productReservationServiceMock.Verify(
            s => s.SearchProductReservations("p1", null, null, null, null, null, 0, 10), Times.Once);
    }

    [TestMethod]
    public async Task ListReservations_ShowsTheStateTheOrderNumberAndTheHoldExpiry()
    {
        ViewableProduct();
        var booked = NewReservation("booked", "p1", "order1");
        var held = NewReservation("held", "p1");
        held.HeldUntilUtc = new DateTime(2099, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var expired = NewReservation("expired", "p1");
        expired.HeldUntilUtc = DateTime.UtcNow.AddMinutes(-1);
        SearchReturns(booked, held, expired);
        _orderServiceMock.Setup(s => s.GetOrdersByIds(new[] { "order1" }))
            .ReturnsAsync([new Grand.Domain.Orders.Order { Id = "order1", OrderNumber = 42 }]);

        var rows = (await ListRows()).ToDictionary(x => x.ReservationId!);

        Assert.AreEqual((int)ReservationState.Booked, rows["booked"].State);
        Assert.AreEqual(42, rows["booked"].OrderNumber);
        Assert.AreEqual((int)ReservationState.Held, rows["held"].State);
        Assert.AreEqual(new DateTime(2099, 1, 1, 10, 0, 0), rows["held"].HeldUntil);
        //a hold that ended leaves the slot free for anyone
        Assert.AreEqual((int)ReservationState.Free, rows["expired"].State);
        Assert.IsNull(rows["expired"].HeldUntil);
        Assert.IsNull(rows["expired"].OrderNumber);
    }

    [TestMethod]
    public async Task ListReservations_NoBookedSlot_DoesNotLookUpOrders()
    {
        ViewableProduct();
        SearchReturns(NewReservation("r1", "p1"));

        await ListRows();

        _orderServiceMock.Verify(s => s.GetOrdersByIds(It.IsAny<string[]>()), Times.Never);
    }

    // A product shared with other stores opens read-only on Store: the tab loads, but the
    // reservations (other stores' orders) are not listed.
    [TestMethod]
    public async Task ListReservations_ViewableButNotOwned_ReturnsEmptyGrid_DoesNotQuery()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.CanView(product)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(false);

        var result = await _controller.ListReservations(
            new DataSourceRequest { Page = 1, PageSize = 10 }, "p1", new ProductModel.ReservationListModel());

        var gridModel = (result as JsonResult)?.Value as DataSourceResult;
        Assert.IsNotNull(gridModel);
        Assert.AreEqual(0, gridModel.Total);
        _translationServiceMock.Verify(t => t.GetResource(It.IsAny<string>()), Times.Never);
        _productReservationServiceMock.Verify(
            s => s.SearchProductReservations(It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(),
                It.IsAny<ReservationState?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(),
                It.IsAny<int>()), Times.Never);
    }

    // --- GenerateCalendar ------------------------------------------------------------------------------

    private static ProductModel.GenerateCalendarModel ValidCalendarModel() => new() {
        StartDate = new DateTime(2026, 1, 1),
        EndDate = new DateTime(2026, 1, 3),
        StartTime = new DateTime(2026, 1, 1, 8, 0, 0),
        EndTime = new DateTime(2026, 1, 1, 18, 30, 0),
        Quantity = 3,
        Resource = "room1",
        Parameter = "beginner",
        // 2026-01-01 is a Thursday.
        Thursday = true,
        Saturday = true
    };

    private static object? JsonProperty(IActionResult result, string name)
    {
        var value = ((JsonResult)result).Value!;
        return value.GetType().GetProperty(name)?.GetValue(value);
    }

    private Product AccessibleProduct(IntervalUnit unit = IntervalUnit.Day, int interval = 1)
    {
        var product = new Product { Id = "p1", IntervalUnitId = unit, Interval = interval };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(true);
        return product;
    }

    private void GenerationReturns(ReservationCalendarResult result) =>
        _productReservationServiceMock
            .Setup(s => s.GenerateCalendar(It.IsAny<Product>(), It.IsAny<ReservationCalendarPlan>()))
            .ReturnsAsync(result);

    [TestMethod]
    public async Task GenerateCalendar_MissingProduct_Throws()
    {
        _productServiceMock.Setup(p => p.GetProductById("missing")).ReturnsAsync((Product?)null);

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => _controller.GenerateCalendar("missing", ValidCalendarModel()));
    }

    [TestMethod]
    public async Task GenerateCalendar_ScopeDeniesAccess_ReturnsErrorsJson_DoesNotGenerate()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(false);

        var result = await _controller.GenerateCalendar("p1", ValidCalendarModel());

        Assert.IsInstanceOfType<JsonResult>(result);
        _translationServiceMock.Verify(t => t.GetResource("Admin.Catalog.Products.Permissions"), Times.Once);
        _productReservationServiceMock.Verify(
            s => s.GenerateCalendar(It.IsAny<Product>(), It.IsAny<ReservationCalendarPlan>()), Times.Never);
    }

    [TestMethod]
    public async Task GenerateCalendar_InvalidModelState_ReturnsTheErrors_DoesNotGenerate()
    {
        AccessibleProduct();
        _controller.ModelState.AddModelError("StartDate", "Enter the start date.");
        _controller.ModelState.AddModelError("Monday", "Select a day.");

        var result = await _controller.GenerateCalendar("p1", ValidCalendarModel());

        CollectionAssert.AreEquivalent(new[] { "Enter the start date.", "Select a day." },
            ((string)JsonProperty(result, "errors")!).Split('\n'));
        _productReservationServiceMock.Verify(
            s => s.GenerateCalendar(It.IsAny<Product>(), It.IsAny<ReservationCalendarPlan>()), Times.Never);
    }

    [TestMethod]
    public async Task GenerateCalendar_ProductWithoutInterval_ReturnsTheError_DoesNotGenerate()
    {
        AccessibleProduct(IntervalUnit.Hour, interval: 0);
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Fields.Calendar.Interval.Positive"))
            .Returns("positive");

        var result = await _controller.GenerateCalendar("p1", ValidCalendarModel());

        Assert.AreEqual("positive", JsonProperty(result, "errors"));
        _productReservationServiceMock.Verify(
            s => s.GenerateCalendar(It.IsAny<Product>(), It.IsAny<ReservationCalendarPlan>()), Times.Never);
    }

    [TestMethod]
    public async Task GenerateCalendar_LimitReached_ReturnsTheLimit()
    {
        AccessibleProduct();
        GenerationReturns(new ReservationCalendarResult(0, 0, LimitReached: true));
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.LimitReached"))
            .Returns("more than {0}");

        var result = await _controller.GenerateCalendar("p1", ValidCalendarModel());

        Assert.AreEqual($"more than {ReservationCalendarPlan.MaxSlots}", JsonProperty(result, "errors"));
    }

    [TestMethod]
    public async Task GenerateCalendar_Generated_ReportsTheCounts_LeavesTheProduct()
    {
        AccessibleProduct();
        GenerationReturns(new ReservationCalendarResult(5, 2));
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.Generated"))
            .Returns("{0} new, {1} skipped");

        var result = await _controller.GenerateCalendar("p1", ValidCalendarModel());

        Assert.AreEqual(true, JsonProperty(result, "success"));
        Assert.AreEqual("5 new, 2 skipped", JsonProperty(result, "message"));
        //the interval and its unit are saved with the product, not by the generator
        _productServiceMock.Verify(s => s.UpdateProduct(It.IsAny<Product>()), Times.Never);
        _productServiceMock.Verify(
            s => s.UpdateProductField(It.IsAny<Product>(), It.IsAny<Expression<Func<Product, int>>>(), It.IsAny<int>()),
            Times.Never);
    }

    [TestMethod]
    public async Task GenerateCalendar_Valid_PassesTheFormWithTheIntervalOfTheProduct()
    {
        AccessibleProduct(IntervalUnit.Hour, interval: 2);
        ReservationCalendarPlan? plan = null;
        _productReservationServiceMock
            .Setup(s => s.GenerateCalendar(It.IsAny<Product>(), It.IsAny<ReservationCalendarPlan>()))
            .Callback<Product, ReservationCalendarPlan>((_, p) => plan = p)
            .ReturnsAsync(new ReservationCalendarResult(1, 0));
        _enumTranslationServiceMock.Setup(e => e.GetTranslationEnum(IntervalUnit.Hour)).Returns("Hour");

        await _controller.GenerateCalendar("p1", ValidCalendarModel());

        Assert.IsNotNull(plan);
        Assert.AreEqual(new DateTime(2026, 1, 1), plan.StartDate);
        Assert.AreEqual(new DateTime(2026, 1, 3), plan.EndDate);
        Assert.AreEqual(new TimeSpan(8, 0, 0), plan.StartTime);
        Assert.AreEqual(new TimeSpan(18, 30, 0), plan.EndTime);
        Assert.AreEqual(IntervalUnit.Hour, plan.IntervalUnit);
        Assert.AreEqual(2, plan.Interval);
        CollectionAssert.AreEquivalent(new[] { DayOfWeek.Thursday, DayOfWeek.Saturday }, plan.WeekDays.ToArray());
        Assert.AreEqual(3, plan.Quantity);
        Assert.AreEqual("room1", plan.Resource);
        Assert.AreEqual("beginner", plan.Parameter);
        Assert.AreEqual("2 Hour", plan.Duration);
    }

    // --- ClearCalendar ----------------------------------------------------------------------------------

    [TestMethod]
    public async Task ClearCalendar_MissingProduct_Throws()
    {
        _productServiceMock.Setup(p => p.GetProductById("missing")).ReturnsAsync((Product?)null);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => _controller.ClearCalendar("missing"));
    }

    [TestMethod]
    public async Task ClearCalendar_ScopeDeniesAccess_ReturnsErrorsJson_DoesNotDelete()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(false);
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Permissions")).Returns("denied");

        var result = await _controller.ClearCalendar("p1");

        Assert.AreEqual("denied", JsonProperty(result, "errors"));
        _productReservationServiceMock.Verify(
            s => s.DeleteProductReservation(It.IsAny<ProductReservation>()), Times.Never);
    }

    [TestMethod]
    public async Task ClearCalendar_ScopeGrantsAccess_DeletesAllReservations()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(true);
        var reservation = NewReservation("r1", "p1");
        _productReservationServiceMock
            .Setup(s => s.GetProductReservationsByProductId("p1", true, null, null))
            .ReturnsAsync(new PagedList<ProductReservation>(new List<ProductReservation> { reservation }, 0, int.MaxValue));
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.Deleted")).Returns("{0} deleted");

        var result = await _controller.ClearCalendar("p1");

        Assert.AreEqual(true, JsonProperty(result, "success"));
        Assert.AreEqual("1 deleted", JsonProperty(result, "message"));
        _productReservationServiceMock.Verify(s => s.DeleteProductReservation(reservation), Times.Once);
    }

    // --- ClearOld ---------------------------------------------------------------------------------------

    [TestMethod]
    public async Task ClearOld_MissingProduct_Throws()
    {
        _productServiceMock.Setup(p => p.GetProductById("missing")).ReturnsAsync((Product?)null);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => _controller.ClearOld("missing"));
    }

    [TestMethod]
    public async Task ClearOld_ScopeDeniesAccess_ReturnsErrorsJson_DoesNotDelete()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(false);
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Permissions")).Returns("denied");

        var result = await _controller.ClearOld("p1");

        Assert.AreEqual("denied", JsonProperty(result, "errors"));
        _productReservationServiceMock.Verify(
            s => s.DeleteProductReservation(It.IsAny<ProductReservation>()), Times.Never);
    }

    [TestMethod]
    public async Task ClearOld_ScopeGrantsAccess_DeletesOnlyPastReservations()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(true);
        var oldReservation = new ProductReservation { Id = "old", ProductId = "p1", Date = DateTime.UtcNow.AddDays(-1) };
        var before = DateTime.UtcNow;
        //the database returns only the vacant slots before now
        _productReservationServiceMock
            .Setup(s => s.GetProductReservationsByProductId("p1", true, null,
                It.Is<DateTime?>(to => to >= before && to <= DateTime.UtcNow), 0, int.MaxValue, null))
            .ReturnsAsync(new PagedList<ProductReservation>(
                new List<ProductReservation> { oldReservation }, 0, int.MaxValue));

        var result = await _controller.ClearOld("p1");

        Assert.IsInstanceOfType<JsonResult>(result);
        _productReservationServiceMock.Verify(s => s.DeleteProductReservation(oldReservation), Times.Once);
    }

    // --- DeleteSelectedReservations ----------------------------------------------------------------------

    private void DeletingReturns(int deleted) =>
        _productReservationServiceMock
            .Setup(s => s.DeleteVacantReservations("p1", It.IsAny<IList<string>>()))
            .ReturnsAsync(deleted);

    [TestMethod]
    public async Task DeleteSelectedReservations_MissingProduct_Throws()
    {
        _productServiceMock.Setup(p => p.GetProductById("missing")).ReturnsAsync((Product?)null);

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => _controller.DeleteSelectedReservations("missing", ["r1"]));
    }

    [TestMethod]
    public async Task DeleteSelectedReservations_ScopeDeniesAccess_ReturnsErrorsJson_DoesNotDelete()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(false);
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Permissions")).Returns("denied");

        var result = await _controller.DeleteSelectedReservations("p1", ["r1"]);

        Assert.AreEqual("denied", JsonProperty(result, "errors"));
        _productReservationServiceMock.Verify(
            s => s.DeleteVacantReservations(It.IsAny<string>(), It.IsAny<IList<string>>()), Times.Never);
    }

    // the access check covers the posted product only, so the slots are deleted for it alone: a slot of
    // another product among the ids is left to the service's product filter
    [TestMethod]
    public async Task DeleteSelectedReservations_DeletesForTheCheckedProductOnly_EachIdOnce()
    {
        AccessibleProduct();
        DeletingReturns(2);

        await _controller.DeleteSelectedReservations("p1", ["r1", "r2", "r1"]);

        _productReservationServiceMock.Verify(s => s.DeleteVacantReservations("p1",
            It.Is<IList<string>>(ids => ids.SequenceEqual(new[] { "r1", "r2" }))), Times.Once);
    }

    [TestMethod]
    public async Task DeleteSelectedReservations_SomeNotDeleted_SaysTheBookedStay()
    {
        AccessibleProduct();
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.Deleted")).Returns("{0} deleted");
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.ProductReservations.CantDeleteWithOrder"))
            .Returns("booked");
        DeletingReturns(2);

        var result = await _controller.DeleteSelectedReservations("p1", ["free", "held", "booked"]);

        Assert.AreEqual(true, JsonProperty(result, "success"));
        Assert.AreEqual("2 deleted", JsonProperty(result, "message"));
        Assert.AreEqual("booked", JsonProperty(result, "errors"));
    }

    [TestMethod]
    public async Task DeleteSelectedReservations_AllDeleted_ReportsNoError()
    {
        AccessibleProduct();
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.Deleted")).Returns("{0} deleted");
        DeletingReturns(1);

        var result = await _controller.DeleteSelectedReservations("p1", ["r1"]);

        Assert.AreEqual("1 deleted", JsonProperty(result, "message"));
        Assert.IsNull(JsonProperty(result, "errors"));
    }

    // --- Block / UnblockSelectedReservations ------------------------------------------------------------

    private void BlockingReturns(int blocked) =>
        _productReservationServiceMock
            .Setup(s => s.BlockReservations("p1", It.IsAny<IList<string>>(), It.IsAny<string>()))
            .ReturnsAsync(blocked);

    [TestMethod]
    public async Task BlockSelectedReservations_MissingProduct_Throws()
    {
        _productServiceMock.Setup(p => p.GetProductById("missing")).ReturnsAsync((Product?)null);

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => _controller.BlockSelectedReservations("missing", ["r1"], "Repair"));
    }

    [TestMethod]
    public async Task BlockSelectedReservations_ScopeDeniesAccess_ReturnsErrorsJson_DoesNotBlock()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(false);
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Permissions")).Returns("denied");

        var result = await _controller.BlockSelectedReservations("p1", ["r1"], "Repair");

        Assert.AreEqual("denied", JsonProperty(result, "errors"));
        _productReservationServiceMock.Verify(s => s.BlockReservations(It.IsAny<string>(),
            It.IsAny<IList<string>>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("  ")]
    public async Task BlockSelectedReservations_BlankNote_RefusedDoesNotBlock(string? note)
    {
        AccessibleProduct();
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.BlockedNote.Required"))
            .Returns("note required");

        var result = await _controller.BlockSelectedReservations("p1", ["r1"], note);

        Assert.AreEqual("note required", JsonProperty(result, "errors"));
        _productReservationServiceMock.Verify(s => s.BlockReservations(It.IsAny<string>(),
            It.IsAny<IList<string>>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task BlockSelectedReservations_NoteTooLong_RefusedDoesNotBlock()
    {
        AccessibleProduct();
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.BlockedNote.TooLong"))
            .Returns("at most {0}");

        var result = await _controller.BlockSelectedReservations("p1", ["r1"], new string('x', 401));

        Assert.AreEqual("at most 400", JsonProperty(result, "errors"));
        _productReservationServiceMock.Verify(s => s.BlockReservations(It.IsAny<string>(),
            It.IsAny<IList<string>>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task BlockSelectedReservations_BlocksForTheCheckedProductOnly_TrimmedNote_EachIdOnce()
    {
        AccessibleProduct();
        BlockingReturns(2);

        await _controller.BlockSelectedReservations("p1", ["r1", "r2", "r1"], "  Repair ");

        _productReservationServiceMock.Verify(s => s.BlockReservations("p1",
            It.Is<IList<string>>(ids => ids.SequenceEqual(new[] { "r1", "r2" })), "Repair"), Times.Once);
    }

    [TestMethod]
    public async Task BlockSelectedReservations_SomeNotBlocked_SaysHowMany()
    {
        AccessibleProduct();
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.Blocked")).Returns("{0} blocked");
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.CantBlockSome"))
            .Returns("{0} not blocked");
        BlockingReturns(1);

        var result = await _controller.BlockSelectedReservations("p1", ["free", "booked", "deleted"], "Repair");

        Assert.AreEqual(true, JsonProperty(result, "success"));
        Assert.AreEqual("1 blocked", JsonProperty(result, "message"));
        Assert.AreEqual("2 not blocked", JsonProperty(result, "errors"));
    }

    [TestMethod]
    public async Task UnblockSelectedReservations_ScopeDeniesAccess_ReturnsErrorsJson_DoesNotUnblock()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(false);
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Permissions")).Returns("denied");

        var result = await _controller.UnblockSelectedReservations("p1", ["r1"]);

        Assert.AreEqual("denied", JsonProperty(result, "errors"));
        _productReservationServiceMock.Verify(
            s => s.UnblockReservations(It.IsAny<string>(), It.IsAny<IList<string>>()), Times.Never);
    }

    [TestMethod]
    public async Task UnblockSelectedReservations_UnblocksForTheCheckedProductOnly()
    {
        AccessibleProduct();
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.Unblocked")).Returns("{0} unblocked");
        _productReservationServiceMock.Setup(s => s.UnblockReservations("p1", It.IsAny<IList<string>>())).ReturnsAsync(1);

        var result = await _controller.UnblockSelectedReservations("p1", ["r1", "r1"]);

        Assert.AreEqual(true, JsonProperty(result, "success"));
        Assert.AreEqual("1 unblocked", JsonProperty(result, "message"));
        _productReservationServiceMock.Verify(s => s.UnblockReservations("p1",
            It.Is<IList<string>>(ids => ids.SequenceEqual(new[] { "r1" }))), Times.Once);
    }

    [TestMethod]
    public async Task ClearCalendar_KeepsBlockedSlots_SaysHowMany()
    {
        AccessibleProduct();
        var free = NewReservation("free", "p1");
        var blocked = NewReservation("blocked", "p1");
        blocked.IsBlocked = true;
        blocked.BlockedNote = "Repair";
        _productReservationServiceMock
            .Setup(s => s.GetProductReservationsByProductId("p1", true, null, null, 0, int.MaxValue, null))
            .ReturnsAsync(new PagedList<ProductReservation>(new List<ProductReservation> { free, blocked }, 0, int.MaxValue));
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.Deleted")).Returns("{0} deleted");
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.Calendar.BlockedKept")).Returns("{0} kept");

        var result = await _controller.ClearCalendar("p1");

        Assert.AreEqual("1 deleted\n1 kept", JsonProperty(result, "message"));
        _productReservationServiceMock.Verify(s => s.DeleteProductReservation(free), Times.Once);
        _productReservationServiceMock.Verify(s => s.DeleteProductReservation(blocked), Times.Never);
    }

    [TestMethod]
    public async Task ClearOld_DeletesPastBlockedSlots()
    {
        AccessibleProduct();
        var blocked = NewReservation("blocked", "p1");
        blocked.IsBlocked = true;
        blocked.BlockedNote = "Repair";
        _productReservationServiceMock
            .Setup(s => s.GetProductReservationsByProductId("p1", true, null, It.IsAny<DateTime?>(), 0, int.MaxValue,
                null))
            .ReturnsAsync(new PagedList<ProductReservation>(new List<ProductReservation> { blocked }, 0, int.MaxValue));

        await _controller.ClearOld("p1");

        _productReservationServiceMock.Verify(s => s.DeleteProductReservation(blocked), Times.Once);
    }

    [TestMethod]
    public async Task ListReservations_ShowsBlockedStateAndNote()
    {
        ViewableProduct();
        var blocked = NewReservation("blocked", "p1");
        blocked.IsBlocked = true;
        blocked.BlockedNote = "Repair";
        SearchReturns(blocked);

        var row = (await ListRows()).Single();

        Assert.AreEqual((int)ReservationState.Blocked, row.State);
        Assert.AreEqual("Repair", row.BlockedNote);
    }

    // the clearing actions delete slots: POST only, so the antiforgery token is checked
    [TestMethod]
    [DataRow(nameof(BaseProductReservationController.ClearCalendar))]
    [DataRow(nameof(BaseProductReservationController.ClearOld))]
    [DataRow(nameof(BaseProductReservationController.DeleteSelectedReservations))]
    [DataRow(nameof(BaseProductReservationController.BlockSelectedReservations))]
    [DataRow(nameof(BaseProductReservationController.UnblockSelectedReservations))]
    public void DeletingActions_ArePostOnly(string action)
    {
        var method = typeof(BaseProductReservationController).GetMethod(action)!;

        Assert.IsNotNull(method.GetCustomAttributes(typeof(HttpPostAttribute), true).SingleOrDefault());
    }

    // --- ProductReservationDelete ------------------------------------------------------------------------

    [TestMethod]
    public async Task ProductReservationDelete_MissingProduct_Throws()
    {
        _productServiceMock.Setup(p => p.GetProductById("missing")).ReturnsAsync((Product?)null);
        var model = new ProductModel.ReservationModel { ProductId = "missing", ReservationId = "r1" };

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => _controller.ProductReservationDelete(model));
    }

    [TestMethod]
    public async Task ProductReservationDelete_ScopeDeniesAccess_ReturnsKendoGridError_DoesNotDelete()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(false);
        var model = new ProductModel.ReservationModel { ProductId = "p1", ReservationId = "r1" };

        var result = await _controller.ProductReservationDelete(model);

        Assert.IsInstanceOfType<JsonResult>(result);
        _translationServiceMock.Verify(t => t.GetResource("Admin.Catalog.Products.Permissions"), Times.Once);
        _productReservationServiceMock.Verify(
            s => s.DeleteProductReservation(It.IsAny<ProductReservation>()), Times.Never);
    }

    // Regression guard for a real cross-product IDOR found in Store's and Vendor's original code: the
    // access check ran against model.ProductId while the delete ran against model.ReservationId, with no
    // check that the two referred to the same product. A caller with access to *any* product could pass
    // that product's id for the access check while supplying the ReservationId of a reservation belonging
    // to a different, unowned product, deleting it.
    [TestMethod]
    public async Task ProductReservationDelete_ReservationBelongsToDifferentProduct_ReturnsKendoGridError_DoesNotDelete()
    {
        var ownedProduct = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(ownedProduct);
        _scopeMock.Setup(s => s.HasAccess(ownedProduct)).ReturnsAsync(true);
        var foreignReservation = NewReservation("r1", "p2");
        _productReservationServiceMock.Setup(s => s.GetProductReservation("r1")).ReturnsAsync(foreignReservation);
        var model = new ProductModel.ReservationModel { ProductId = "p1", ReservationId = "r1" };

        var result = await _controller.ProductReservationDelete(model);

        Assert.IsInstanceOfType<JsonResult>(result);
        _translationServiceMock.Verify(t => t.GetResource("Admin.Catalog.Products.Permissions"), Times.Once);
        _productReservationServiceMock.Verify(
            s => s.DeleteProductReservation(It.IsAny<ProductReservation>()), Times.Never);
    }

    [TestMethod]
    public async Task ProductReservationDelete_ReservationHasOrder_ReturnsErrorsJson_DoesNotDelete()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(true);
        var reservation = NewReservation("r1", "p1", "order1");
        _productReservationServiceMock.Setup(s => s.GetProductReservation("r1")).ReturnsAsync(reservation);
        var model = new ProductModel.ReservationModel { ProductId = "p1", ReservationId = "r1" };

        var result = await _controller.ProductReservationDelete(model);

        var json = result as JsonResult;
        Assert.IsNotNull(json);
        var gridModel = json.Value as Grand.Web.Common.DataSource.DataSourceResult;
        Assert.IsNotNull(gridModel);
        Assert.IsNotNull(gridModel.Errors);
        _translationServiceMock.Verify(t => t.GetResource("Admin.Catalog.ProductReservations.CantDeleteWithOrder"), Times.Once);
        _productReservationServiceMock.Verify(
            s => s.DeleteProductReservation(It.IsAny<ProductReservation>()), Times.Never);
    }

    [TestMethod]
    public async Task ProductReservationDelete_ScopeGrantsAccess_SameProduct_Deletes()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(true);
        var reservation = NewReservation("r1", "p1");
        _productReservationServiceMock.Setup(s => s.GetProductReservation("r1")).ReturnsAsync(reservation);
        var model = new ProductModel.ReservationModel { ProductId = "p1", ReservationId = "r1" };

        var result = await _controller.ProductReservationDelete(model);

        Assert.IsInstanceOfType<JsonResult>(result);
        _productReservationServiceMock.Verify(s => s.DeleteProductReservation(reservation), Times.Once);
    }

    [TestMethod]
    public async Task ProductReservationDelete_ReservationNotFound_ReturnsEmptyJson_NoOp()
    {
        var product = new Product { Id = "p1" };
        _productServiceMock.Setup(p => p.GetProductById("p1")).ReturnsAsync(product);
        _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(true);
        _productReservationServiceMock.Setup(s => s.GetProductReservation("missing")).ReturnsAsync((ProductReservation?)null);
        var model = new ProductModel.ReservationModel { ProductId = "p1", ReservationId = "missing" };

        var result = await _controller.ProductReservationDelete(model);

        Assert.IsInstanceOfType<JsonResult>(result);
        _productReservationServiceMock.Verify(
            s => s.DeleteProductReservation(It.IsAny<ProductReservation>()), Times.Never);
    }
}
