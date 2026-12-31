using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Data;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.SharedKernel;
using Grand.Mediator;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class PartiallyPaidOfflineCommandHandler : IRequestHandler<PartiallyPaidOfflineCommand, bool>
{
    private readonly IMediator _mediator;
    private readonly IOrderService _orderService;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly IPaymentTransactionHistoryService _paymentTransactionHistoryService;
    private readonly IResourceLock _resourceLock;

    public PartiallyPaidOfflineCommandHandler(
        IOrderService orderService,
        IPaymentTransactionService paymentTransactionService,
        IMediator mediator,
        IPaymentTransactionHistoryService paymentTransactionHistoryService,
        IResourceLock resourceLock)
    {
        _resourceLock = resourceLock;
        _orderService = orderService;
        _paymentTransactionService = paymentTransactionService;
        _mediator = mediator;
        _orderService = orderService;
        _paymentTransactionHistoryService = paymentTransactionHistoryService;
    }

    public async Task<bool> Handle(PartiallyPaidOfflineCommand command, CancellationToken cancellationToken)
    {
        var paymentTransaction = command.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        var amountToPaid = command.AmountToPaid;

        var canPartiallyPaidOffline =
            await _mediator.Send(
                new CanPartiallyPaidOfflineQuery
                    { PaymentTransaction = paymentTransaction, AmountToPaid = amountToPaid }, cancellationToken);
        if (!canPartiallyPaidOffline)
            throw new GrandException("You can't partially paid (offline) this transaction");
        Order? order;
        //the lock a cancel holds while it checks the payment and saves the order
        await using (await _resourceLock.Acquire([$"PaymentTransaction:{paymentTransaction.Id}"], cancellationToken))
        {
            //checked before the payment is written, which would otherwise stay paid without an order
            order = await _orderService.GetOrderByGuid(paymentTransaction.OrderGuid)
                    ?? throw new GrandException("The payment transaction has no order");

            paymentTransaction.PaidAmount += amountToPaid;
            paymentTransaction.TransactionStatus = paymentTransaction.PaidAmount >= paymentTransaction.TransactionAmount
                ? TransactionStatus.Paid
                : TransactionStatus.PartialPaid;
            await _paymentTransactionService.UpdatePaymentTransaction(paymentTransaction);

            //update order info
            order.PaidAmount += amountToPaid;
            order.PaymentStatusId =
                order.PaidAmount >= order.OrderTotal ? PaymentStatus.Paid : PaymentStatus.PartiallyPaid;
            await _orderService.UpdateOrder(order);
        }

        await _paymentTransactionHistoryService.Record(paymentTransaction, order, PaymentTransactionEntryType.Payment,
            amountToPaid, command.CreatedBy, command.Reference, command.Note);

        //check order status
        await _mediator.Send(new CheckOrderStatusCommand { Order = order }, cancellationToken);

        if (order.PaymentStatusId == PaymentStatus.Paid)
            await _mediator.Send(new ProcessOrderPaidCommand { Order = order }, cancellationToken);

        return true;
    }
}