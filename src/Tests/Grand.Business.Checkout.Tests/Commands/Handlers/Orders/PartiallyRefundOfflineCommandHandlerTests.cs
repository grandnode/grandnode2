using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Mediator;
using Grand.SharedKernel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class PartiallyRefundOfflineCommandHandlerTests
{
    private PartiallyRefundOfflineCommandHandler _handler;
    private Mock<IMediator> _mediatorMock;
    private Mock<IOrderMessageProviderService> _orderMessageProviderServiceMock;
    private Mock<IOrderService> _orderServiceMock;
    private Mock<IPaymentTransactionService> _paymentTransactionMock;
    private Mock<IPaymentTransactionHistoryService> _historyMock;

    public PartiallyRefundOfflineCommandHandlerTests()
    {
        _mediatorMock = new Mock<IMediator>();
        _orderServiceMock = new Mock<IOrderService>();
        _paymentTransactionMock = new Mock<IPaymentTransactionService>();
        _historyMock = new Mock<IPaymentTransactionHistoryService>();
        _orderMessageProviderServiceMock = new Mock<IOrderMessageProviderService>();

        _handler = new PartiallyRefundOfflineCommandHandler(_orderServiceMock.Object, _paymentTransactionMock.Object,
            _mediatorMock.Object, _orderMessageProviderServiceMock.Object, new LanguageSettings(), _historyMock.Object);
    }

    [TestMethod]
    public async Task HandleTest()
    {
        //Arrange
        var command = new PartiallyRefundOfflineCommand { PaymentTransaction = new PaymentTransaction() };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundOfflineQuery>(), default))
            .ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order());
        _paymentTransactionMock.Setup(x => x.GetById(It.IsAny<string>()))
            .ReturnsAsync(new PaymentTransaction());
        //Act
        var result = await _handler.Handle(command, CancellationToken.None);
        //Assert
        _orderServiceMock.Verify(c => c.UpdateOrder(It.IsAny<Order>()), Times.Once);
        _paymentTransactionMock.Verify(c => c.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_RecordsRefund()
    {
        //Arrange
        var transaction = new PaymentTransaction { TransactionAmount = 100, PaidAmount = 100, CurrencyCode = "EUR" };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundOfflineQuery>(), default)).ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order());

        //Act
        await _handler.Handle(new PartiallyRefundOfflineCommand {
            PaymentTransaction = transaction, AmountToRefund = 25, CreatedBy = "staff@shop.com",
            Reference = "RF-1", Note = "Damaged box"
        }, default);

        //Assert
        _historyMock.Verify(x => x.Record(transaction, It.IsAny<Order>(), PaymentTransactionEntryType.Refund, 25,
            "staff@shop.com", "RF-1", "Damaged box"), Times.Once);
    }

    [TestMethod]
    [DataRow(10, TransactionStatus.PartiallyRefunded, PaymentStatus.PartiallyRefunded)]
    [DataRow(30, TransactionStatus.Refunded, PaymentStatus.Refunded)]
    public async Task Handle_PartlyPaid_RefundedOnceAllThatWasPaidIsBack(double amount,
        TransactionStatus transactionStatus, PaymentStatus paymentStatus)
    {
        var transaction = new PaymentTransaction {
            TransactionAmount = 100, PaidAmount = 30, TransactionStatus = TransactionStatus.PartialPaid
        };
        var order = new Order { OrderTotal = 100, PaidAmount = 30 };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundOfflineQuery>(), default)).ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);

        await _handler.Handle(
            new PartiallyRefundOfflineCommand { PaymentTransaction = transaction, AmountToRefund = amount }, default);

        Assert.AreEqual(transactionStatus, transaction.TransactionStatus);
        Assert.AreEqual(amount, order.RefundedAmount);
        Assert.AreEqual(paymentStatus, order.PaymentStatusId);
    }

    [TestMethod]
    public async Task Handle_Refused_AddsNoEntry()
    {
        //Arrange
        var transaction = new PaymentTransaction { TransactionAmount = 100 };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundOfflineQuery>(), default)).ReturnsAsync(false);

        //Act
        await Assert.ThrowsExactlyAsync<GrandException>(() => _handler.Handle(
            new PartiallyRefundOfflineCommand { PaymentTransaction = transaction, AmountToRefund = 25 }, default));

        //Assert
        _historyMock.Verify(x => x.Record(It.IsAny<PaymentTransaction>(), It.IsAny<Order>(),
            It.IsAny<PaymentTransactionEntryType>(), It.IsAny<double>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>()), Times.Never);
        _paymentTransactionMock.Verify(c => c.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
    }
}