using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Events.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Pdf;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Data;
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
public class MarkAsPaidCommandHandlerTests
{
    private MarkAsPaidCommandHandler _handler;
    private Mock<IMediator> _mediatorMock;
    private Mock<IOrderService> _orderServiceMock;

    private Mock<IPaymentTransactionService> _paymentTransactionMock;
    private Mock<IPaymentTransactionHistoryService> _historyMock;
    private Mock<IResourceLock> _resourceLockMock;

    public MarkAsPaidCommandHandlerTests()
    {
        _mediatorMock = new Mock<IMediator>();
        _orderServiceMock = new Mock<IOrderService>();
        _paymentTransactionMock = new Mock<IPaymentTransactionService>();
        _historyMock = new Mock<IPaymentTransactionHistoryService>();
        _resourceLockMock = new Mock<IResourceLock>();
        _resourceLockMock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());

        _handler = new MarkAsPaidCommandHandler(_mediatorMock.Object, _orderServiceMock.Object,
            _paymentTransactionMock.Object, _historyMock.Object, _resourceLockMock.Object);
    }

    //a second delivery of the same gateway event, read before the first one marked the payment paid
    [TestMethod]
    public async Task Handle_StoredPaymentPaidMeanwhile_Refused()
    {
        //Arrange
        var stale = new PaymentTransaction { Id = "pt1", TransactionAmount = 100, TransactionStatus = TransactionStatus.Pending };
        var stored = new PaymentTransaction { Id = "pt1", TransactionAmount = 100, TransactionStatus = TransactionStatus.Paid };
        _paymentTransactionMock.Setup(x => x.GetById("pt1")).ReturnsAsync(stored);
        _mediatorMock.Setup(x => x.Send(It.Is<CanMarkPaymentTransactionAsPaidQuery>(q => q.PaymentTransaction == stale),
            default)).ReturnsAsync(true);
        _mediatorMock.Setup(x => x.Send(It.Is<CanMarkPaymentTransactionAsPaidQuery>(q => q.PaymentTransaction == stored),
            It.IsAny<CancellationToken>())).ReturnsAsync(false);

        //Act
        await Assert.ThrowsExactlyAsync<GrandException>(() =>
            _handler.Handle(new MarkAsPaidCommand { PaymentTransaction = stale }, default));

        //Assert
        _paymentTransactionMock.Verify(c => c.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
        _mediatorMock.Verify(x => x.Send(It.IsAny<ProcessOrderPaidCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _resourceLockMock.Verify(x => x.Acquire(new[] { "PaymentTransaction:pt1" }, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    //a cancellation waits for the payment's lock before it reads the order again
    [TestMethod]
    public async Task Handle_OrderAndItsStatusAreSavedBeforeThePaymentLockIsReleased()
    {
        var calls = new List<string>();
        var handle = new Mock<IAsyncDisposable>();
        handle.Setup(x => x.DisposeAsync()).Callback(() => calls.Add("release")).Returns(ValueTask.CompletedTask);
        _resourceLockMock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(handle.Object);
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanMarkPaymentTransactionAsPaidQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order());
        _orderServiceMock.Setup(x => x.UpdateOrder(It.IsAny<Order>())).Callback(() => calls.Add("order"))
            .Returns(Task.CompletedTask);
        _mediatorMock.Setup(x => x.Send(It.IsAny<CheckOrderStatusCommand>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("status")).ReturnsAsync(true);
        _mediatorMock.Setup(x => x.Send(It.IsAny<ProcessOrderPaidCommand>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("paid")).ReturnsAsync(true);

        await _handler.Handle(new MarkAsPaidCommand { PaymentTransaction = new PaymentTransaction() }, default);

        CollectionAssert.AreEqual(new[] { "order", "status", "release", "paid" }, calls);
    }

    //a gateway event read the payment before an order edit changed its amount
    [TestMethod]
    public async Task Handle_AmountChangedSinceTheCallerRead_PaysTheStoredAmount()
    {
        //Arrange
        var stale = new PaymentTransaction {
            Id = "pt1", TransactionAmount = 100, CurrencyRate = 4.0, TransactionStatus = TransactionStatus.Pending
        };
        var stored = new PaymentTransaction {
            Id = "pt1", TransactionAmount = 130, CurrencyRate = 4.3, TransactionStatus = TransactionStatus.Pending
        };
        _paymentTransactionMock.Setup(x => x.GetById("pt1")).ReturnsAsync(stored);
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanMarkPaymentTransactionAsPaidQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var order = new Order { OrderTotal = 130 };
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);

        //Act
        await _handler.Handle(new MarkAsPaidCommand { PaymentTransaction = stale }, default);

        //Assert
        _paymentTransactionMock.Verify(c => c.UpdatePaymentTransaction(It.Is<PaymentTransaction>(t =>
            t.TransactionAmount == 130 && t.PaidAmount == 130 && t.CurrencyRate == 4.3 &&
            t.TransactionStatus == TransactionStatus.Paid)), Times.Once);
        Assert.AreEqual(130, order.PaidAmount);
        _historyMock.Verify(x => x.Record(stale, order, PaymentTransactionEntryType.Payment, 130,
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task HandleTest()
    {
        //Arrange
        var command = new MarkAsPaidCommand { PaymentTransaction = new PaymentTransaction() };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanCaptureQuery>(), default))
            .ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order());
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanMarkPaymentTransactionAsPaidQuery>(), default))
            .Returns(Task.FromResult(true));

        //Act
        var result = await _handler.Handle(command, CancellationToken.None);

        _orderServiceMock.Verify(c => c.UpdateOrder(It.IsAny<Order>()), Times.Once);
        _paymentTransactionMock.Verify(c => c.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_RecordsTheRemainingAmountAsPayment()
    {
        //Arrange
        var transaction = new PaymentTransaction { TransactionAmount = 100, PaidAmount = 40, CurrencyCode = "EUR" };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanMarkPaymentTransactionAsPaidQuery>(), default))
            .ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order());

        //Act
        await _handler.Handle(new MarkAsPaidCommand {
            PaymentTransaction = transaction, CreatedBy = "staff@shop.com", Reference = "TR-881"
        }, default);

        //Assert
        _historyMock.Verify(x => x.Record(transaction, It.IsAny<Order>(), PaymentTransactionEntryType.Payment, 60,
            "staff@shop.com", "TR-881", null), Times.Once);
    }

    [TestMethod]
    public async Task Handle_PaymentMethodReportsTheAmount_RecordsWhatItTook()
    {
        //Arrange
        var transaction = new PaymentTransaction { TransactionAmount = 100, CurrencyCode = "EUR" };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanMarkPaymentTransactionAsPaidQuery>(), default))
            .ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(new Order());

        //Act
        await _handler.Handle(new MarkAsPaidCommand {
            PaymentTransaction = transaction, CreatedBy = "Payments.StripeCheckout", Amount = 99.5,
            Reference = "pi_1"
        }, default);

        //Assert
        Assert.AreEqual(100, transaction.PaidAmount);
        _historyMock.Verify(x => x.Record(transaction, It.IsAny<Order>(), PaymentTransactionEntryType.Payment, 99.5,
            "Payments.StripeCheckout", "pi_1", null), Times.Once);
    }

    [TestMethod]
    public async Task Handle_Refused_AddsNoEntry()
    {
        //Arrange
        var transaction = new PaymentTransaction { TransactionAmount = 100 };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanMarkPaymentTransactionAsPaidQuery>(), default))
            .ReturnsAsync(false);

        //Act
        await Assert.ThrowsExactlyAsync<GrandException>(() =>
            _handler.Handle(new MarkAsPaidCommand { PaymentTransaction = transaction, CreatedBy = "staff@shop.com" },
                default));

        //Assert
        _historyMock.Verify(x => x.Record(It.IsAny<PaymentTransaction>(), It.IsAny<Order>(),
            It.IsAny<PaymentTransactionEntryType>(), It.IsAny<double>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>()), Times.Never);
        _paymentTransactionMock.Verify(c => c.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_OrderAwaitingApproval_StaysAwaitingAndRunsNoPaidProcessing()
    {
        //Arrange: the real status check and paid processing sit behind the mediator
        var order = new Order { OrderStatusId = (int)OrderStatusSystem.AwaitingApproval, OrderTotal = 10 };
        var messageProvider = new Mock<IOrderMessageProviderService>();
        var customerService = new Mock<ICustomerService>();
        var paidMediator = new Mock<IMediator>();
        var checkStatus = new CheckOrderStatusCommandHandler(paidMediator.Object, _orderServiceMock.Object,
            new OrderSettings());
        var paid = new ProcessOrderPaidCommandHandler(messageProvider.Object, customerService.Object,
            paidMediator.Object, new Mock<IPdfService>().Object, new Mock<ISettingService>().Object,
            new LanguageSettings(),
            new Mock<ILogger<ProcessOrderPaidCommandHandler>>().Object);
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanMarkPaymentTransactionAsPaidQuery>(), default))
            .ReturnsAsync(true);
        _mediatorMock.Setup(x => x.Send(It.IsAny<CheckOrderStatusCommand>(), default))
            .Returns((CheckOrderStatusCommand c, CancellationToken t) => checkStatus.Handle(c, t));
        _mediatorMock.Setup(x => x.Send(It.IsAny<ProcessOrderPaidCommand>(), default))
            .Returns((ProcessOrderPaidCommand c, CancellationToken t) => paid.Handle(c, t));
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);

        //Act
        await _handler.Handle(new MarkAsPaidCommand { PaymentTransaction = new PaymentTransaction() }, default);

        //Assert
        Assert.AreEqual(PaymentStatus.Paid, order.PaymentStatusId);
        Assert.AreEqual((int)OrderStatusSystem.AwaitingApproval, order.OrderStatusId);
        paidMediator.Verify(x => x.Publish(It.IsAny<OrderPaidEvent>(), It.IsAny<CancellationToken>()), Times.Never);
        messageProvider.VerifyNoOtherCalls();
    }
}