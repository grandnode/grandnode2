using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Directory;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Infrastructure;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Payments.StripeCheckout;
using Payments.StripeCheckout.Services;

namespace Grand.Modules.Tests.Plugins.Payments;

[TestClass]
public class StripeCheckoutPaymentProviderTests
{
    private StripeCheckoutPaymentProvider _provider;
    private Mock<IStripeCheckoutService> _stripeCheckoutService;
    private PaymentTransaction _transaction;

    public StripeCheckoutPaymentProviderTests()
    {
        _transaction = new PaymentTransaction { AuthorizationTransactionId = "pi_1" };
        _stripeCheckoutService = new Mock<IStripeCheckoutService>();
        _stripeCheckoutService.Setup(s => s.Refund(It.IsAny<PaymentTransaction>(), It.IsAny<double?>()))
            .ReturnsAsync(new List<string>());
        _orderService = new Mock<IOrderService>();
        _recurringPaymentService = new Mock<IRecurringPaymentService>();
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(c => c.WorkContext.WorkingCurrency).Returns(() => _workingCurrency);
        _paymentTransactionService = new Mock<IPaymentTransactionService>();
        _provider = new StripeCheckoutPaymentProvider(Mock.Of<IRequestTranslationService>(),
            _orderService.Object, _recurringPaymentService.Object, new StripeCheckoutPaymentSettings(),
            _stripeCheckoutService.Object, contextAccessor.Object, _paymentTransactionService.Object);
    }

    private Mock<IPaymentTransactionService> _paymentTransactionService;
    private Mock<IOrderService> _orderService;
    private Mock<IRecurringPaymentService> _recurringPaymentService;
    private Currency _workingCurrency = new() { CurrencyCode = "EUR" };

    [TestMethod]
    [DataRow("EUR")]
    [DataRow("USD")]
    [DataRow("JPY")]
    [DataRow("ISK")]
    public async Task HidePaymentMethod_CurrencyThePluginConverts_IsShown(string currencyCode)
    {
        _workingCurrency = new Currency { CurrencyCode = currencyCode };

        Assert.IsFalse(await _provider.HidePaymentMethod([]));
    }

    //Stripe takes three-decimal currencies in thousandths, which the plugin does not convert
    [TestMethod]
    [DataRow("BHD")]
    [DataRow("JOD")]
    [DataRow("KWD")]
    [DataRow("OMR")]
    [DataRow("TND")]
    [DataRow("kwd")]
    public async Task HidePaymentMethod_ThreeDecimalCurrency_IsHidden(string currencyCode)
    {
        _workingCurrency = new Currency { CurrencyCode = currencyCode };

        Assert.IsTrue(await _provider.HidePaymentMethod([]));
    }

    [TestMethod]
    public async Task SupportRecurringPayment_IsTrue()
    {
        Assert.IsTrue(await _provider.SupportRecurringPayment());
    }

    [TestMethod]
    public async Task CancelRecurringPayment_CancelsTheSubscription()
    {
        var recurringPayment = new RecurringPayment { ProviderReference = "sub_1" };
        _stripeCheckoutService.Setup(s => s.CancelSubscription(recurringPayment)).ReturnsAsync(new List<string>());

        Assert.IsTrue((await _provider.CancelRecurringPayment(recurringPayment)).Success);
        _stripeCheckoutService.Verify(s => s.CancelSubscription(recurringPayment), Times.Once);
    }

    [TestMethod]
    public async Task CancelRecurringPayment_ServiceErrors_AreReturned()
    {
        _stripeCheckoutService.Setup(s => s.CancelSubscription(It.IsAny<RecurringPayment>()))
            .ReturnsAsync(new List<string> { "No such subscription" });

        var result = await _provider.CancelRecurringPayment(new RecurringPayment());

        Assert.IsFalse(result.Success);
        CollectionAssert.Contains(result.Errors.ToList(), "No such subscription");
    }

