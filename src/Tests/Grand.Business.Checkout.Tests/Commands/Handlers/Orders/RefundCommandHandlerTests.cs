using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Events.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Mediator;
using Grand.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class RefundCommandHandlerTests
{
    private RefundCommandHandler _handler;
    private Mock<ILogger<RefundCommandHandler>> _loggerMock;
    private Mock<IMediator> _mediatorMock;
    private Mock<IOrderMessageProviderService> _orderMessageProviderServiceMock;
    private Mock<IOrderService> _orderServiceMock;
    private Mock<IPaymentService> _paymentServiceMock;
    private Mock<IPaymentTransactionService> _paymentTransactionMock;
    private Mock<IPaymentTransactionHistoryService> _historyMock;

    public RefundCommandHandlerTests()
    {
        _mediatorMock = new Mock<IMediator>();
        _orderServiceMock = new Mock<IOrderService>();
        _paymentTransactionMock = new Mock<IPaymentTransactionService>();
        _historyMock = new Mock<IPaymentTransactionHistoryService>();
        _orderMessageProviderServiceMock = new Mock<IOrderMessageProviderService>();
        _paymentServiceMock = new Mock<IPaymentService>();
        _loggerMock = new Mock<ILogger<RefundCommandHandler>>();
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanRefundQuery>(), default)).ReturnsAsync(true);

        _handler = new RefundCommandHandler(_mediatorMock.Object, _paymentServiceMock.Object,
            _paymentTransactionMock.Object, _orderServiceMock.Object, _orderMessageProviderServiceMock.Object,
            _loggerMock.Object, new LanguageSettings(), _historyMock.Object);
    }

    [TestMethod]
    public async Task Handle_FullRefund_TransactionAndOrderRefunded()
    {
        //Arrange
        var transaction = new PaymentTransaction {
            TransactionAmount = 100, PaidAmount = 100, TransactionStatus = TransactionStatus.Paid
        };
        var order = new Order { OrderTotal = 100, PaidAmount = 100, PaymentStatusId = PaymentStatus.Paid };
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(
            new RefundPaymentResult { NewTransactionStatus = TransactionStatus.Refunded });

        //Act
        var errors = await _handler.Handle(new RefundCommand { PaymentTransaction = transaction },
            CancellationToken.None);

        //Assert
        Assert.IsEmpty(errors);
        Assert.AreEqual(100, transaction.RefundedAmount);
        Assert.AreEqual(TransactionStatus.Refunded, transaction.TransactionStatus);
        Assert.AreEqual(100, order.RefundedAmount);
        Assert.AreEqual(PaymentStatus.Refunded, order.PaymentStatusId);
        _paymentTransactionMock.Verify(c => c.UpdatePaymentTransaction(transaction), Times.Once);
        _orderServiceMock.Verify(c => c.UpdateOrder(order), Times.Once);
    }

    [TestMethod]
    public async Task Handle_ProviderReturnsPending_TransactionAndOrderRefunded()
    {
        //Arrange
        var transaction = new PaymentTransaction {
            TransactionAmount = 100, PaidAmount = 100, TransactionStatus = TransactionStatus.Paid
        };
        var order = new Order { OrderTotal = 100, PaidAmount = 100, PaymentStatusId = PaymentStatus.Paid };
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(
            new RefundPaymentResult { NewTransactionStatus = TransactionStatus.Pending });

        //Act
        await _handler.Handle(new RefundCommand { PaymentTransaction = transaction }, CancellationToken.None);

        //Assert
        Assert.AreEqual(TransactionStatus.Refunded, transaction.TransactionStatus);
        Assert.AreEqual(100, order.RefundedAmount);
        Assert.AreEqual(PaymentStatus.Refunded, order.PaymentStatusId);
    }

    [TestMethod]
    public async Task Handle_PaidMoreThanTheOrderTotal_RefundsWhatWasPaid_AndIsRefunded()
    {
        //Arrange: the status follows what the transaction paid, not the order total
        var transaction = new PaymentTransaction {
            TransactionAmount = 120, PaidAmount = 120, TransactionStatus = TransactionStatus.Paid
        };
        var order = new Order { OrderTotal = 100, PaidAmount = 120, PaymentStatusId = PaymentStatus.Paid };
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(
            new RefundPaymentResult { NewTransactionStatus = TransactionStatus.Refunded });

        //Act
        await _handler.Handle(new RefundCommand { PaymentTransaction = transaction }, CancellationToken.None);

        //Assert
        Assert.AreEqual(120, transaction.RefundedAmount);
        Assert.AreEqual(TransactionStatus.Refunded, transaction.TransactionStatus);
        Assert.AreEqual(120, order.RefundedAmount);
        Assert.AreEqual(PaymentStatus.Refunded, order.PaymentStatusId);
    }

    [TestMethod]
    public async Task Handle_Success_RecordsRefundOfThePaidAmount()
    {
        //Arrange
        var transaction = new PaymentTransaction { TransactionAmount = 100, PaidAmount = 100, CurrencyCode = "EUR" };
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order { OrderTotal = 100 });
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(
            new RefundPaymentResult { NewTransactionStatus = TransactionStatus.Refunded });

        //Act
        await _handler.Handle(new RefundCommand { PaymentTransaction = transaction, CreatedBy = "staff@shop.com" },
            CancellationToken.None);

        //Assert
        _historyMock.Verify(x => x.Record(transaction, It.IsAny<Order>(), PaymentTransactionEntryType.Refund, 100,
            "staff@shop.com", null, null), Times.Once);
    }

    [TestMethod]
    public async Task Handle_PartlyPaid_AllThatWasPaidBack_OrderRefunded()
    {
        var transaction = new PaymentTransaction {
            TransactionAmount = 100, PaidAmount = 30, TransactionStatus = TransactionStatus.PartialPaid
        };
        var order = new Order { OrderTotal = 100, PaidAmount = 30 };
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(
            new RefundPaymentResult { NewTransactionStatus = TransactionStatus.Refunded });

        await _handler.Handle(new RefundCommand { PaymentTransaction = transaction }, CancellationToken.None);

        Assert.AreEqual(30, order.RefundedAmount);
        Assert.AreEqual(PaymentStatus.Refunded, order.PaymentStatusId);
    }

    [TestMethod]
    public async Task Handle_ProviderGivesNoStatus_TransactionRefunded()
    {
        var transaction = new PaymentTransaction {
            TransactionAmount = 100, PaidAmount = 100, TransactionStatus = TransactionStatus.Paid
        };
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order { OrderTotal = 100 });
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(
            new RefundPaymentResult());

        await _handler.Handle(new RefundCommand { PaymentTransaction = transaction }, CancellationToken.None);

        Assert.AreEqual(TransactionStatus.Refunded, transaction.TransactionStatus);
    }

    [TestMethod]
    public async Task Handle_CannotRefund_Throws_AndRefundsNothing()
    {
        //Arrange: part of the payment was refunded already, so a full refund would count it twice
        var transaction = new PaymentTransaction { TransactionAmount = 100, PaidAmount = 100, RefundedAmount = 30 };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanRefundQuery>(), default)).ReturnsAsync(false);

        //Act & Assert
        await Assert.ThrowsExactlyAsync<GrandException>(() =>
            _handler.Handle(new RefundCommand { PaymentTransaction = transaction }, CancellationToken.None));
        _paymentServiceMock.Verify(x => x.Refund(It.IsAny<RefundPaymentRequest>()), Times.Never);
        _paymentTransactionMock.Verify(x => x.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_ProviderRefuses_RecordsNothing()
    {
        //Arrange
        var transaction = new PaymentTransaction { TransactionAmount = 100, PaidAmount = 100 };
        var refused = new RefundPaymentResult();
        refused.AddError("x");
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(refused);

        //Act
        await _handler.Handle(new RefundCommand { PaymentTransaction = transaction, CreatedBy = "staff@shop.com" },
            CancellationToken.None);

        //Assert
        _historyMock.Verify(x => x.Record(It.IsAny<PaymentTransaction>(), It.IsAny<Order>(),
            It.IsAny<PaymentTransactionEntryType>(), It.IsAny<double>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_GatewayDidItButNotSaved_LogsCritical_AndRecordsTheErrorOnTheTransaction()
    {
        //the gateway refunded the payment, so the error must not read as a refusal the admin would try again
        var transaction = new PaymentTransaction {
            Id = "pt1", TransactionAmount = 100, PaidAmount = 100, TransactionStatus = TransactionStatus.Paid
        };
        var stored = new PaymentTransaction { Id = "pt1", TransactionAmount = 100, PaidAmount = 100 };
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(new RefundPaymentResult { NewTransactionStatus = TransactionStatus.Refunded });
        _paymentTransactionMock.Setup(x => x.GetById("pt1")).ReturnsAsync(stored);
        var exception = new InvalidOperationException("database down");
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ThrowsAsync(exception);

        var errors = await _handler.Handle(new RefundCommand { PaymentTransaction = transaction },
            CancellationToken.None);

        Assert.AreEqual(1, errors.Count);
        StringAssert.Contains(errors[0], "The payment gateway refunded the payment");
        _paymentTransactionMock.Verify(x => x.SetError("pt1", It.Is<List<string>>(e => e.Contains(errors[0]))),
            Times.Once);
        _paymentTransactionMock.Verify(x => x.RequireGatewayCheck("pt1"), Times.Once);
        _loggerMock.Verify(x => x.Log(LogLevel.Critical, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), exception,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_GatewayThrows_OutcomeUnknown_RecordsItOnTheTransaction_AndSavesNothing()
    {
        var transaction = new PaymentTransaction {
            Id = "pt1", TransactionAmount = 100, PaidAmount = 100, TransactionStatus = TransactionStatus.Paid
        };
        var exception = new InvalidOperationException("gateway timeout");
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ThrowsAsync(exception);

        var errors = await _handler.Handle(new RefundCommand { PaymentTransaction = transaction },
            CancellationToken.None);

        Assert.AreEqual(1, errors.Count);
        _loggerMock.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), exception,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        _paymentTransactionMock.Verify(x => x.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
        //a timeout may come after the gateway refunded the payment: nobody should try again before checking it
        StringAssert.Contains(errors[0], "It may have refunded the payment");
        _paymentTransactionMock.Verify(x => x.SetError("pt1", It.Is<List<string>>(e => e.Contains(errors[0]))),
            Times.Once);
        _paymentTransactionMock.Verify(x => x.RequireGatewayCheck("pt1"), Times.Once);
    }

    [TestMethod]
    public async Task Handle_RefundSaved_NoticeFails_LogsIt_RunsTheRest_AndReportsNoError()
    {
        //everything is saved: a notice that fails must not read as a refund the shop did not save
        var transaction = new PaymentTransaction {
            Id = "pt1", TransactionAmount = 100, PaidAmount = 100, TransactionStatus = TransactionStatus.Paid
        };
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(new RefundPaymentResult { NewTransactionStatus = TransactionStatus.Refunded });
        _paymentTransactionMock.Setup(x => x.GetById("pt1")).ReturnsAsync(transaction);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order { OrderTotal = 100 });
        var exception = new InvalidOperationException("smtp down");
        _orderMessageProviderServiceMock.Setup(x => x.SendOrderRefundedStoreOwnerMessage(It.IsAny<Order>(),
            It.IsAny<double>(), It.IsAny<string>())).ThrowsAsync(exception);

        var errors = await _handler.Handle(new RefundCommand { PaymentTransaction = transaction },
            CancellationToken.None);

        Assert.AreEqual(0, errors.Count);
        _orderServiceMock.Verify(x => x.UpdateOrder(It.IsAny<Order>()), Times.Once);
        _loggerMock.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), exception,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        _loggerMock.Verify(x => x.Log(LogLevel.Critical, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
        //the store owner's notice failed: the customer's notice and the event still run
        _orderMessageProviderServiceMock.Verify(x => x.SendOrderRefundedCustomerMessage(It.IsAny<Order>(),
            It.IsAny<double>(), It.IsAny<string>()), Times.Once);
        _mediatorMock.Verify(x => x.Publish(It.IsAny<PaymentTransactionRefundedEvent>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
