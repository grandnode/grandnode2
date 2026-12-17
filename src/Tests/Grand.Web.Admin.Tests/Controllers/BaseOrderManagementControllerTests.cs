using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Pdf;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Media;
using Grand.Domain.Orders;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.AdminShared.Controllers;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Orders;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Controllers;

[TestClass]
public class BaseOrderManagementControllerTests
{
    private class TestOrderManagementController(
        IOrderViewModelService orderViewModelService,
        IOrderService orderService,
        IOrderStatusService orderStatusService,
        ITranslationService translationService,
        IContextAccessor contextAccessor,
        IPdfService pdfService,
        IMediator mediator,
        IAdminDataScope<Order> scope)
        : BaseOrderManagementController(orderViewModelService, orderService, orderStatusService,
            translationService, contextAccessor, pdfService, mediator, scope);

    private TestOrderManagementController _controller;
    private Mock<IOrderService> _orderServiceMock;
    private Mock<IOrderViewModelService> _orderViewModelServiceMock;
    private Mock<IMediator> _mediatorMock;
    private Mock<IAdminDataScope<Order>> _scopeMock;

    [TestInitialize]
    public void Setup()
    {
        _orderServiceMock = new Mock<IOrderService>();
        _orderViewModelServiceMock = new Mock<IOrderViewModelService>();
        _mediatorMock = new Mock<IMediator>();
        _scopeMock = new Mock<IAdminDataScope<Order>>();

        var translationServiceMock = new Mock<ITranslationService>();
        translationServiceMock.Setup(t => t.GetResource(It.IsAny<string>())).Returns("resource");

        _controller = new TestOrderManagementController(
            _orderViewModelServiceMock.Object, _orderServiceMock.Object,
            new Mock<IOrderStatusService>().Object, translationServiceMock.Object,
            new Mock<IContextAccessor>().Object, new Mock<IPdfService>().Object,
            _mediatorMock.Object, _scopeMock.Object);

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
    public async Task CancelOrder_ScopeDenies_RedirectsToList_NoCommandSent()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.CancelOrder("o1");

        Assert.AreEqual("List", (result as RedirectToActionResult)?.ActionName);
        _mediatorMock.Verify(m => m.Send(It.IsAny<CancelOrderCommand>(), default), Times.Never);
    }

