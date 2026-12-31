using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Events.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Data;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Mediator;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class MarkAsAuthorizedCommandHandler : IRequestHandler<MarkAsAuthorizedCommand, bool>
{
    private readonly IMediator _mediator;
    private readonly IOrderService _orderService;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly IPaymentTransactionHistoryService _paymentTransactionHistoryService;
    private readonly IResourceLock _resourceLock;

    public MarkAsAuthorizedCommandHandler(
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
        _paymentTransactionHistoryService = paymentTransactionHistoryService;
    }

    public async Task<bool> Handle(MarkAsAuthorizedCommand request, CancellationToken cancellationToken)
    {
        var paymentTransaction = request.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        Order? order;
        //the lock a cancel holds while it checks the payment and saves the order
        await using (await _resourceLock.Acquire([$"PaymentTransaction:{paymentTransaction.Id}"], cancellationToken))
        {
            paymentTransaction.TransactionStatus = TransactionStatus.Authorized;
            await _paymentTransactionService.UpdatePaymentTransaction(paymentTransaction);

            order = await _orderService.GetOrderByGuid(paymentTransaction.OrderGuid);
            ArgumentNullException.ThrowIfNull(order);

            order.PaymentStatusId = PaymentStatus.Authorized;
            await _orderService.UpdateOrder(order);
        }

        await _paymentTransactionHistoryService.Record(paymentTransaction, order,
            PaymentTransactionEntryType.Authorization, paymentTransaction.TransactionAmount, request.CreatedBy);

        //event notification
        await _mediator.Publish(new PaymentTransactionMarkAsAuthorizedEvent(paymentTransaction), cancellationToken);

        //check order status
        await _mediator.Send(new CheckOrderStatusCommand { Order = order }, cancellationToken);

        return true;
    }
}