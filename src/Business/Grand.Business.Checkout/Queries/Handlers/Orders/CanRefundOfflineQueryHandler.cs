using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Payments;
using Grand.Mediator;

namespace Grand.Business.Checkout.Queries.Handlers.Orders;

public class CanRefundOfflineQueryHandler : IRequestHandler<CanRefundOfflineQuery, bool>
{
    public Task<bool> Handle(CanRefundOfflineQuery request, CancellationToken cancellationToken)
    {
        var paymentTransaction = request.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        if (paymentTransaction.TransactionAmount == 0)
            return Task.FromResult(false);

        //refund cannot be made if previously a partial refund has been already done. only other partial refund can be made in this case
        if (paymentTransaction.RefundedAmount > 0)
            return Task.FromResult(false);

        //the refund gives back what was paid, so nothing paid leaves nothing to refund
        if (paymentTransaction.PaidAmount <= 0)
            return Task.FromResult(false);

        //the same payments as the online refund
        return Task.FromResult(paymentTransaction.TransactionStatus is TransactionStatus.Paid
            or TransactionStatus.PartialPaid or TransactionStatus.PartiallyRefunded);
    }
}