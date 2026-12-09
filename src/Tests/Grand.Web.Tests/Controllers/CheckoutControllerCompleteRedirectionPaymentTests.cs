using Grand.Business.Core.Enums.Checkout;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

[TestClass]
public class CheckoutControllerCompleteRedirectionPaymentTests
{
    private readonly CheckoutController _controller;
    private readonly Order _order;
    private readonly Mock<IPaymentService> _paymentService;

    public CheckoutControllerCompleteRedirectionPaymentTests()
    {
        var customer = new Customer { Id = "buyer" };
        var work = new Mock<IWorkContext>();
        work.Setup(w => w.CurrentCustomer).Returns(customer);
        var storeContext = new Mock<IStoreContext>();
        storeContext.Setup(s => s.CurrentStore).Returns(new Grand.Domain.Stores.Store { Id = "s1" });
        var context = new Mock<IContextAccessor>();
        context.Setup(c => c.WorkContext).Returns(work.Object);
        context.Setup(c => c.StoreContext).Returns(storeContext.Object);

        _order = new Order {
            Id = "o1", OrderGuid = Guid.NewGuid(), CustomerId = "buyer", StoreId = "s1",
            CreatedOnUtc = DateTime.UtcNow
        };
        var transaction = new PaymentTransaction {
            Id = "t1", OrderGuid = _order.OrderGuid, PaymentMethodSystemName = "Payments.Redirect"
        };
        var transactionService = new Mock<IPaymentTransactionService>();
        transactionService.Setup(t => t.GetById("t1")).ReturnsAsync(transaction);
        var orderService = new Mock<IOrderService>();
        orderService.Setup(o => o.GetOrderByGuid(_order.OrderGuid)).ReturnsAsync(_order);

        var provider = new Mock<IPaymentProvider>();
        provider.Setup(p => p.PaymentMethodType).Returns(PaymentMethodType.Redirection);
        _paymentService = new Mock<IPaymentService>();
        _paymentService.Setup(p => p.LoadPaymentMethodBySystemName("Payments.Redirect")).Returns(provider.Object);
        _paymentService.Setup(p => p.PostRedirectPayment(transaction)).ReturnsAsync("https://pay.example/session");

        _controller = new CheckoutController(context.Object, new Mock<IRequestTranslationService>().Object,
            new Mock<ICustomerService>().Object, new Mock<IGroupService>().Object,
            new Mock<IShoppingCartService>().Object, new Mock<IShippingService>().Object,
            new Mock<IPickupPointService>().Object, _paymentService.Object, transactionService.Object,
            new Mock<ILogger<CheckoutController>>().Object, orderService.Object, new Mock<IMediator>().Object,
            new Mock<IProductService>().Object, new Mock<IShoppingCartValidator>().Object,
            new Mock<IOrderApprovalService>().Object, new Mock<IOrderPlacementService>().Object,
            new Mock<IRecurringPaymentService>().Object, new OrderSettings { AnonymousCheckoutAllowed = true },
            new OidcLoginConfig(), new LoyaltyPointsSettings(), new PaymentSettings(), new ShippingSettings(),
            new AddressSettings()) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    [TestMethod]
    public async Task OwnOrder_RedirectsToThePayment()
    {
        var result = await _controller.CompleteRedirectionPayment("t1");

        Assert.AreEqual("https://pay.example/session", ((RedirectResult)result).Url);
    }

    [TestMethod]
    public async Task OrderOfAnotherCustomer_GoesToTheHomePage()
    {
        _order.CustomerId = "someone-else";

        await AssertNoPayment();
    }

    [TestMethod]
    public async Task OrderOfAnotherStore_GoesToTheHomePage()
    {
        _order.StoreId = "s2";

        await AssertNoPayment();
    }

    [TestMethod]
    public async Task DeletedOrder_GoesToTheHomePage()
    {
        _order.Deleted = true;

        await AssertNoPayment();
    }

    private async Task AssertNoPayment()
    {
        var result = await _controller.CompleteRedirectionPayment("t1");

        Assert.AreEqual("HomePage", ((RedirectToRouteResult)result).RouteName);
        _paymentService.Verify(p => p.PostRedirectPayment(It.IsAny<PaymentTransaction>()), Times.Never);
    }
}
