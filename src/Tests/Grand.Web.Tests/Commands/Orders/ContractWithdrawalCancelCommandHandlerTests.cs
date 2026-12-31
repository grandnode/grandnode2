using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Mediator;
using Grand.Web.Commands.Handler.Orders;
using Grand.Web.Commands.Models.Orders;
using Grand.Web.Features.Models.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Commands.Orders;

[TestClass]
public class ContractWithdrawalCancelCommandHandlerTests
{
    private const string RefundText = "release the authorization or refund the payment to the customer within 14 days";

    private readonly ContractWithdrawalCancelCommandHandler _handler;
    private readonly Mock<IMediator> _mediator = new();
    private readonly Order _order = new() { Id = "o1", PaymentStatusId = PaymentStatus.Pending };
    private readonly Mock<IOrderService> _orders = new();
    private bool _cancellation = true;
    private CancelOrderCommand? _cancel;

    public ContractWithdrawalCancelCommandHandlerTests()
    {
        _mediator.Setup(x => x.Send(It.IsAny<IsContractWithdrawalCancellation>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _cancellation);
        _mediator.Setup(x => x.Send(It.IsAny<CancelOrderCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<bool>, CancellationToken>((c, _) => _cancel = (CancelOrderCommand)c)
            .ReturnsAsync(true);
        _handler = new ContractWithdrawalCancelCommandHandler(_mediator.Object, _orders.Object);
    }

    private Task<bool> Handle() =>
        _handler.Handle(new ContractWithdrawalCancelCommand { Order = _order, Name = "Ann Smith", Email = "ann@example.com" },
            CancellationToken.None);

    [TestMethod]
    public async Task Handle_NothingShipped_CancelledWithTheMessagesOfACancellation()
    {
        Assert.IsTrue(await Handle());

        Assert.IsNotNull(_cancel);
        Assert.AreSame(_order, _cancel.Order);
        //the customer's message is the acknowledgement of the withdrawal
        Assert.IsTrue(_cancel.NotifyCustomer);
        Assert.IsTrue(_cancel.NotifyStoreOwner);
    }

    [TestMethod]
    public async Task Handle_Unpaid_StaffNoteWithWhoDeclaredItAndNoRefund()
    {
        await Handle();

        _orders.Verify(x => x.InsertOrderNote(It.Is<OrderNote>(n =>
            n.OrderId == "o1" && !n.DisplayToCustomer &&
            n.Note == "Withdrawal from the contract declared online before shipping by Ann Smith (ann@example.com) - order cancelled")),
            Times.Once);
    }

    [TestMethod]
    [DataRow(PaymentStatus.Authorized)]
    [DataRow(PaymentStatus.Paid)]
    [DataRow(PaymentStatus.PartiallyPaid)]
    [DataRow(PaymentStatus.PartiallyRefunded)]
    public async Task Handle_PaidOrAuthorized_NoteTellsTheStaffToRefund(PaymentStatus paymentStatus)
    {
        _order.PaymentStatusId = paymentStatus;
        //the cancellation may void the payment: what counts is the status before it
        _mediator.Setup(x => x.Send(It.IsAny<CancelOrderCommand>(), It.IsAny<CancellationToken>()))
            .Callback(() => _order.PaymentStatusId = PaymentStatus.Voided)
            .ReturnsAsync(true);

        await Handle();

        _orders.Verify(x => x.InsertOrderNote(It.Is<OrderNote>(n =>
            !n.DisplayToCustomer && n.Note!.Contains(RefundText))), Times.Once);
    }

    //the cancel reads the stored order and brings the caller's copy up to date
    [TestMethod]
    public async Task Handle_PaidSinceTheOrderWasRead_NoteTellsTheStaffToRefund()
    {
        _mediator.Setup(x => x.Send(It.IsAny<CancelOrderCommand>(), It.IsAny<CancellationToken>()))
            .Callback(() => _order.PaymentStatusId = PaymentStatus.Paid)
            .ReturnsAsync(true);

        await Handle();

        _orders.Verify(x => x.InsertOrderNote(It.Is<OrderNote>(n =>
            !n.DisplayToCustomer && n.Note!.Contains(RefundText))), Times.Once);
    }

    [TestMethod]
    [DataRow(PaymentStatus.Pending)]
    [DataRow(PaymentStatus.Voided)]
    [DataRow(PaymentStatus.Refunded)]
    public async Task Handle_NothingHeld_NoRefundInTheNote(PaymentStatus paymentStatus)
    {
        _order.PaymentStatusId = paymentStatus;

        await Handle();

        _orders.Verify(x => x.InsertOrderNote(It.Is<OrderNote>(n => n.Note!.Contains(RefundText))), Times.Never);
    }

    [TestMethod]
    public async Task Handle_NotACancellation_NothingDone()
    {
        _cancellation = false;

        Assert.IsFalse(await Handle());

        Assert.IsNull(_cancel);
        _orders.Verify(x => x.InsertOrderNote(It.IsAny<OrderNote>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_CancelledMeanwhileByAnotherCaller_CancelledWithoutASecondNote()
    {
        _mediator.Setup(x => x.Send(It.IsAny<CancelOrderCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        Assert.IsTrue(await Handle());

        _orders.Verify(x => x.InsertOrderNote(It.IsAny<OrderNote>()), Times.Never);
    }
}
