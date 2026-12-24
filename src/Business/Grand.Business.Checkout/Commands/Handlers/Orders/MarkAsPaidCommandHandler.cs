using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Data;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.SharedKernel;
using Grand.Mediator;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class MarkAsPaidCommandHandler : IRequestHandler<MarkAsPaidCommand, bool>
{
    private readonly IMediator _mediator;
    private readonly IOrderService _orderService;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly IPaymentTransactionHistoryService _paymentTransactionHistoryService;
    private readonly IResourceLock _resourceLock;

    public MarkAsPaidCommandHandler(
        IMediator mediator,
        IOrderService orderService,
        IPaymentTransactionService paymentTransactionService,
        IPaymentTransactionHistoryService paymentTransactionHistoryService,
        IResourceLock resourceLock)
    {
        _mediator = mediator;
        _orderService = orderService;
        _paymentTransactionService = paymentTransactionService;
        _paymentTransactionHistoryService = paymentTransactionHistoryService;
        _resourceLock = resourceLock;
    }

    public async Task<bool> Handle(MarkAsPaidCommand request, CancellationToken cancellationToken)
    {
        var paymentTransaction = request.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        double paid;
        Order? order;
        //two deliveries of the same gateway event, or one racing staff, would both find the payment still open and
        //both send the order paid: the stored state is checked and changed while no other caller can do the same
        await using (await _resourceLock.Acquire([$"PaymentTransaction:{paymentTransaction.Id}"], cancellationToken))
        {
            //the caller's copy may have been read before another caller marked it paid
            var stored = await _paymentTransactionService.GetById(paymentTransaction.Id) ?? paymentTransaction;
            var canMarkOrderAsPaid =
                await _mediator.Send(new CanMarkPaymentTransactionAsPaidQuery { PaymentTransaction = stored },
                    cancellationToken);
            if (!canMarkOrderAsPaid)
                throw new GrandException("You can't mark this Payment Transaction as paid");

            //what the payment method reports it took, else what was still to pay
            paid = request.Amount ?? stored.AmountLeftToPay();
            //an order edit may have changed the amount since the caller read it
            paymentTransaction.TransactionAmount = stored.TransactionAmount;
            paymentTransaction.CurrencyRate = stored.CurrencyRate;
            paymentTransaction.TransactionStatus = TransactionStatus.Paid;
            paymentTransaction.PaidAmount = paymentTransaction.TransactionAmount;

            await _paymentTransactionService.UpdatePaymentTransaction(paymentTransaction);

            //a cancellation takes the same lock before it reads the order again, so it finds the payment and the status
            //it led to, and this copy of the order is not saved over what the cancellation gives back
            order = await _orderService.GetOrderByGuid(paymentTransaction.OrderGuid);
            ArgumentNullException.ThrowIfNull(order);

            order.PaidAmount = paymentTransaction.PaidAmount;
            order.PaymentStatusId = PaymentStatus.Paid;
            order.PaidDateUtc = DateTime.UtcNow;
            await _orderService.UpdateOrder(order);

            await _paymentTransactionHistoryService.Record(paymentTransaction, order, PaymentTransactionEntryType.Payment,
                paid, request.CreatedBy, request.Reference, request.Note);

            await _mediator.Send(new CheckOrderStatusCommand { Order = order }, cancellationToken);
        }

        if (order.PaymentStatusId == PaymentStatus.Paid)
            await _mediator.Send(new ProcessOrderPaidCommand { Order = order }, cancellationToken);
        return true;
    }
}