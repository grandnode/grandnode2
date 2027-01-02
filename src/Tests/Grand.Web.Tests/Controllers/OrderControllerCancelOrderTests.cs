using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Common.Security.Authentication;
using Grand.Web.Controllers;
using Grand.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

[TestClass]
public class OrderControllerCancelOrderTests
{
    //the page was opened while the order was unpaid; a payment may arrive before the cancel runs
    [TestMethod]
    public async Task CancelOrder_AsksToCancelOnlyAnUnpaidOrder()
    {
        var customer = new Customer { Id = "buyer" };
        var work = new Mock<IWorkContext>();
        work.Setup(x => x.CurrentCustomer).Returns(customer);
        var storeContext = new Mock<IStoreContext>();
        storeContext.Setup(x => x.CurrentStore).Returns(new Grand.Domain.Stores.Store { Id = "s1" });
        var context = new Mock<IContextAccessor>();
        context.Setup(x => x.WorkContext).Returns(work.Object);
        context.Setup(x => x.StoreContext).Returns(storeContext.Object);

        var orders = new Mock<IOrderService>();
        orders.Setup(x => x.GetOrderById("o1")).ReturnsAsync(new Order {
            Id = "o1",
            CustomerId = "buyer",
            StoreId = "s1",
            OrderStatusId = (int)OrderStatusSystem.Pending,
            PaymentStatusId = PaymentStatus.Pending,
            ShippingStatusId = ShippingStatus.Pending
        });
        //a customer without sub-accounts counts as an owner, as GroupService answers it
        var groupService = new Mock<IGroupService>();
        groupService.Setup(x => x.IsOwner(customer)).ReturnsAsync(true);
        var mediator = new Mock<IMediator>();

        var orderSettings = new OrderSettings { UserCanCancelUnpaidOrder = true };
        var accessor = new Mock<IHttpContextAccessor>();
        accessor.Setup(a => a.HttpContext).Returns(new DefaultHttpContext());
        var guestOrderGrantService = new GuestOrderGrantService(accessor.Object, new EphemeralDataProtectionProvider(),
            new CookieOptionsFactory(new SecurityConfig(), new HttpContextAccessor()), orderSettings, new Mock<ICustomerService>().Object,
            groupService.Object);
        var controller = new OrderController(orders.Object, context.Object, new Mock<IPaymentService>().Object,
            new Mock<IPaymentTransactionService>().Object, new Mock<IRequestTranslationService>().Object,
            groupService.Object, mediator.Object, orderSettings, guestOrderGrantService);

        var result = await controller.CancelOrder("o1");

        Assert.IsInstanceOfType<RedirectToRouteResult>(result);
        mediator.Verify(x => x.Send(It.Is<CancelOrderCommand>(c => c.Order.Id == "o1" && c.OnlyIfUnpaid),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
