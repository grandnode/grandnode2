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
        var paid = order.PaymentStatusId is PaymentStatus.Paid or PaymentStatus.PartiallyRefunded;

        //the customer's message of a cancellation is the acknowledgement of the withdrawal
        await mediator.Send(new CancelOrderCommand { Order = order, NotifyCustomer = true, NotifyStoreOwner = true },
            cancellationToken);

        //cancelling a payment does not refund what was captured: the staff refund it as for a returned item
        await orderService.InsertOrderNote(new OrderNote {
            Note = paid
                ? "Withdrawal from the contract declared online before shipping - order cancelled. The order was paid: refund the payment to the customer within 14 days"
                : "Withdrawal from the contract declared online before shipping - order cancelled",
            DisplayToCustomer = false,
            OrderId = order.Id
        });
        return true;
    }
}
