using Grand.Business.Core.Commands.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Pdf;
using Grand.Domain.Common;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Shipping;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.AdminShared.Controllers;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Orders;
using Grand.Web.Common.DataSource;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Grand.Web.Common.Localization;

namespace Grand.Web.Admin.Tests.Controllers;

[TestClass]
public class BaseShipmentControllerTests
{
    // BaseShipmentController is abstract; minimal subclass so actions can be invoked directly.
    private class TestShipmentController(
        IShipmentViewModelService shipmentViewModelService,
        IOrderService orderService,
        IRequestTranslationService translationService,
        IContextAccessor contextAccessor,
        IPdfService pdfService,
        IShipmentService shipmentService,
        IDateTimeService dateTimeService,
        IMediator mediator,
        IAdminDataScope<Shipment> scope,
        IAdminDataScope<Order> orderScope,
        ILogger<BaseShipmentController> logger)
        : BaseShipmentController(shipmentViewModelService, orderService, translationService,
            contextAccessor, pdfService, shipmentService, dateTimeService, mediator, scope, orderScope, logger)
    {
        public Task<Access<Shipment>> LoadAuthorizedShipmentPublic(string id) =>
            LoadAuthorizedShipment(id);
    }

    private TestShipmentController _controller;
    private Mock<IShipmentViewModelService> _shipmentViewModelServiceMock;
    private Mock<IOrderService> _orderServiceMock;
    private Mock<IShipmentService> _shipmentServiceMock;
    private Mock<IAdminDataScope<Shipment>> _scopeMock;
    private Mock<IAdminDataScope<Order>> _orderScopeMock;
    private Mock<IMediator> _mediatorMock;
    private Mock<IPdfService> _pdfServiceMock;
    private Mock<IRequestTranslationService> _translationServiceMock;
    private readonly Mock<ILogger<BaseShipmentController>> _loggerMock = new();

    public BaseShipmentControllerTests()
    {
        _shipmentViewModelServiceMock = new Mock<IShipmentViewModelService>();
        _shipmentViewModelServiceMock.Setup(v => v.PrepareShipmentUnits(It.IsAny<Shipment>())).ReturnsAsync([]);
        _orderServiceMock = new Mock<IOrderService>();
        _shipmentServiceMock = new Mock<IShipmentService>();
        _scopeMock = new Mock<IAdminDataScope<Shipment>>();
        _scopeMock.Setup(s => s.DefaultStoreId).Returns((string?)null);
        _scopeMock.Setup(s => s.DefaultVendorId).Returns((string?)null);
        _orderScopeMock = new Mock<IAdminDataScope<Order>>();
        _orderScopeMock.Setup(s => s.HasAccess(It.IsAny<Order>())).ReturnsAsync(true);

        _translationServiceMock = new Mock<IRequestTranslationService>();
        _translationServiceMock.Setup(t => t.GetResource(It.IsAny<string>())).Returns("resource");
        var translationServiceMock = _translationServiceMock;
        var contextAccessorMock = new Mock<IContextAccessor>();
        var workContextMock = new Mock<IWorkContext>();
        workContextMock.Setup(w => w.WorkingLanguage).Returns(new Language { Id = "lang-1" });
        contextAccessorMock.Setup(c => c.WorkContext).Returns(workContextMock.Object);
        _pdfServiceMock = new Mock<IPdfService>();
        var dateTimeServiceMock = new Mock<IDateTimeService>();
        _mediatorMock = new Mock<IMediator>();

        _controller = new TestShipmentController(
            _shipmentViewModelServiceMock.Object,
            _orderServiceMock.Object,
            translationServiceMock.Object,
            contextAccessorMock.Object,
            _pdfServiceMock.Object,
            _shipmentServiceMock.Object,
            dateTimeServiceMock.Object,
            _mediatorMock.Object,
            _scopeMock.Object,
            _orderScopeMock.Object,
            _loggerMock.Object);

        var httpContext = new DefaultHttpContext();
        var loggerFactoryMock = new Mock<ILoggerFactory>();
        loggerFactoryMock.Setup(l => l.CreateLogger(It.IsAny<string>())).Returns(new Mock<ILogger>().Object);
        var urlHelperFactoryMock = new Mock<IUrlHelperFactory>();
        urlHelperFactoryMock.Setup(f => f.GetUrlHelper(It.IsAny<ActionContext>())).Returns(new Mock<IUrlHelper>().Object);
        var requestServicesMock = new Mock<IServiceProvider>();
        requestServicesMock.Setup(s => s.GetService(typeof(ILoggerFactory))).Returns(loggerFactoryMock.Object);
        requestServicesMock.Setup(s => s.GetService(typeof(IUrlHelperFactory))).Returns(urlHelperFactoryMock.Object);
        httpContext.RequestServices = requestServicesMock.Object;
        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        _controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
    }

