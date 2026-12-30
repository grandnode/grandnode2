using Grand.Business.Core.Enums.Checkout;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;
using Grand.SharedKernel;
using Grand.Web.Common.Localization;
using Grand.Web.Controllers;
using Grand.Web.Features.Models.Checkout;
using Grand.Web.Models.Checkout;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Diagnostics;
using System.Text.Json;

namespace Grand.Web.Tests.Controllers;

[TestClass]
public class CheckoutControllerErrorTests
{
    private const string GenericMessage = "Checkout.UnexpectedError";

    private readonly Mock<IShoppingCartService> _cartService = new();
    private readonly Mock<ILogger<CheckoutController>> _logger = new();
    private readonly Mock<IMediator> _mediator = new();
    private readonly Mock<IOrderPlacementService> _orderPlacementService = new();
    private readonly Mock<IPaymentService> _paymentService = new();
    private readonly List<ShoppingCartItem> _cart = [new() { ProductId = "p1", Quantity = 1 }];
    private readonly CheckoutController _controller;

    public CheckoutControllerErrorTests()
    {
        var customer = new Customer { Id = "buyer", Email = "buyer@example.com" };
        var work = new Mock<IWorkContext>();
        work.Setup(w => w.CurrentCustomer).Returns(customer);
        work.Setup(w => w.WorkingLanguage).Returns(new Language { Id = "en" });
        var storeContext = new Mock<IStoreContext>();
        storeContext.Setup(s => s.CurrentStore).Returns(new Grand.Domain.Stores.Store { Id = "s1" });
        var context = new Mock<IContextAccessor>();
        context.Setup(c => c.WorkContext).Returns(work.Object);
        context.Setup(c => c.StoreContext).Returns(storeContext.Object);

        _cartService.Setup(s => s.GetShoppingCart(customer, "s1", It.IsAny<ShoppingCartType[]>()))
            .ReturnsAsync(_cart);

        var translationService = new Mock<IRequestTranslationService>();
        translationService.Setup(t => t.GetResource(It.IsAny<string>())).Returns((string name) => name);

        //an order waiting for its redirection payment
        var order = new Order {
            Id = "o1", OrderGuid = Guid.NewGuid(), CustomerId = "buyer", StoreId = "s1",
            CreatedOnUtc = DateTime.UtcNow
        };
        var transaction = new PaymentTransaction {
            Id = "t1", OrderGuid = order.OrderGuid, PaymentMethodSystemName = "Payments.Redirect"
        };
        var transactionService = new Mock<IPaymentTransactionService>();
        transactionService.Setup(t => t.GetById("t1")).ReturnsAsync(transaction);
        var orderService = new Mock<IOrderService>();
        orderService.Setup(o => o.GetOrderByGuid(order.OrderGuid)).ReturnsAsync(order);
        var provider = new Mock<IPaymentProvider>();
        provider.Setup(p => p.PaymentMethodType).Returns(PaymentMethodType.Redirection);
        _paymentService.Setup(p => p.LoadPaymentMethodBySystemName("Payments.Redirect")).Returns(provider.Object);

        _controller = new CheckoutController(context.Object, translationService.Object,
            new Mock<ICustomerService>().Object, new Mock<IGroupService>().Object, _cartService.Object,
            new Mock<IShippingService>().Object, new Mock<IPickupPointService>().Object,
            _paymentService.Object, transactionService.Object, _logger.Object, orderService.Object,
            _mediator.Object, new Mock<IProductService>().Object,
            new Mock<IShoppingCartValidator>().Object, new Mock<IOrderApprovalService>().Object,
            _orderPlacementService.Object, new Mock<IRecurringPaymentService>().Object,
            new OrderSettings { AnonymousCheckoutAllowed = true }, new OidcLoginConfig(),
            new LoyaltyPointsSettings(), new PaymentSettings(), new ShippingSettings(), new AddressSettings()) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    [TestMethod]
    [DataRow(nameof(CheckoutController.SaveBilling))]
    [DataRow(nameof(CheckoutController.SaveShipping))]
    [DataRow(nameof(CheckoutController.SaveShippingMethod))]
    [DataRow(nameof(CheckoutController.SavePaymentMethod))]
    [DataRow(nameof(CheckoutController.SavePaymentInfo))]
    [DataRow(nameof(CheckoutController.ConfirmOrder))]
    public async Task UnexpectedError_IsLoggedAsAnError_AndTheCustomerIsToldNoDetails(string step)
    {
        var failure = new TimeoutException("A timeout occurred while selecting a server at db:27017");
        _cartService.Setup(s => s.GetShoppingCart(It.IsAny<Customer>(), "s1", It.IsAny<ShoppingCartType[]>()))
            .ThrowsAsync(failure);
        using var activity = new Activity("request").Start();

        var result = await Invoke(step);

        AssertError(GenericMessage, result);
        AssertFailureRecorded(step, failure, activity);
    }

    [TestMethod]
    public async Task CompleteRedirectionPayment_PaymentProviderFails_IsLoggedAsAnErrorAndNoDetailsAreShown()
    {
        var failure = new InvalidOperationException("The API key is not configured");
        _paymentService.Setup(p => p.PostRedirectPayment(It.IsAny<PaymentTransaction>())).ThrowsAsync(failure);
        using var activity = new Activity("request").Start();

        var result = await _controller.CompleteRedirectionPayment("t1");

        Assert.AreEqual(GenericMessage, ((ContentResult)result).Content);
        AssertFailureRecorded(nameof(CheckoutController.CompleteRedirectionPayment), failure, activity);
    }

    [TestMethod]
    public async Task GrandExceptionOfAService_IsAnUnexpectedError()
    {
        var failure = new GrandException("Exchange rate not found for currency [Euro]");
        _cartService.Setup(s => s.GetShoppingCart(It.IsAny<Customer>(), "s1", It.IsAny<ShoppingCartType[]>()))
            .ThrowsAsync(failure);
        using var activity = new Activity("request").Start();

        var result = await _controller.ConfirmOrder("");

        AssertError(GenericMessage, result);
        AssertFailureRecorded(nameof(CheckoutController.ConfirmOrder), failure, activity);
    }

    [TestMethod]
    [DataRow(nameof(CheckoutController.SaveBilling))]
    [DataRow(nameof(CheckoutController.SaveShipping))]
    [DataRow(nameof(CheckoutController.SaveShippingMethod))]
    [DataRow(nameof(CheckoutController.SavePaymentMethod))]
    [DataRow(nameof(CheckoutController.SavePaymentInfo))]
    [DataRow(nameof(CheckoutController.ConfirmOrder))]
    public async Task RefusedStep_TellsTheCustomerWhy_AndIsNotAnError(string step)
    {
        _cart.Clear();
        using var activity = new Activity("request").Start();

        var result = await Invoke(step);

        AssertError("Your cart is empty", result);
        AssertRefusalLogged(step, activity);
    }

    [TestMethod]
    public async Task SavePaymentMethod_BlockedOrder_TellsTheCustomerTheReasonOfTheRule()
    {
        _mediator.Setup(m => m.Send(It.IsAny<GetIsPaymentWorkflowRequired>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _orderPlacementService.Setup(s => s.Evaluate(It.IsAny<IList<ShoppingCartItem>>(), It.IsAny<CalculationContext>(),
                It.IsAny<Language>(), "Payments.OnAccount", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderPlacementEvaluation(OrderPlacementDecision.Block, ["Your account is on hold"]));
        using var activity = new Activity("request").Start();

        var result = await _controller.SavePaymentMethod(new CheckoutPaymentMethodModel
            { PaymentMethod = "Payments.OnAccount" });

        AssertError("Your account is on hold", result);
        AssertRefusalLogged(nameof(CheckoutController.SavePaymentMethod), activity);
    }

    [TestMethod]
    [DataRow(nameof(CheckoutController.SaveBilling))]
    [DataRow(nameof(CheckoutController.SaveShipping))]
    [DataRow(nameof(CheckoutController.SaveShippingMethod))]
    [DataRow(nameof(CheckoutController.SavePaymentMethod))]
    [DataRow(nameof(CheckoutController.SavePaymentInfo))]
    [DataRow(nameof(CheckoutController.ConfirmOrder))]
    [DataRow(nameof(CheckoutController.CompleteRedirectionPayment))]
    public async Task AbortedRequest_IsLeftToTheExceptionHandler_AndIsNotAnError(string step)
    {
        var aborted = new OperationCanceledException();
        _cartService.Setup(s => s.GetShoppingCart(It.IsAny<Customer>(), "s1", It.IsAny<ShoppingCartType[]>()))
            .ThrowsAsync(aborted);
        _paymentService.Setup(p => p.PostRedirectPayment(It.IsAny<PaymentTransaction>())).ThrowsAsync(aborted);
        _controller.HttpContext.RequestAborted = new CancellationToken(true);
        using var activity = new Activity("request").Start();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => Invoke(step));

        Assert.AreEqual(0, _logger.Invocations.Count);
        Assert.AreEqual(ActivityStatusCode.Unset, activity.Status);
    }

    [TestMethod]
    public async Task CancellationOfSomethingElse_IsAnUnexpectedError()
    {
        //a call that ran out of time, while the customer is still waiting for the answer
        var failure = new TaskCanceledException();
        _cartService.Setup(s => s.GetShoppingCart(It.IsAny<Customer>(), "s1", It.IsAny<ShoppingCartType[]>()))
            .ThrowsAsync(failure);
        using var activity = new Activity("request").Start();

        var result = await _controller.ConfirmOrder("");

        AssertError(GenericMessage, result);
        AssertFailureRecorded(nameof(CheckoutController.ConfirmOrder), failure, activity);
    }

    private Task<IActionResult> Invoke(string step)
    {
        return step switch {
            nameof(CheckoutController.SaveBilling) =>
                _controller.SaveBilling(new AddressSettings(), new CheckoutBillingAddressModel()),
            nameof(CheckoutController.SaveShipping) =>
                _controller.SaveShipping(new AddressSettings(), new CheckoutShippingAddressModel()),
            nameof(CheckoutController.SaveShippingMethod) =>
                _controller.SaveShippingMethod(new CheckoutShippingMethodModel()),
            nameof(CheckoutController.SavePaymentMethod) =>
                _controller.SavePaymentMethod(new CheckoutPaymentMethodModel()),
            nameof(CheckoutController.SavePaymentInfo) =>
                _controller.SavePaymentInfo(new Dictionary<string, string>()),
            nameof(CheckoutController.ConfirmOrder) => _controller.ConfirmOrder(""),
            nameof(CheckoutController.CompleteRedirectionPayment) => _controller.CompleteRedirectionPayment("t1"),
            _ => throw new ArgumentOutOfRangeException(nameof(step))
        };
    }

    //the storefront scripts read `error` and `message` of a 200 response
    private static void AssertError(string message, IActionResult result)
    {
        var json = (JsonResult)result;
        Assert.IsNull(json.StatusCode);
        Assert.AreEqual(JsonSerializer.Serialize(new { error = 1, message }), JsonSerializer.Serialize(json.Value));
    }

    private void AssertFailureRecorded(string step, Exception failure, Activity activity)
    {
        VerifyLog(LogLevel.Error, step, failure, Times.Once());
        Assert.AreEqual(ActivityStatusCode.Error, activity.Status);
        Assert.AreEqual("exception", activity.Events.Single().Name);
    }

    private void AssertRefusalLogged(string step, Activity activity)
    {
        VerifyLog(LogLevel.Warning, step, null, Times.Once());
        Assert.AreEqual(1, _logger.Invocations.Count(x => x.Method.Name == nameof(ILogger.Log)));
        Assert.AreEqual(ActivityStatusCode.Unset, activity.Status);
        Assert.AreEqual(0, activity.Events.Count());
    }

    //the step and the customer's id identify the entry; the e-mail stays out of the log
    private void VerifyLog(LogLevel level, string step, Exception? exception, Times times)
    {
        _logger.Verify(l => l.Log(level, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => Identifies($"{state}", step)),
            exception, It.IsAny<Func<It.IsAnyType, Exception?, string>>()), times);
    }

    private static bool Identifies(string entry, string step)
    {
        return entry.Contains(step) && entry.Contains("buyer") && !entry.Contains("buyer@example.com");
    }
}
