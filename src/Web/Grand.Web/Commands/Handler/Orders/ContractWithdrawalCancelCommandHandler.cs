using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Mediator;
using Grand.Web.Commands.Models.Orders;
using Grand.Web.Features.Models.Orders;

namespace Grand.Web.Commands.Handler.Orders;

public class ContractWithdrawalCancelCommandHandler(IMediator mediator, IOrderService orderService)
    : IRequestHandler<ContractWithdrawalCancelCommand, bool>
{
    public async Task<bool> Handle(ContractWithdrawalCancelCommand request, CancellationToken cancellationToken)
    {
        var order = request.Order;
        if (!await mediator.Send(new IsContractWithdrawalCancellation { Order = order }, cancellationToken))
            return false;

        //read before the cancellation, which may void the payment
        var paid = MoneyTakenOrHeld(order);

        //the customer's message of a cancellation is the acknowledgement of the withdrawal. False when another caller
        //(a second confirmation sent at the same moment) cancelled the order meanwhile: it is cancelled, and noted once
        if (!await mediator.Send(
                new CancelOrderCommand { Order = order, NotifyCustomer = true, NotifyStoreOwner = true },
                cancellationToken))
            return true;

        //who declared it, as the return of a withdrawal keeps. Cancelling a payment does not refund what was captured,
        //and some providers neither void an authorization nor let the panel refund a cancelled one
        var note = $"Withdrawal from the contract declared online before shipping by {request.Name} ({request.Email}) - order cancelled";
        //and after it: the cancel reads the stored order, so a payment that arrived meanwhile shows now
        if (paid || MoneyTakenOrHeld(order))
            note += ". The order was paid or authorized: release the authorization or refund the payment to the customer within 14 days, with the payment provider or offline";
        await orderService.InsertOrderNote(new OrderNote {
            Note = note,
            DisplayToCustomer = false,
            OrderId = order.Id
        });
        return true;
    }

    private static bool MoneyTakenOrHeld(Order order)
    {
        return order.PaymentStatusId is PaymentStatus.Authorized or PaymentStatus.Paid
            or PaymentStatus.PartiallyPaid or PaymentStatus.PartiallyRefunded;
    }
}