    [TestMethod]
    public async Task CancelOrder_Authorized_SendsCancelCommand_RedirectsToEdit()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);
        _mediatorMock.Setup(m => m.Send(It.IsAny<CanCancelOrderQuery>(), default)).ReturnsAsync(true);

        var result = await _controller.CancelOrder("o1");

        var redirect = result as RedirectToActionResult;
        Assert.AreEqual("Edit", redirect?.ActionName);
        _mediatorMock.Verify(m => m.Send(
            It.Is<CancelOrderCommand>(c => c.Order == order && c.NotifyCustomer), default), Times.Once);
    }

    [TestMethod]
    public async Task CancelOrder_NotCancellable_RedirectsToEdit_NoCommandSent()
    {
        //only a pending order may be cancelled; the action no longer trusts the button being hidden
        var order = new Order { Id = "o1", OrderStatusId = (int)OrderStatusSystem.Complete };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);
        _mediatorMock.Setup(m => m.Send(It.IsAny<CanCancelOrderQuery>(), default)).ReturnsAsync(false);

        var result = await _controller.CancelOrder("o1");

        Assert.AreEqual("Edit", (result as RedirectToActionResult)?.ActionName);
        _mediatorMock.Verify(m => m.Send(It.IsAny<CancelOrderCommand>(), default), Times.Never);
    }

    [TestMethod]
    public async Task ChangeOrderStatus_ScopeDenies_RedirectsToList_NoUpdate()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.ChangeOrderStatus("o1", new OrderModel { OrderStatusId = 30 });

        Assert.AreEqual("List", (result as RedirectToActionResult)?.ActionName);
        _orderServiceMock.Verify(s => s.UpdateOrder(It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task Delete_ScopeDenies_RedirectsToList_NoDeleteCommand()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.Delete(new OrderDeleteModel("o1"));

        Assert.AreEqual("List", (result as RedirectToActionResult)?.ActionName);
        _mediatorMock.Verify(m => m.Send(It.IsAny<DeleteOrderCommand>(), default), Times.Never);
    }

    [TestMethod]
    public async Task Delete_Authorized_ValidModel_SendsDeleteCommand()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);

        var result = await _controller.Delete(new OrderDeleteModel("o1"));

        Assert.AreEqual("List", (result as RedirectToActionResult)?.ActionName);
        _mediatorMock.Verify(m => m.Send(
            It.Is<DeleteOrderCommand>(c => c.Order == order), default), Times.Once);
    }

    [TestMethod]
    public async Task EditOrderTotals_ScopeDenies_RedirectsToList_NoUpdate()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.EditOrderTotals("o1", new OrderModel());

        Assert.AreEqual("List", (result as RedirectToActionResult)?.ActionName);
        _orderServiceMock.Verify(s => s.UpdateOrder(It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task EditOrderTotals_Authorized_UpdatesOrderAndInsertsNote()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);

        var model = new OrderModel { OrderTotalValue = 99.0, CurrencyRate = 1.0 };
        var result = await _controller.EditOrderTotals("o1", model);

        Assert.AreEqual("o1", (result as RedirectToActionResult)?.RouteValues["id"]);
        Assert.AreEqual(99.0, order.OrderTotal);
        _orderServiceMock.Verify(s => s.InsertOrderNote(It.Is<OrderNote>(n => n.Note == "Order totals have been edited")), Times.Once);
    }

    [TestMethod]
    public async Task SaveOrderItem_ScopeDenies_RedirectsToList_NoCommandSent()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.SaveOrderItem("o1", new OrderItemsModel(new List<OrderItemModel>(), "i1"));

        Assert.AreEqual("List", (result as RedirectToActionResult)?.ActionName);
        _mediatorMock.Verify(m => m.Send(It.IsAny<UpdateOrderItemCommand>(), default), Times.Never);
    }

    [TestMethod]
    public async Task SaveOrderItem_OrderCancelled_ErrorsWithoutSendingCommand()
    {
        var order = new Order { Id = "o1", OrderStatusId = (int)OrderStatusSystem.Cancelled };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);

        var result = await _controller.SaveOrderItem("o1", new OrderItemsModel(new List<OrderItemModel>(), "i1"));

        Assert.AreEqual("Edit", (result as RedirectToActionResult)?.ActionName);
        _mediatorMock.Verify(m => m.Send(It.IsAny<UpdateOrderItemCommand>(), default), Times.Never);
    }

    [TestMethod]
    public async Task DeleteOrderItem_ScopeDenies_RedirectsToList_NoCommandSent()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.DeleteOrderItem("o1", "i1");

        Assert.AreEqual("List", (result as RedirectToActionResult)?.ActionName);
        _mediatorMock.Verify(m => m.Send(It.IsAny<DeleteOrderItemCommand>(), default), Times.Never);
    }

    [TestMethod]
    public async Task UploadLicenseFilePopupGet_ScopeDenies_RedirectsToList()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);
        var productServiceMock = new Mock<Grand.Business.Core.Interfaces.Catalog.Products.IProductService>();

        var result = await _controller.UploadLicenseFilePopup("o1", "i1", productServiceMock.Object);

        Assert.AreEqual("List", (result as RedirectToActionResult)?.ActionName);
    }

    private static (Order, OrderItem, Mock<IDownloadService>) LicenseSetUp(string licenseDownloadId,
        params (string Id, string ReferenceId)[] downloads)
    {
        var orderItem = new OrderItem { Id = "i1", LicenseDownloadId = licenseDownloadId };
        var order = new Order { Id = "o1" };
        order.OrderItems.Add(orderItem);
        var downloadServiceMock = new Mock<IDownloadService>();
        foreach (var (id, referenceId) in downloads)
            downloadServiceMock.Setup(s => s.GetDownloadById(id)).ReturnsAsync(new Download
                { Id = id, DownloadType = DownloadType.Order, ReferenceId = referenceId });
        return (order, orderItem, downloadServiceMock);
    }

    [TestMethod]
    public async Task UploadLicenseFilePopupPost_ForeignDownload_KeepsTheStoredLicense()
    {
        var (order, orderItem, downloads) = LicenseSetUp("own", ("own", "i1"), ("foreign", "i2"));
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);

        await _controller.UploadLicenseFilePopup(
            new OrderModel.UploadLicenseModel { OrderId = "o1", OrderItemId = "i1", LicenseDownloadId = "foreign" },
            downloads.Object);

        Assert.AreEqual("own", orderItem.LicenseDownloadId);
    }

    [TestMethod]
    public async Task UploadLicenseFilePopupPost_ForeignDownloadOnItemWithoutLicense_StaysEmpty()
    {
        var (order, orderItem, downloads) = LicenseSetUp(null, ("foreign", "i2"));
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);

        await _controller.UploadLicenseFilePopup(
            new OrderModel.UploadLicenseModel { OrderId = "o1", OrderItemId = "i1", LicenseDownloadId = "foreign" },
            downloads.Object);

        Assert.IsNull(orderItem.LicenseDownloadId);
    }

    [TestMethod]
    public async Task UploadLicenseFilePopupPost_FileUploadedForTheItem_IsTaken()
    {
        var (order, orderItem, downloads) = LicenseSetUp(null, ("up", "i1"));
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);

        await _controller.UploadLicenseFilePopup(
            new OrderModel.UploadLicenseModel { OrderId = "o1", OrderItemId = "i1", LicenseDownloadId = "up" },
            downloads.Object);

        Assert.AreEqual("up", orderItem.LicenseDownloadId);
    }

    [TestMethod]
    public async Task DeleteLicenseFilePopup_Authorized_ClearsLicenseAndRedirectsToEdit()
    {
        var orderItem = new OrderItem { Id = "i1", LicenseDownloadId = "dl-1" };
        var order = new Order { Id = "o1" };
        order.OrderItems.Add(orderItem);
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);

        var result = await _controller.DeleteLicenseFilePopup(
            new OrderModel.UploadLicenseModel { OrderId = "o1", OrderItemId = "i1" });

        Assert.IsNull(orderItem.LicenseDownloadId);
        Assert.AreEqual("Edit", (result as RedirectToActionResult)?.ActionName);
    }

    [TestMethod]
    public async Task AddProductToOrder_ScopeDenies_RedirectsToList()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.AddProductToOrder("o1");

        Assert.AreEqual("List", (result as RedirectToActionResult)?.ActionName);
    }

    [TestMethod]
    public async Task AddProductToOrderDetailsPost_NoWarnings_RedirectsToEdit()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);
        _orderViewModelServiceMock
            .Setup(v => v.AddProductToOrderDetails(It.IsAny<AddProductToOrderModel>()))
            .ReturnsAsync(new List<string>());

        var result = await _controller.AddProductToOrderDetails(
            new AddProductToOrderModel("o1", "p1", 0, 0, 1, 0));

        var redirect = result as RedirectToActionResult;
        Assert.AreEqual("Edit", redirect?.ActionName);
        Assert.AreEqual("o1", redirect?.RouteValues["id"]);
    }

    [TestMethod]
    public async Task AddressEditGet_ScopeDenies_RedirectsToList()
    {
        var order = new Order { Id = "o1", BillingAddress = new Grand.Domain.Common.Address { Id = "a1" } };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.AddressEdit("a1", "o1", true);

        Assert.AreEqual("List", (result as RedirectToActionResult)?.ActionName);
    }

    [TestMethod]
    public async Task OrderNotesSelect_NotFound_ThrowsArgumentException()
    {
        _orderServiceMock.Setup(s => s.GetOrderById("missing")).ReturnsAsync((Order)null);

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => _controller.OrderNotesSelect("missing", new Grand.Web.Common.DataSource.DataSourceRequest()));
    }

    [TestMethod]
    public async Task OrderNotesSelect_ScopeDenies_ReturnsEmptyContent_NoThrow()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.OrderNotesSelect("o1", new Grand.Web.Common.DataSource.DataSourceRequest());

        var content = result as ContentResult;
        Assert.IsNotNull(content);
        Assert.AreEqual("", content.Content);
    }

    [TestMethod]
    public async Task OrderNoteAdd_ScopeDenies_ReturnsJsonResultFalse()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.OrderNoteAdd("o1", null, false, "msg");

        var json = result as JsonResult;
        Assert.IsNotNull(json);
        Assert.IsFalse((bool)json.Value.GetType().GetProperty("Result").GetValue(json.Value));
        _orderViewModelServiceMock.Verify(v => v.InsertOrderNote(It.IsAny<Order>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>()), Times.Never);
    }
    private static object GridErrors(IActionResult result) =>
        ((result as JsonResult)?.Value as Grand.Web.Common.DataSource.DataSourceResult)?.Errors;

    private Order OrderWithItem(OrderItem item, int status = (int)OrderStatusSystem.Pending)
    {
        var order = new Order { Id = "o1", OrderStatusId = status };
        order.OrderItems.Add(item);
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);
        return order;
    }

    [TestMethod]
    public async Task OrderItemUpdate_ScopeDenies_ReturnsGridError_NoCommandSent()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.OrderItemUpdate("o1", new OrderModel.OrderItemModel { Id = "i1", Quantity = 2 });

        Assert.IsNotNull(GridErrors(result));
        _mediatorMock.Verify(m => m.Send(It.IsAny<UpdateOrderItemCommand>(), default), Times.Never);
    }

    [TestMethod]
    public async Task OrderItemUpdate_OrderCancelled_ReturnsGridError_NoCommandSent()
    {
        OrderWithItem(new OrderItem { Id = "i1", Quantity = 1, OpenQty = 1 }, (int)OrderStatusSystem.Cancelled);

        var result = await _controller.OrderItemUpdate("o1", new OrderModel.OrderItemModel { Id = "i1", Quantity = 2 });

        Assert.IsNotNull(GridErrors(result));
        _mediatorMock.Verify(m => m.Send(It.IsAny<UpdateOrderItemCommand>(), default), Times.Never);
    }

    [TestMethod]
    public async Task OrderItemUpdate_PartlyShipped_RefusesQuantityChange()
    {
        OrderWithItem(new OrderItem { Id = "i1", Quantity = 3, OpenQty = 1, IsShipEnabled = true, UnitPriceExclTax = 10 });

        var result = await _controller.OrderItemUpdate("o1",
            new OrderModel.OrderItemModel { Id = "i1", Quantity = 2, UnitPriceExclTaxValue = 10 });

        Assert.AreEqual("You can't change quantity", GridErrors(result));
        _mediatorMock.Verify(m => m.Send(It.IsAny<UpdateOrderItemCommand>(), default), Times.Never);
    }

    //the products grid offers Edit on such an item (edit-visible-if "!IsShipEnabled || ...")
    [TestMethod]
    public async Task OrderItemUpdate_FulfilledItemThatShipsNothing_IsAccepted()
    {
        var item = new OrderItem { Id = "i1", Quantity = 2, OpenQty = 0, IsShipEnabled = false, UnitPriceExclTax = 10 };
        OrderWithItem(item);

        var result = await _controller.OrderItemUpdate("o1",
            new OrderModel.OrderItemModel { Id = "i1", Quantity = 2, UnitPriceExclTaxValue = 12 });

        Assert.IsNull(GridErrors(result));
        Assert.AreEqual(12, item.UnitPriceExclTax);
        _mediatorMock.Verify(m => m.Send(It.Is<UpdateOrderItemCommand>(c => c.OrderItem == item), default), Times.Once);
    }

    [TestMethod]
    public async Task OrderItemUpdate_NothingChanged_ReturnsGridError()
    {
        OrderWithItem(new OrderItem { Id = "i1", Quantity = 2, OpenQty = 2, UnitPriceExclTax = 10 });

        var result = await _controller.OrderItemUpdate("o1",
            new OrderModel.OrderItemModel { Id = "i1", Quantity = 2, UnitPriceExclTaxValue = 10 });

        Assert.AreEqual("Nothing has been changed", GridErrors(result));
    }

    [TestMethod]
    public async Task OrderItemUpdate_NewPrice_RecalculatesOnServerAndSendsCommand()
    {
        var item = new OrderItem { Id = "i1", Quantity = 1, OpenQty = 1, UnitPriceExclTax = 10, UnitPriceInclTax = 12.3, TaxRate = 23, DiscountAmountExclTax = 1 };
        OrderWithItem(item);

        var result = await _controller.OrderItemUpdate("o1",
            new OrderModel.OrderItemModel { Id = "i1", Quantity = 2, UnitPriceExclTaxValue = 20 });

        Assert.IsNull(GridErrors(result));
        Assert.IsNotNull(result as JsonResult);
        Assert.AreEqual(2, item.Quantity);
        Assert.AreEqual(2, item.OpenQty);
        Assert.AreEqual(24.6, item.UnitPriceInclTax, 0.0001);
        Assert.AreEqual(49.2, item.PriceInclTax, 0.0001);
        Assert.AreEqual(40, item.PriceExclTax, 0.0001);
        Assert.AreEqual(0, item.DiscountAmountExclTax);
        _mediatorMock.Verify(m => m.Send(It.Is<UpdateOrderItemCommand>(c => c.OrderItem == item), default), Times.Once);
    }

    [TestMethod]
    public async Task OrderItemDelete_CommandRefuses_ReturnsItsMessage()
    {
        OrderWithItem(new OrderItem { Id = "i1", Quantity = 1, OpenQty = 1 });
        _mediatorMock.Setup(m => m.Send(It.IsAny<DeleteOrderItemCommand>(), default))
            .ReturnsAsync((true, "You can't delete this order item."));

        var result = await _controller.OrderItemDelete("o1", new OrderModel.OrderItemModel { Id = "i1" });

        Assert.AreEqual("You can't delete this order item.", GridErrors(result));
    }

    [TestMethod]
    public async Task OrderItemDelete_UnknownItem_ReturnsGridError_NoCommandSent()
    {
        OrderWithItem(new OrderItem { Id = "i1" });

        var result = await _controller.OrderItemDelete("o1", new OrderModel.OrderItemModel { Id = "other" });

        Assert.IsNotNull(GridErrors(result));
        _mediatorMock.Verify(m => m.Send(It.IsAny<DeleteOrderItemCommand>(), default), Times.Never);
    }

    [TestMethod]
    public async Task OrderItemCancel_ScopeDenies_ReturnsGridError_NoCommandSent()
    {
        var order = new Order { Id = "o1" };
        _orderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _scopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(false);

        var result = await _controller.OrderItemCancel("o1", "i1");

        Assert.IsNotNull(GridErrors(result));
        _mediatorMock.Verify(m => m.Send(It.IsAny<CancelOrderItemCommand>(), default), Times.Never);
    }

    [TestMethod]
    public async Task OrderItemCancel_Success_ReturnsEmptyResult()
    {
        var item = new OrderItem { Id = "i1", Quantity = 1, OpenQty = 1 };
        OrderWithItem(item);
        _mediatorMock.Setup(m => m.Send(It.IsAny<CancelOrderItemCommand>(), default)).ReturnsAsync((false, ""));

        var result = await _controller.OrderItemCancel("o1", "i1");

        Assert.IsNotNull(result as JsonResult);
        Assert.IsNull(GridErrors(result));
        _mediatorMock.Verify(m => m.Send(It.Is<CancelOrderItemCommand>(c => c.OrderItem == item), default), Times.Once);
    }
}