    [TestMethod]
    public async Task List_ReturnsViewWithPreparedModel()
    {
        var model = new ShipmentListModel();
        _shipmentViewModelServiceMock.Setup(v => v.PrepareShipmentListModel()).ReturnsAsync(model);

        var result = await _controller.List();

        var viewResult = result as ViewResult;
        Assert.IsNotNull(viewResult);
        Assert.AreSame(model, viewResult.Model);
        _shipmentViewModelServiceMock.Verify(v => v.PrepareShipmentListModel(), Times.Once);
    }

    [TestMethod]
    public async Task ShipmentListSelect_GlobalScope_DoesNotForceStoreOrVendorId()
    {
        _scopeMock.Setup(s => s.DefaultStoreId).Returns((string?)null);
        _scopeMock.Setup(s => s.DefaultVendorId).Returns((string?)null);
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipments(It.IsAny<ShipmentListModel>(), 1, 10))
            .ReturnsAsync((Enumerable.Empty<Shipment>(), 0));

        var model = new ShipmentListModel { StoreId = "submitted-store", VendorId = "submitted-vendor" };
        await _controller.ShipmentListSelect(new DataSourceRequest { Page = 1, PageSize = 10 }, model);

        Assert.AreEqual("submitted-store", model.StoreId);
        Assert.AreEqual("submitted-vendor", model.VendorId);
    }

    [TestMethod]
    public async Task ShipmentListSelect_StoreScope_ForcesStoreId()
    {
        _scopeMock.Setup(s => s.DefaultStoreId).Returns("store-1");
        _scopeMock.Setup(s => s.DefaultVendorId).Returns((string?)null);
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipments(It.IsAny<ShipmentListModel>(), 1, 10))
            .ReturnsAsync((Enumerable.Empty<Shipment>(), 0));

        var model = new ShipmentListModel { StoreId = "attacker-supplied" };
        await _controller.ShipmentListSelect(new DataSourceRequest { Page = 1, PageSize = 10 }, model);

        Assert.AreEqual("store-1", model.StoreId);
    }

    [TestMethod]
    public async Task ShipmentListSelect_VendorScope_ForcesVendorId()
    {
        _scopeMock.Setup(s => s.DefaultStoreId).Returns((string?)null);
        _scopeMock.Setup(s => s.DefaultVendorId).Returns("vendor-1");
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipments(It.IsAny<ShipmentListModel>(), 1, 10))
            .ReturnsAsync((Enumerable.Empty<Shipment>(), 0));

        var model = new ShipmentListModel { VendorId = "attacker-supplied" };
        await _controller.ShipmentListSelect(new DataSourceRequest { Page = 1, PageSize = 10 }, model);

        Assert.AreEqual("vendor-1", model.VendorId);
    }

    [TestMethod]
    public async Task ShipmentsByOrder_FiltersToAccessibleShipmentsOnly()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);

        var accessibleShipment = new Shipment { Id = "s1", OrderId = "o1", CreatedOnUtc = DateTime.UtcNow };
        var deniedShipment = new Shipment { Id = "s2", OrderId = "o1", CreatedOnUtc = DateTime.UtcNow.AddMinutes(1) };
        _shipmentServiceMock.Setup(s => s.GetShipmentsByOrder("o1"))
            .ReturnsAsync((IList<Shipment>)new List<Shipment> { accessibleShipment, deniedShipment });

        _scopeMock.Setup(s => s.HasAccess(accessibleShipment)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.HasAccess(deniedShipment)).ReturnsAsync(false);

        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipmentModel(accessibleShipment, false, false))
            .ReturnsAsync(new ShipmentModel { Id = "s1" });

        var result = await _controller.ShipmentsByOrder("o1", new DataSourceRequest());

        var jsonResult = result as JsonResult;
        Assert.IsNotNull(jsonResult);
        var gridModel = jsonResult.Value as DataSourceResult;
        Assert.IsNotNull(gridModel);
        Assert.AreEqual(1, gridModel.Total);
        var data = gridModel.Data as List<ShipmentModel>;
        Assert.IsNotNull(data);
        Assert.AreEqual(1, data.Count);
        Assert.AreEqual("s1", data[0].Id);
        _shipmentViewModelServiceMock.Verify(v => v.PrepareShipmentModel(deniedShipment, false, false), Times.Never);
    }

    [TestMethod]
    public async Task ShipmentsItemsByShipmentId_DeniedAccess_Throws()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(false);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _controller.ShipmentsItemsByShipmentId("s1", new DataSourceRequest()));
    }

    [TestMethod]
    public async Task AddShipmentGet_OrderNotFound_RedirectsToList()
    {
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync((Order?)null);

        var result = await _controller.AddShipment("o1");

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("List", redirect.ActionName);
        _shipmentViewModelServiceMock.Verify(v => v.PrepareShipmentModel(It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task AddShipmentGet_OrderDenied_RedirectsToList()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _orderScopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.AddShipment("o1");

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("List", redirect.ActionName);
        _shipmentViewModelServiceMock.Verify(v => v.PrepareShipmentModel(It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task AddShipmentGet_OrderAwaitingApproval_RefusesAndRedirectsToOrder()
    {
        var order = new Order { Id = "o1", OrderStatusId = (int)OrderStatusSystem.AwaitingApproval };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);

        var result = await _controller.AddShipment("o1");

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("Edit", redirect.ActionName);
        Assert.AreEqual("Order", redirect.ControllerName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("o1", redirect.RouteValues["id"]);
        _translationServiceMock.Verify(t => t.GetResource("Admin.Orders.Shipments.OrderAwaitsApproval"), Times.Once);
        _shipmentViewModelServiceMock.Verify(v => v.PrepareShipmentModel(It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task AddShipmentPost_CancellationInterrupted_RefusesWithoutShipment()
    {
        var order = new Order {
            Id = "o1", OrderStatusId = (int)OrderStatusSystem.Processing, CancellationStartedOnUtc = DateTime.UtcNow
        };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);

        var result = await _controller.AddShipment(new AddShipmentModel { OrderId = "o1" }, false);

        Assert.AreEqual("Edit", (result as RedirectToActionResult)?.ActionName);
        _translationServiceMock.Verify(t => t.GetResource("Admin.Orders.CancellationUnfinished"), Times.Once);
        _shipmentServiceMock.Verify(s => s.InsertShipment(It.IsAny<Shipment>()), Times.Never);
    }

    [TestMethod]
    public async Task AddShipmentPost_OrderAwaitingApproval_RefusesWithoutShipment()
    {
        var order = new Order { Id = "o1", OrderStatusId = (int)OrderStatusSystem.AwaitingApproval };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.FilterOrderItems(It.IsAny<IEnumerable<OrderItem>>()))
            .Returns((IEnumerable<OrderItem> items) => items);
        var shipment = new Shipment { Id = "s1", ShipmentItems = { new ShipmentItem() } };
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipment(order, It.IsAny<IEnumerable<OrderItem>>(), It.IsAny<AddShipmentModel>()))
            .ReturnsAsync((shipment, (double?)1));
        _shipmentViewModelServiceMock.Setup(v => v.ValidStockShipment(shipment)).ReturnsAsync((true, ""));

        var result = await _controller.AddShipment(new AddShipmentModel { OrderId = "o1" }, false);

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("Edit", redirect.ActionName);
        Assert.AreEqual("Order", redirect.ControllerName);
        _translationServiceMock.Verify(t => t.GetResource("Admin.Orders.Shipments.OrderAwaitsApproval"), Times.Once);
        _shipmentServiceMock.Verify(s => s.InsertShipment(It.IsAny<Shipment>()), Times.Never);
        _orderServiceMock.Verify(s => s.InsertOrderNote(It.IsAny<OrderNote>()), Times.Never);
    }

    [TestMethod]
    public async Task AddShipmentPost_UnitErrors_ShipmentNotInserted()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.FilterOrderItems(It.IsAny<IEnumerable<OrderItem>>()))
            .Returns((IEnumerable<OrderItem> items) => items);
        var shipment = new Shipment { Id = "s1", ShipmentItems = { new ShipmentItem() } };
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipment(order, It.IsAny<IEnumerable<OrderItem>>(), It.IsAny<AddShipmentModel>()))
            .ReturnsAsync((shipment, (double?)1));
        _shipmentViewModelServiceMock.Setup(v => v.ValidStockShipment(shipment)).ReturnsAsync((true, ""));
        _shipmentViewModelServiceMock.Setup(v => v.PrepareShipmentUnits(shipment))
            .ReturnsAsync(["p: serial number in another warehouse"]);

        var result = await _controller.AddShipment(new AddShipmentModel { OrderId = "o1" }, false);

        Assert.AreEqual("AddShipment", (result as RedirectToActionResult)?.ActionName);
        _shipmentServiceMock.Verify(s => s.InsertShipment(It.IsAny<Shipment>()), Times.Never);
    }

    [TestMethod]
    public async Task AddShipmentPost_NoItemsSelected_ShowsErrorAndRedirects()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _orderScopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.FilterOrderItems(It.IsAny<IEnumerable<OrderItem>>()))
            .Returns((IEnumerable<OrderItem> items) => items);

        var emptyShipment = new Shipment { Id = "s1" };
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipment(order, It.IsAny<IEnumerable<OrderItem>>(), It.IsAny<AddShipmentModel>()))
            .ReturnsAsync((emptyShipment, (double?)null));

        var model = new AddShipmentModel { OrderId = "o1" };
        var result = await _controller.AddShipment(model, false);

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("AddShipment", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("o1", redirect.RouteValues["orderId"]);
        _shipmentServiceMock.Verify(s => s.InsertShipment(It.IsAny<Shipment>()), Times.Never);
        _shipmentViewModelServiceMock.Verify(v => v.ValidStockShipment(It.IsAny<Shipment>()), Times.Never);
    }

    [TestMethod]
    public async Task AddShipmentPost_OutOfStock_ShowsErrorAndRedirects()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _orderScopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.FilterOrderItems(It.IsAny<IEnumerable<OrderItem>>()))
            .Returns((IEnumerable<OrderItem> items) => items);

        var shipment = new Shipment { Id = "s1" };
        shipment.ShipmentItems.Add(new ShipmentItem { OrderItemId = "oi1" });
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipment(order, It.IsAny<IEnumerable<OrderItem>>(), It.IsAny<AddShipmentModel>()))
            .ReturnsAsync((shipment, (double?)10));
        _shipmentViewModelServiceMock
            .Setup(v => v.ValidStockShipment(shipment))
            .ReturnsAsync((false, "Out of stock"));

        var model = new AddShipmentModel { OrderId = "o1" };
        var result = await _controller.AddShipment(model, false);

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("AddShipment", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("o1", redirect.RouteValues["orderId"]);
        _shipmentServiceMock.Verify(s => s.InsertShipment(It.IsAny<Shipment>()), Times.Never);
    }

    [TestMethod]
    public async Task AddShipmentPost_Success_ContinueEditing_RedirectsToShipmentDetails()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _orderScopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.FilterOrderItems(It.IsAny<IEnumerable<OrderItem>>()))
            .Returns((IEnumerable<OrderItem> items) => items);

        var shipment = new Shipment { Id = "s1" };
        shipment.ShipmentItems.Add(new ShipmentItem { OrderItemId = "oi1" });
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipment(order, It.IsAny<IEnumerable<OrderItem>>(), It.IsAny<AddShipmentModel>()))
            .ReturnsAsync((shipment, (double?)10));
        _shipmentViewModelServiceMock
            .Setup(v => v.ValidStockShipment(shipment))
            .ReturnsAsync((true, ""));

        var model = new AddShipmentModel { OrderId = "o1" };
        var result = await _controller.AddShipment(model, true);

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("ShipmentDetails", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("s1", redirect.RouteValues["id"]);
        Assert.AreEqual(10, shipment.TotalWeight);
        _shipmentServiceMock.Verify(s => s.InsertShipment(shipment), Times.Once);
        _orderServiceMock.Verify(s => s.InsertOrderNote(It.Is<OrderNote>(n => n.OrderId == "o1")), Times.Once);
    }

    [TestMethod]
    public async Task AddShipmentPost_Success_NotContinueEditing_RedirectsToList()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _orderScopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.FilterOrderItems(It.IsAny<IEnumerable<OrderItem>>()))
            .Returns((IEnumerable<OrderItem> items) => items);

        var shipment = new Shipment { Id = "s1" };
        shipment.ShipmentItems.Add(new ShipmentItem { OrderItemId = "oi1" });
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipment(order, It.IsAny<IEnumerable<OrderItem>>(), It.IsAny<AddShipmentModel>()))
            .ReturnsAsync((shipment, (double?)10));
        _shipmentViewModelServiceMock
            .Setup(v => v.ValidStockShipment(shipment))
            .ReturnsAsync((true, ""));

        var model = new AddShipmentModel { OrderId = "o1" };
        var result = await _controller.AddShipment(model, false);

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("List", redirect.ActionName);
        _shipmentServiceMock.Verify(s => s.InsertShipment(shipment), Times.Once);
    }

    [TestMethod]
    public async Task AddShipmentPost_FiltersOrderItemsThroughScope()
    {
        var itemKept = new OrderItem { Id = "oi1" };
        var itemFiltered = new OrderItem { Id = "oi2" };
        var order = new Order { Id = "o1" };
        order.OrderItems.Add(itemKept);
        order.OrderItems.Add(itemFiltered);
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _orderScopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);

        var filtered = new List<OrderItem> { itemKept };
        _scopeMock.Setup(s => s.FilterOrderItems(order.OrderItems)).Returns(filtered);

        var shipment = new Shipment { Id = "s1" };
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipment(order, filtered, It.IsAny<AddShipmentModel>()))
            .ReturnsAsync((shipment, (double?)null));

        var model = new AddShipmentModel { OrderId = "o1" };
        await _controller.AddShipment(model, false);

        _scopeMock.Verify(s => s.FilterOrderItems(order.OrderItems), Times.Once);
        _shipmentViewModelServiceMock.Verify(
            v => v.PrepareShipment(order, filtered, It.IsAny<AddShipmentModel>()), Times.Once);
    }

    [TestMethod]
    public async Task ShipmentDetails_Denied_RedirectsToList()
    {
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync((Shipment?)null);

        var result = await _controller.ShipmentDetails("s1");

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("List", redirect.ActionName);
    }

    [TestMethod]
    public async Task ShipmentDetails_Authorized_ReturnsViewWithModel()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);

        var model = new ShipmentModel { Id = "s1" };
        _shipmentViewModelServiceMock.Setup(v => v.PrepareShipmentModel(shipment, true, true)).ReturnsAsync(model);

        var result = await _controller.ShipmentDetails("s1");

        var viewResult = result as ViewResult;
        Assert.IsNotNull(viewResult);
        Assert.AreSame(model, viewResult.Model);
    }

    [TestMethod]
    public async Task DeleteShipment_Authorized_DeletesAndAddsOrderNote()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1", ShipmentNumber = 5 };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);

        var result = await _controller.DeleteShipment("s1");

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("Edit", redirect.ActionName);
        Assert.AreEqual("Order", redirect.ControllerName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("o1", redirect.RouteValues["Id"]);
        _shipmentServiceMock.Verify(s => s.DeleteShipment(shipment), Times.Once);
        _orderServiceMock.Verify(s => s.InsertOrderNote(It.Is<OrderNote>(n => n.OrderId == "o1")), Times.Once);
    }

    [TestMethod]
    public async Task SetTrackingNumber_Denied_RedirectsToList()
    {
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync((Shipment?)null);

        var result = await _controller.SetTrackingNumber(new ShipmentTrackingModel("s1", "TRACK1"));

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("List", redirect.ActionName);
        _shipmentServiceMock.Verify(s => s.UpdateShipment(It.IsAny<Shipment>()), Times.Never);
    }

    [TestMethod]
    public async Task SetTrackingNumber_Authorized_UpdatesShipment()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        var result = await _controller.SetTrackingNumber(new ShipmentTrackingModel("s1", "TRACK1"));

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("ShipmentDetails", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("s1", redirect.RouteValues["id"]);
        Assert.AreEqual("TRACK1", shipment.TrackingNumber);
        _shipmentServiceMock.Verify(s => s.UpdateShipment(shipment), Times.Once);
    }

    [TestMethod]
    public async Task SetShipmentAdminComment_Authorized_UpdatesShipment()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        var result = await _controller.SetShipmentAdminComment(new ShipmentAdminCommentModel("s1", "a comment"));

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("ShipmentDetails", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("s1", redirect.RouteValues["id"]);
        Assert.AreEqual("a comment", shipment.AdminComment);
        _shipmentServiceMock.Verify(s => s.UpdateShipment(shipment), Times.Once);
    }

    [TestMethod]
    public async Task SetAsShipped_MediatorThrows_ShowsErrorAndRedirects()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        _mediatorMock.Setup(m => m.Send(It.IsAny<ShipCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Exception("boom"));

        var result = await _controller.SetAsShipped(new ShipmentInfoModel("s1", "", "", null, null));

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("ShipmentDetails", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("s1", redirect.RouteValues["id"]);
    }

    [TestMethod]
    public async Task SetAsShipped_Success_RedirectsToShipmentDetails()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        _mediatorMock.Setup(m => m.Send(It.IsAny<ShipCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _controller.SetAsShipped(new ShipmentInfoModel("s1", "", "", null, null));

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("ShipmentDetails", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("s1", redirect.RouteValues["id"]);
        _mediatorMock.Verify(m => m.Send(It.Is<ShipCommand>(c => c.Shipment == shipment && c.NotifyCustomer), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task EditShippedDate_MissingDate_ShowsErrorAndRedirects()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        var result = await _controller.EditShippedDate(new ShipmentShippedDateModel("s1", null));

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("ShipmentDetails", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("s1", redirect.RouteValues["id"]);
        _shipmentServiceMock.Verify(s => s.UpdateShipment(It.IsAny<Shipment>()), Times.Never);
    }

    [TestMethod]
    public async Task EditShippedDate_ValidDate_UpdatesAndRedirects()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        var shippedDate = DateTime.UtcNow;
        var result = await _controller.EditShippedDate(new ShipmentShippedDateModel("s1", shippedDate));

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("ShipmentDetails", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("s1", redirect.RouteValues["id"]);
        Assert.AreEqual(shippedDate, shipment.ShippedDateUtc);
        _shipmentServiceMock.Verify(s => s.UpdateShipment(shipment), Times.Once);
    }

    [TestMethod]
    public async Task SetAsDelivered_Success_RedirectsToShipmentDetails()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        _mediatorMock.Setup(m => m.Send(It.IsAny<DeliveryCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _controller.SetAsDelivered(new ShipmentInfoModel("s1", "", "", null, null));

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("ShipmentDetails", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("s1", redirect.RouteValues["id"]);
        _mediatorMock.Verify(m => m.Send(It.Is<DeliveryCommand>(c => c.Shipment == shipment && c.NotifyCustomer), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task EditDeliveryDate_ValidDate_UpdatesAndRedirects()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        var deliveryDate = DateTime.UtcNow;
        var result = await _controller.EditDeliveryDate(new ShipmentDeliveryDateModel("s1", deliveryDate));

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("ShipmentDetails", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("s1", redirect.RouteValues["id"]);
        Assert.AreEqual(deliveryDate, shipment.DeliveryDateUtc);
        _shipmentServiceMock.Verify(s => s.UpdateShipment(shipment), Times.Once);
    }

    [TestMethod]
    public async Task PdfPackagingSlip_Denied_RedirectsToList()
    {
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync((Shipment?)null);

        var result = await _controller.PdfPackagingSlip("s1");

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("List", redirect.ActionName);
        _orderServiceMock.Verify(s => s.GetOrderById(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task PdfPackagingSlipAll_NoShipments_ShowsErrorAndRedirects()
    {
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipments(It.IsAny<ShipmentListModel>(), 1, 100))
            .ReturnsAsync((Enumerable.Empty<Shipment>(), 0));

        var result = await _controller.PdfPackagingSlipAll(new ShipmentListModel());

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("List", redirect.ActionName);
    }

    [TestMethod]
    public async Task PdfPackagingSlipAll_ForcesStoreAndVendorIdConditionally()
    {
        _scopeMock.Setup(s => s.DefaultStoreId).Returns("store-1");
        _scopeMock.Setup(s => s.DefaultVendorId).Returns("vendor-1");
        _shipmentViewModelServiceMock
            .Setup(v => v.PrepareShipments(It.IsAny<ShipmentListModel>(), 1, 100))
            .ReturnsAsync((Enumerable.Empty<Shipment>(), 0));

        var model = new ShipmentListModel { StoreId = "attacker-store", VendorId = "attacker-vendor" };
        await _controller.PdfPackagingSlipAll(model);

        Assert.AreEqual("store-1", model.StoreId);
        Assert.AreEqual("vendor-1", model.VendorId);
    }

    [TestMethod]
    public async Task PdfPackagingSlipSelected_PassesTheRequestAbortedToken()
    {
        var shipment = new Shipment { Id = "s1" };
        _shipmentServiceMock
            .Setup(s => s.GetShipmentsByIds(new[] { "s1" }))
            .ReturnsAsync((IList<Shipment>)new List<Shipment> { shipment });
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);
        using var requestAborted = new CancellationTokenSource();
        _controller.HttpContext.RequestAborted = requestAborted.Token;

        await _controller.PdfPackagingSlipSelected("s1");

        _pdfServiceMock.Verify(
            p => p.PrintPackagingSlipsToPdf(It.IsAny<Stream>(), It.IsAny<IList<Shipment>>(), It.IsAny<string>(),
                requestAborted.Token), Times.Once);
    }

    [TestMethod]
    public async Task PdfPackagingSlipSelected_FiltersToAccessibleShipments()
    {
        var accessibleShipment = new Shipment { Id = "s1" };
        var deniedShipment = new Shipment { Id = "s2" };
        _shipmentServiceMock
            .Setup(s => s.GetShipmentsByIds(new[] { "s1", "s2" }))
            .ReturnsAsync((IList<Shipment>)new List<Shipment> { accessibleShipment, deniedShipment });
        _scopeMock.Setup(s => s.HasAccess(accessibleShipment)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.HasAccess(deniedShipment)).ReturnsAsync(false);

        var result = await _controller.PdfPackagingSlipSelected("s1,s2");

        var fileResult = result as FileContentResult;
        Assert.IsNotNull(fileResult);
        Assert.AreEqual("packagingslips.pdf", fileResult.FileDownloadName);
        _scopeMock.Verify(s => s.HasAccess(accessibleShipment), Times.Once);
        _scopeMock.Verify(s => s.HasAccess(deniedShipment), Times.Once);
        _pdfServiceMock.Verify(
            p => p.PrintPackagingSlipsToPdf(
                It.IsAny<Stream>(),
                It.Is<IList<Shipment>>(list => list.Count == 1 && list.Contains(accessibleShipment) && !list.Contains(deniedShipment)),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task SetAsShippedSelected_FiltersToAccessibleShipments_LogsAndReportsPerItemExceptions()
    {
        var accessibleShipment1 = new Shipment { Id = "s1", ShipmentNumber = 11 };
        var accessibleShipment2 = new Shipment { Id = "s2" };
        var deniedShipment = new Shipment { Id = "s3" };
        _shipmentServiceMock
            .Setup(s => s.GetShipmentsByIds(new[] { "s1", "s2", "s3" }))
            .ReturnsAsync((IList<Shipment>)new List<Shipment> { accessibleShipment1, accessibleShipment2, deniedShipment });
        _scopeMock.Setup(s => s.HasAccess(accessibleShipment1)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.HasAccess(accessibleShipment2)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.HasAccess(deniedShipment)).ReturnsAsync(false);

        var exception = new Exception("boom");
        _mediatorMock
            .Setup(m => m.Send(It.Is<ShipCommand>(c => c.Shipment == accessibleShipment1), It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception);
        _mediatorMock
            .Setup(m => m.Send(It.Is<ShipCommand>(c => c.Shipment == accessibleShipment2), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _scopeMock.Setup(s => s.ResourceKeyPrefix).Returns("Admin");
        _translationServiceMock.Setup(t => t.GetResource("Admin.Orders.Shipments.SelectedNotUpdated"))
            .Returns("Not updated: {0}");

        var result = await _controller.SetAsShippedSelected(new List<string> { "s1", "s2", "s3" });

        var jsonResult = result as JsonResult;
        Assert.IsNotNull(jsonResult);
        //the shipments that failed reach the admin and the log; the others are updated
        Assert.AreEqual("Not updated: 11 (boom)", (jsonResult.Value as DataSourceResult)?.Errors);
        _loggerMock.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), exception,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        _mediatorMock.Verify(m => m.Send(It.Is<ShipCommand>(c => c.Shipment == accessibleShipment1), It.IsAny<CancellationToken>()), Times.Once);
        _mediatorMock.Verify(m => m.Send(It.Is<ShipCommand>(c => c.Shipment == accessibleShipment2), It.IsAny<CancellationToken>()), Times.Once);
        _mediatorMock.Verify(m => m.Send(It.Is<ShipCommand>(c => c.Shipment == deniedShipment), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task SetAsDeliveredSelected_FiltersToAccessibleShipments()
    {
        var accessibleShipment = new Shipment { Id = "s1", ShippedDateUtc = DateTime.UtcNow };
        var deniedShipment = new Shipment { Id = "s2", ShippedDateUtc = DateTime.UtcNow };
        _shipmentServiceMock
            .Setup(s => s.GetShipmentsByIds(new[] { "s1", "s2" }))
            .ReturnsAsync((IList<Shipment>)new List<Shipment> { accessibleShipment, deniedShipment });
        _scopeMock.Setup(s => s.HasAccess(accessibleShipment)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.HasAccess(deniedShipment)).ReturnsAsync(false);

        _mediatorMock
            .Setup(m => m.Send(It.IsAny<DeliveryCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await _controller.SetAsDeliveredSelected(new List<string> { "s1", "s2" });

        var jsonResult = result as JsonResult;
        Assert.IsNotNull(jsonResult);
        _mediatorMock.Verify(m => m.Send(It.Is<DeliveryCommand>(c => c.Shipment == accessibleShipment), It.IsAny<CancellationToken>()), Times.Once);
        _mediatorMock.Verify(m => m.Send(It.Is<DeliveryCommand>(c => c.Shipment == deniedShipment), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task SetAsShippedSelected_AllShipped_AnswersSuccess_AndLeavesShippedOnesOut()
    {
        var pending = new Shipment { Id = "s1" };
        var shipped = new Shipment { Id = "s2", ShippedDateUtc = DateTime.UtcNow };
        _shipmentServiceMock
            .Setup(s => s.GetShipmentsByIds(new[] { "s1", "s2" }))
            .ReturnsAsync((IList<Shipment>)new List<Shipment> { pending, shipped });
        _scopeMock.Setup(s => s.HasAccess(It.IsAny<Shipment>())).ReturnsAsync(true);
        _mediatorMock.Setup(m => m.Send(It.IsAny<ShipCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _controller.SetAsShippedSelected(new List<string> { "s1", "s2" });

        //a shipment shipped already is refused by the command, so it is no failure to report
        Assert.AreEqual(new { Result = true }.ToString(), (result as JsonResult)?.Value?.ToString());
        _mediatorMock.Verify(m => m.Send(It.Is<ShipCommand>(c => c.Shipment == shipped), It.IsAny<CancellationToken>()), Times.Never);
        _loggerMock.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
    }

    [TestMethod]
    public async Task SetAsDeliveredSelected_CommandFails_LogsAndReportsTheShipment()
    {
        var notShipped = new Shipment { Id = "s1" };
        var delivered = new Shipment { Id = "s2", ShippedDateUtc = DateTime.UtcNow, DeliveryDateUtc = DateTime.UtcNow };
        var failing = new Shipment { Id = "s3", ShipmentNumber = 13, ShippedDateUtc = DateTime.UtcNow };
        _shipmentServiceMock
            .Setup(s => s.GetShipmentsByIds(new[] { "s1", "s2", "s3" }))
            .ReturnsAsync((IList<Shipment>)new List<Shipment> { notShipped, delivered, failing });
        _scopeMock.Setup(s => s.HasAccess(It.IsAny<Shipment>())).ReturnsAsync(true);
        _scopeMock.Setup(s => s.ResourceKeyPrefix).Returns("Vendor");
        _translationServiceMock.Setup(t => t.GetResource("Vendor.Orders.Shipments.SelectedNotUpdated"))
            .Returns("Failed: {0}");
        var exception = new Exception("Order cannot be loaded");
        _mediatorMock.Setup(m => m.Send(It.IsAny<DeliveryCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception);

        var result = await _controller.SetAsDeliveredSelected(new List<string> { "s1", "s2", "s3" });

        Assert.AreEqual("Failed: 13 (Order cannot be loaded)", ((result as JsonResult)?.Value as DataSourceResult)?.Errors);
        _mediatorMock.Verify(m => m.Send(It.IsAny<DeliveryCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        _loggerMock.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), exception,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [TestMethod]
    public async Task ShipmentNotesSelect_Denied_Throws()
    {
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync((Shipment?)null);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _controller.ShipmentNotesSelect("s1", new DataSourceRequest()));
    }

    [TestMethod]
    public async Task ShipmentNotesSelect_Authorized_ReturnsNotes()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        var notes = new List<ShipmentModel.ShipmentNote> { new() { Id = "n1" } };
        _shipmentViewModelServiceMock.Setup(v => v.PrepareShipmentNotes(shipment)).ReturnsAsync(notes);

        var result = await _controller.ShipmentNotesSelect("s1", new DataSourceRequest());

        var jsonResult = result as JsonResult;
        Assert.IsNotNull(jsonResult);
        var gridModel = jsonResult.Value as DataSourceResult;
        Assert.IsNotNull(gridModel);
        Assert.AreEqual(1, gridModel.Total);
        Assert.AreSame(notes, gridModel.Data);
    }

    [TestMethod]
    public async Task ShipmentNoteAdd_Denied_ReturnsResultFalse()
    {
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync((Shipment?)null);

        var result = await _controller.ShipmentNoteAdd("s1", "download-1", true, "hello");

        var jsonResult = result as JsonResult;
        Assert.IsNotNull(jsonResult);
        var value = jsonResult.Value;
        Assert.IsNotNull(value);
        var resultProperty = value.GetType().GetProperty("Result");
        Assert.IsNotNull(resultProperty);
        Assert.AreEqual(false, resultProperty.GetValue(value));
        _shipmentViewModelServiceMock.Verify(
            v => v.InsertShipmentNote(It.IsAny<Shipment>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ShipmentNoteAdd_Authorized_PassesDownloadIdThrough()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);
        _shipmentViewModelServiceMock.Setup(v => v.InsertShipmentNote(shipment, "download-1", true, "hello"))
            .ReturnsAsync(true);

        var result = await _controller.ShipmentNoteAdd("s1", "download-1", true, "hello");

        var jsonResult = result as JsonResult;
        Assert.IsNotNull(jsonResult);
        var value = jsonResult.Value;
        Assert.IsNotNull(value);
        var resultProperty = value.GetType().GetProperty("Result");
        Assert.IsNotNull(resultProperty);
        Assert.AreEqual(true, resultProperty.GetValue(value));
        _shipmentViewModelServiceMock.Verify(
            v => v.InsertShipmentNote(shipment, "download-1", true, "hello"), Times.Once);
    }

    [TestMethod]
    public async Task ShipmentNoteAdd_FileOfAnotherShipment_ReturnsResultFalse()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        //the view-model service refuses the download: it was not uploaded for this shipment
        var result = await _controller.ShipmentNoteAdd("s1", "download-x", true, "hello");

        var value = (result as JsonResult)!.Value;
        Assert.IsNotNull(value);
        Assert.AreEqual(false, value.GetType().GetProperty("Result")!.GetValue(value));
    }

    [TestMethod]
    public async Task ShipmentNoteDelete_Denied_Throws()
    {
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync((Shipment?)null);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _controller.ShipmentNoteDelete("n1", "s1"));
    }

    [TestMethod]
    public async Task ShipmentNoteDelete_Authorized_DeletesNote()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        var result = await _controller.ShipmentNoteDelete("n1", "s1");

        var jsonResult = result as JsonResult;
        Assert.IsNotNull(jsonResult);
        Assert.AreEqual("", jsonResult.Value);
        _shipmentViewModelServiceMock.Verify(v => v.DeleteShipmentNote(shipment, "n1"), Times.Once);
    }

    [TestMethod]
    public async Task EditUserFields_Denied_RedirectsToList_UpdateShipmentNeverCalled()
    {
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync((Shipment?)null);

        var result = await _controller.EditUserFields("s1", new ShipmentModel { Id = "s1" });

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("List", redirect.ActionName);
        _shipmentServiceMock.Verify(s => s.UpdateShipment(It.IsAny<Shipment>()), Times.Never);
    }

    [TestMethod]
    public async Task EditUserFields_Authorized_UpdatesUserFieldsAndRedirectsToShipmentDetails()
    {
        var shipment = new Shipment { Id = "s1", OrderId = "o1" };
        _shipmentServiceMock.Setup(s => s.GetShipmentById("s1")).ReturnsAsync(shipment);
        _scopeMock.Setup(s => s.HasAccess(shipment)).ReturnsAsync(true);

        var userFields = new List<UserField> { new() { Key = "k1", Value = "v1" } };
        var model = new ShipmentModel { Id = "s1", UserFields = userFields };

        // SaveSelectedTabIndex() reads Request.Form; give it a well-formed empty form body.
        _controller.ControllerContext.HttpContext.Request.ContentType = "application/x-www-form-urlencoded";

        var result = await _controller.EditUserFields("s1", model);

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("ShipmentDetails", redirect.ActionName);
        Assert.IsNotNull(redirect.RouteValues);
        Assert.AreEqual("s1", redirect.RouteValues["id"]);
        Assert.AreSame(userFields, shipment.UserFields);
        _shipmentServiceMock.Verify(s => s.UpdateShipment(shipment), Times.Once);
    }
}
