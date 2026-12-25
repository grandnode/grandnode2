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
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class PartiallyRefundCommandHandlerTests
{
    private PartiallyRefundCommandHandler _handler;
    private Mock<ILogger<PartiallyRefundCommandHandler>> _loggerMock;
    private Mock<IMediator> _mediatorMock;
    private Mock<IOrderMessageProviderService> _orderMessageProviderServiceMock;
    private Mock<IOrderService> _orderServiceMock;
    private Mock<IPaymentService> _paymentServiceMock;
    private Mock<IPaymentTransactionService> _paymentTransactionMock;
    private Mock<IPaymentTransactionHistoryService> _historyMock;

    public PartiallyRefundCommandHandlerTests()
    {
        _mediatorMock = new Mock<IMediator>();
        _orderServiceMock = new Mock<IOrderService>();
        _paymentTransactionMock = new Mock<IPaymentTransactionService>();
        _historyMock = new Mock<IPaymentTransactionHistoryService>();
        _orderMessageProviderServiceMock = new Mock<IOrderMessageProviderService>();
        _paymentServiceMock = new Mock<IPaymentService>();
        _loggerMock = new Mock<ILogger<PartiallyRefundCommandHandler>>();

        _handler = new PartiallyRefundCommandHandler(_paymentServiceMock.Object, _paymentTransactionMock.Object,
            _mediatorMock.Object, _orderMessageProviderServiceMock.Object, _loggerMock.Object, _orderServiceMock.Object,
            new LanguageSettings(), _historyMock.Object);
    }

    [TestMethod]
    public async Task HandleTest()
    {
        //Arrange
        var command = new PartiallyRefundCommand { PaymentTransaction = new PaymentTransaction() };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundQuery>(), default))
            .ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order());
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).Returns(
            Task.FromResult(new RefundPaymentResult { NewTransactionStatus = TransactionStatus.Refunded }));
        _paymentTransactionMock.Setup(x => x.GetById(It.IsAny<string>()))
            .ReturnsAsync(new PaymentTransaction());
        //Act
        var result = await _handler.Handle(command, CancellationToken.None);
        //Assert
        _orderServiceMock.Verify(c => c.UpdateOrder(It.IsAny<Order>()), Times.Once);
        _paymentTransactionMock.Verify(c => c.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_PartiallyRefunded_CountsTheAmountOnTheOrder_AndTellsTheCustomer()
    {
        //the provider leaves the transaction partially refunded: the order still counts what went back
        var order = new Order { OrderTotal = 100, RefundedAmount = 10, CustomerLanguageId = "lang" };
        var transaction = new PaymentTransaction { Id = "t1", TransactionAmount = 100, PaidAmount = 100, RefundedAmount = 10 };
        var command = new PartiallyRefundCommand { PaymentTransaction = transaction, AmountToRefund = 30 };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundQuery>(), default)).ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(
            new RefundPaymentResult { NewTransactionStatus = TransactionStatus.PartiallyRefunded });
        _paymentTransactionMock.Setup(x => x.GetById("t1")).ReturnsAsync(transaction);

        var errors = await _handler.Handle(command, CancellationToken.None);

        Assert.AreEqual(0, errors.Count);
        Assert.AreEqual(40, transaction.RefundedAmount);
        Assert.AreEqual(40, order.RefundedAmount);
        Assert.AreEqual(PaymentStatus.PartiallyRefunded, order.PaymentStatusId);
        _orderServiceMock.Verify(c => c.UpdateOrder(order), Times.Once);
        _orderMessageProviderServiceMock.Verify(c => c.SendOrderRefundedCustomerMessage(order, 30, "lang"),
            Times.Once);
    }

    [TestMethod]
    [DataRow(30, TransactionStatus.PartiallyRefunded)]
    [DataRow(90, TransactionStatus.Refunded)]
    public async Task Handle_ProviderGivesNoStatus_TransactionTakesTheOneItsRefundedAmountComesTo(double amount,
        TransactionStatus status)
    {
        //left pending, the transaction could not be refunded again
        var transaction = new PaymentTransaction {
            Id = "t1", TransactionAmount = 100, PaidAmount = 100, RefundedAmount = 10,
            TransactionStatus = TransactionStatus.Paid
        };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundQuery>(), default)).ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order { OrderTotal = 100 });
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(new RefundPaymentResult());
        _paymentTransactionMock.Setup(x => x.GetById("t1")).ReturnsAsync(transaction);

        await _handler.Handle(new PartiallyRefundCommand { PaymentTransaction = transaction, AmountToRefund = amount },
            CancellationToken.None);

        Assert.AreEqual(status, transaction.TransactionStatus);
    }

    [TestMethod]
    public async Task Handle_LastPartOfTheTotal_OrderRefunded()
    {
        var order = new Order { OrderTotal = 100, RefundedAmount = 70 };
        var transaction = new PaymentTransaction { Id = "t1", TransactionAmount = 100, PaidAmount = 100, RefundedAmount = 70 };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundQuery>(), default)).ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(
            new RefundPaymentResult { NewTransactionStatus = TransactionStatus.Refunded });
        _paymentTransactionMock.Setup(x => x.GetById("t1")).ReturnsAsync(transaction);

        await _handler.Handle(new PartiallyRefundCommand { PaymentTransaction = transaction, AmountToRefund = 30 },
            CancellationToken.None);

        Assert.AreEqual(100, order.RefundedAmount);
        Assert.AreEqual(PaymentStatus.Refunded, order.PaymentStatusId);
    }

    [TestMethod]
    public async Task Handle_PartlyPaid_AllThatWasPaidBack_Refunded()
    {
        var order = new Order { OrderTotal = 100, PaidAmount = 30 };
        var transaction = new PaymentTransaction {
            Id = "t1", TransactionAmount = 100, PaidAmount = 30, TransactionStatus = TransactionStatus.PartialPaid
        };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundQuery>(), default)).ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(new RefundPaymentResult());
        _paymentTransactionMock.Setup(x => x.GetById("t1")).ReturnsAsync(transaction);

        await _handler.Handle(new PartiallyRefundCommand { PaymentTransaction = transaction, AmountToRefund = 30 },
            CancellationToken.None);

        Assert.AreEqual(TransactionStatus.Refunded, transaction.TransactionStatus);
        Assert.AreEqual(30, order.RefundedAmount);
        Assert.AreEqual(PaymentStatus.Refunded, order.PaymentStatusId);
    }

    [TestMethod]
    public async Task Handle_ProviderRefuses_ChangesNothing_ReturnsItsErrors()
    {
        var order = new Order { OrderTotal = 100 };
        var transaction = new PaymentTransaction { Id = "t1", TransactionAmount = 100 };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundQuery>(), default)).ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);
        var refused = new RefundPaymentResult();
        refused.AddError("Refund method not supported");
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(refused);

        var errors = await _handler.Handle(
            new PartiallyRefundCommand { PaymentTransaction = transaction, AmountToRefund = 30 },
            CancellationToken.None);

        Assert.AreEqual(1, errors.Count);
        Assert.AreEqual(0, order.RefundedAmount);
        _orderServiceMock.Verify(c => c.UpdateOrder(It.IsAny<Order>()), Times.Never);
        _paymentTransactionMock.Verify(c => c.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Handle_Success_RecordsRefundWithReferenceAndNote()
    {
        //Arrange
        var transaction = new PaymentTransaction { Id = "t1", TransactionAmount = 100, CurrencyCode = "EUR" };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundQuery>(), default)).ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order { OrderTotal = 100 });
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(
            new RefundPaymentResult { NewTransactionStatus = TransactionStatus.PartiallyRefunded });
        _paymentTransactionMock.Setup(x => x.GetById("t1")).ReturnsAsync(transaction);

        //Act
        await _handler.Handle(new PartiallyRefundCommand {
            PaymentTransaction = transaction, AmountToRefund = 30, CreatedBy = "staff@shop.com", Reference = "RF-1",
            Note = "Merchandise return #7"
        }, CancellationToken.None);

        //Assert
        _historyMock.Verify(x => x.Record(transaction, It.IsAny<Order>(), PaymentTransactionEntryType.Refund, 30,
            "staff@shop.com", "RF-1", "Merchandise return #7"), Times.Once);
    }

    [TestMethod]
    public async Task Handle_ProviderRefuses_RecordsNothing()
    {
        //Arrange
        var transaction = new PaymentTransaction { Id = "t1", TransactionAmount = 100 };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundQuery>(), default)).ReturnsAsync(true);
        var refused = new RefundPaymentResult();
        refused.AddError("x");
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(refused);
        _paymentTransactionMock.Setup(x => x.GetById("t1")).ReturnsAsync(transaction);

        //Act
        await _handler.Handle(new PartiallyRefundCommand {
            PaymentTransaction = transaction, AmountToRefund = 30, CreatedBy = "staff@shop.com"
        }, CancellationToken.None);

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
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundQuery>(), default)).ReturnsAsync(true);
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(new RefundPaymentResult { NewTransactionStatus = TransactionStatus.PartiallyRefunded });
        _paymentTransactionMock.Setup(x => x.GetById("pt1")).ReturnsAsync(stored);
        var exception = new InvalidOperationException("database down");
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ThrowsAsync(exception);

        var errors = await _handler.Handle(new PartiallyRefundCommand { PaymentTransaction = transaction, AmountToRefund = 30 },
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
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundQuery>(), default)).ReturnsAsync(true);
        var exception = new InvalidOperationException("gateway timeout");
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ThrowsAsync(exception);

        var errors = await _handler.Handle(new PartiallyRefundCommand { PaymentTransaction = transaction, AmountToRefund = 30 },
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
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanPartiallyRefundQuery>(), default)).ReturnsAsync(true);
        _paymentServiceMock.Setup(x => x.Refund(It.IsAny<RefundPaymentRequest>())).ReturnsAsync(new RefundPaymentResult { NewTransactionStatus = TransactionStatus.PartiallyRefunded });
        _paymentTransactionMock.Setup(x => x.GetById("pt1")).ReturnsAsync(transaction);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order { OrderTotal = 100 });
        var exception = new InvalidOperationException("smtp down");
        _orderMessageProviderServiceMock.Setup(x => x.SendOrderRefundedStoreOwnerMessage(It.IsAny<Order>(),
            It.IsAny<double>(), It.IsAny<string>())).ThrowsAsync(exception);

        var errors = await _handler.Handle(new PartiallyRefundCommand { PaymentTransaction = transaction, AmountToRefund = 30 },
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
