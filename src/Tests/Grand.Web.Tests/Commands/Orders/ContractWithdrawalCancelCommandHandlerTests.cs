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
        _handler.Handle(new ContractWithdrawalCancelCommand { Order = _order }, CancellationToken.None);

    [TestMethod]
    public async Task Handle_NothingShipped_CancelledWithTheMessagesOfACancellation()
    {
        Assert.IsTrue(await Handle());

        Assert.IsNotNull(_cancel);
        Assert.AreSame(_order, _cancel.Order);
        //the customer's message is the acknowledgement of the withdrawal
        Assert.IsTrue(_cancel.NotifyCustomer);
        Assert.IsTrue(_cancel.NotifyStoreOwner);
        _orders.Verify(x => x.InsertOrderNote(It.Is<OrderNote>(n =>
            n.OrderId == "o1" && !n.DisplayToCustomer &&
            n.Note == "Withdrawal from the contract declared online before shipping - order cancelled")), Times.Once);
    }

    [TestMethod]
    [DataRow(PaymentStatus.Paid)]
    [DataRow(PaymentStatus.PartiallyRefunded)]
    public async Task Handle_Paid_NoteTellsTheStaffToRefund(PaymentStatus paymentStatus)
    {
        _order.PaymentStatusId = paymentStatus;
        //the cancellation may void the payment: what counts is the status before it
        _mediator.Setup(x => x.Send(It.IsAny<CancelOrderCommand>(), It.IsAny<CancellationToken>()))
            .Callback(() => _order.PaymentStatusId = PaymentStatus.Voided)
            .ReturnsAsync(true);

        await Handle();

        _orders.Verify(x => x.InsertOrderNote(It.Is<OrderNote>(n =>
            !n.DisplayToCustomer && n.Note!.Contains("refund the payment to the customer within 14 days"))), Times.Once);
    }

    [TestMethod]
    public async Task Handle_NotACancellation_NothingDone()
    {
        _cancellation = false;

        Assert.IsFalse(await Handle());

        Assert.IsNull(_cancel);
        _orders.Verify(x => x.InsertOrderNote(It.IsAny<OrderNote>()), Times.Never);
    }
}
