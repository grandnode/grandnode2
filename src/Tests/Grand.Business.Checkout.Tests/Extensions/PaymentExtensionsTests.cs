using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Domain.Payments;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Extensions;

[TestClass]
public class PaymentExtensionsTests
{
    private Mock<IPaymentProvider> _providerMock;

    [TestInitialize]
    public void Init()
    {
        _providerMock = new Mock<IPaymentProvider>();
    }

    [TestMethod]
    public void IsPaymentMethodActive_ReturnExpectedResult()
    {
        var settings = new PaymentSettings();
        _providerMock.Setup(c => c.SystemName).Returns("stripe");
        settings.ActivePaymentProviderSystemNames.Add("stripe");
        Assert.IsTrue(_providerMock.Object.IsPaymentMethodActive(settings));
        _providerMock.Setup(c => c.SystemName).Returns("klarna");
        Assert.IsFalse(_providerMock.Object.IsPaymentMethodActive(settings));
    }

    [TestMethod]
    public void IsPaymentMethodActive_NullSettings_ThrowException()
    {
        PaymentSettings settings = null;
        Assert.ThrowsExactly<ArgumentNullException>(() => _providerMock.Object.IsPaymentMethodActive(settings));
    }

    [TestMethod]
    public void IsPaymentMethodActive_NullProvider_ThrowException()
    {
        IPaymentProvider provider = null;
        var settings = new PaymentSettings();
        Assert.ThrowsExactly<ArgumentNullException>(() => provider.IsPaymentMethodActive(settings));
    }

    [TestMethod]
    public void AmountLeftToRefund_IsThePaidAmountLessTheRefunds_NeverBelowZero()
    {
        Assert.AreEqual(30, new PaymentTransaction { TransactionAmount = 100, PaidAmount = 40, RefundedAmount = 10 }
            .AmountLeftToRefund());
        Assert.AreEqual(0, new PaymentTransaction { TransactionAmount = 100, PaidAmount = 100, RefundedAmount = 120 }
            .AmountLeftToRefund());
    }

    [TestMethod]
    public void AmountLeftToRefund_RefundedInParts_NothingLeft()
    {
        //0.7 + 0.1 + 0.1 + 0.1 adds up to a hair below 1
        var paymentTransaction = new PaymentTransaction { PaidAmount = 1, RefundedAmount = 0.7 + 0.1 + 0.1 + 0.1 };
        Assert.AreEqual(0, paymentTransaction.AmountLeftToRefund());
        Assert.AreEqual(TransactionStatus.Refunded, paymentTransaction.TransactionStatusAfterRefund());
        Assert.AreEqual(PaymentStatus.Refunded, paymentTransaction.PaymentStatusAfterRefund());
    }

    [TestMethod]
    public void StatusAfterRefund_SomethingPaidLeft_PartiallyRefunded()
    {
        var paymentTransaction = new PaymentTransaction { TransactionAmount = 100, PaidAmount = 30, RefundedAmount = 10 };
        Assert.AreEqual(TransactionStatus.PartiallyRefunded, paymentTransaction.TransactionStatusAfterRefund());
        Assert.AreEqual(PaymentStatus.PartiallyRefunded, paymentTransaction.PaymentStatusAfterRefund());
    }
}