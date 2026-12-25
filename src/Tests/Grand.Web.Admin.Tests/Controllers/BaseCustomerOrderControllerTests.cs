using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Domain.Permissions;
using Grand.Web.AdminShared.Controllers;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Orders;
using Grand.Web.Common.DataSource;
using Grand.Web.Common.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Controllers;

[TestClass]
public class BaseCustomerOrderControllerTests
    : CustomerControllerTestsBase<BaseCustomerOrderControllerTests.TestCustomerOrderController>
{
    public class TestCustomerOrderController(
        ICustomerService customerService,
        IOrderService orderService,
        IOrderViewModelService orderViewModelService,
        IRequestPermissionService permissionService,
        IAdminDataScope<Customer> scope,
        IAdminDataScope<Order> orderScope)
        : BaseCustomerOrderController(customerService, orderService, orderViewModelService, permissionService, scope,
            orderScope);

    private readonly Mock<IAdminDataScope<Order>> _orderScopeMock = new();

    protected override TestCustomerOrderController CreateController() => new(
        CustomerServiceMock.Object,
        OrderServiceMock.Object,
        OrderViewModelServiceMock.Object,
        PermissionServiceMock.Object,
        ScopeMock.Object,
        _orderScopeMock.Object);

    [TestMethod]
    public async Task OrderDetails_StoreScope_MismatchedStore_ReturnsEmptyNotException()
    {
        ScopeMock.Setup(s => s.DefaultStoreId).Returns("store-1");
        OrderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(new Order { Id = "o1", StoreId = "store-2" });

        var result = await Controller.OrderDetails("o1");

        var data = (DataSourceResult)((JsonResult)result).Value!;
        Assert.AreEqual(0, data.Total);
    }

    [TestMethod]
    public async Task OrderDetails_GlobalScope_NotFound_ThrowsArgumentException()
    {
        PermissionServiceMock.Setup(p => p.Authorize(StandardPermission.ManageOrders)).ReturnsAsync(true);
        OrderServiceMock.Setup(s => s.GetOrderById("missing")).ReturnsAsync((Order?)null);

        await Assert.ThrowsAsync<ArgumentException>(() => Controller.OrderDetails("missing"));
    }

    [TestMethod]
    public async Task OrderList_GlobalScope_WithoutManageOrders_ReturnsEmpty()
    {
        PermissionServiceMock.Setup(p => p.Authorize(StandardPermission.ManageOrders)).ReturnsAsync(false);

        var result = await Controller.OrderList("c1", new DataSourceRequest { Page = 1, PageSize = 10 });

        var data = (DataSourceResult)((JsonResult)result).Value!;
        Assert.AreEqual(0, data.Total);
        OrderViewModelServiceMock.Verify(
            v => v.PrepareOrderModel(It.IsAny<OrderListModel>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public async Task OrderList_GlobalScope_CustomerOutsideTheScope_ReturnsEmpty()
    {
        PermissionServiceMock.Setup(p => p.Authorize(StandardPermission.ManageOrders)).ReturnsAsync(true);
        CustomerServiceMock.Setup(s => s.GetCustomerById("c1")).ReturnsAsync(new Customer { Id = "c1" });
        OrderViewModelServiceMock.SetReturnsDefault(
            Task.FromResult<(IEnumerable<OrderModel> orderModels, int totalCount)>(([], 0)));

        await Controller.OrderList("c1", new DataSourceRequest { Page = 1, PageSize = 10 });

        OrderViewModelServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task OrderDetails_GlobalScope_OrderInScope_PreparesItsItems()
    {
        PermissionServiceMock.Setup(p => p.Authorize(StandardPermission.ManageOrders)).ReturnsAsync(true);
        var order = new Order { Id = "o1" };
        OrderServiceMock.Setup(s => s.GetOrderById("o1")).ReturnsAsync(order);
        _orderScopeMock.Setup(s => s.HasAccess(order)).ReturnsAsync(true);

        await Controller.OrderDetails("o1");

        OrderViewModelServiceMock.Verify(v => v.PrepareOrderDetailsModel(It.IsAny<OrderModel>(), order), Times.Once);
    }

    [TestMethod]
    public async Task OrderDetails_GlobalScope_OrderOutsideTheScope_ReturnsEmpty()
    {
        PermissionServiceMock.Setup(p => p.Authorize(StandardPermission.ManageOrders)).ReturnsAsync(true);
        OrderServiceMock.Setup(s => s.GetOrderById("o1"))
            .ReturnsAsync(new Order { Id = "o1", CustomerId = "c1", SeId = "someone-else" });

        await Controller.OrderDetails("o1");

        OrderViewModelServiceMock.VerifyNoOtherCalls();
    }
}