    private PaymentTransaction OldTransaction()
    {
        var orderGuid = Guid.NewGuid();
        _orderService.Setup(x => x.GetOrderByGuid(orderGuid)).ReturnsAsync(new Order { Id = "o1" });
        return new PaymentTransaction { OrderGuid = orderGuid, CreatedOnUtc = DateTime.UtcNow.AddMinutes(-5) };
    }

    [TestMethod]
    public async Task CanRePostRedirectPayment_StandardOrPendingRecurringOrder_IsTrue()
    {
        var transaction = OldTransaction();
        Assert.IsTrue(await _provider.CanRePostRedirectPayment(transaction));

        _recurringPaymentService.Setup(x => x.GetRecurringPaymentByInitialOrderId("o1"))
            .ReturnsAsync(new RecurringPayment());
        Assert.IsTrue(await _provider.CanRePostRedirectPayment(transaction));
    }

    [TestMethod]
    public async Task CanRePostRedirectPayment_SubscriptionStarted_IsFalse()
    {
        //paying again would start a second subscription
        var transaction = OldTransaction();
        _recurringPaymentService.Setup(x => x.GetRecurringPaymentByInitialOrderId("o1"))
            .ReturnsAsync(new RecurringPayment { ProviderReference = "sub_1" });

        Assert.IsFalse(await _provider.CanRePostRedirectPayment(transaction));
    }

    [TestMethod]
    public async Task CancelPayment_SetsTheTransactionCanceledAndSavesIt()
    {
        //a session opened earlier may still be paid: a Canceled transaction is what the webhook refuses to mark as paid
        var transaction = new PaymentTransaction { TransactionStatus = TransactionStatus.Pending };

        await _provider.CancelPayment(transaction);

        Assert.AreEqual(TransactionStatus.Canceled, transaction.TransactionStatus);
        _paymentTransactionService.Verify(s => s.UpdatePaymentTransaction(transaction), Times.Once);
    }

    [TestMethod]
    public async Task SupportRefund_And_SupportPartiallyRefund_AreTrue()
    {
        Assert.IsTrue(await _provider.SupportRefund());
        Assert.IsTrue(await _provider.SupportPartiallyRefund());
        Assert.IsFalse(await _provider.SupportCapture());
        Assert.IsFalse(await _provider.SupportVoid());
    }

    [TestMethod]
    public async Task Refund_Full_LeavesTheAmountToStripeAndSetsRefunded()
    {
        var result = await _provider.Refund(new RefundPaymentRequest {
            PaymentTransaction = _transaction, AmountToRefund = 50, IsPartialRefund = false
        });

        Assert.IsTrue(result.Success);
        Assert.AreEqual(TransactionStatus.Refunded, result.NewTransactionStatus);
        //Stripe refunds what is left of the charge, so a rounding difference cannot make it refuse
        _stripeCheckoutService.Verify(s => s.Refund(_transaction, null), Times.Once);
    }

    [TestMethod]
    public async Task Refund_Partial_LeavesStatusToHandler()
    {
        var result = await _provider.Refund(new RefundPaymentRequest {
            PaymentTransaction = _transaction, AmountToRefund = 20, IsPartialRefund = true
        });

        Assert.IsTrue(result.Success);
        Assert.AreEqual(TransactionStatus.Pending, result.NewTransactionStatus);
        _stripeCheckoutService.Verify(s => s.Refund(_transaction, 20), Times.Once);
    }

    [TestMethod]
    public async Task Refund_ServiceErrors_AreReturned()
    {
        _stripeCheckoutService.Setup(s => s.Refund(_transaction, null))
            .ReturnsAsync(new List<string> { "Charge has already been refunded." });

        var result = await _provider.Refund(new RefundPaymentRequest {
            PaymentTransaction = _transaction, AmountToRefund = 50
        });

        Assert.IsFalse(result.Success);
        CollectionAssert.Contains(result.Errors.ToList(), "Charge has already been refunded.");
    }
}
