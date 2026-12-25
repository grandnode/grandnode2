using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Payments;
using Grand.Mediator;

namespace Grand.Business.Checkout.Queries.Handlers.Orders;

public class CanPartiallyRefundQueryHandler : IRequestHandler<CanPartiallyRefundQuery, bool>
{
    private readonly IPaymentService _paymentService;

    public CanPartiallyRefundQueryHandler(IPaymentService paymentService)
    {
        _paymentService = paymentService;
    }

    public async Task<bool> Handle(CanPartiallyRefundQuery request, CancellationToken cancellationToken)
    {
        var paymentTransaction = request.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        var amountToRefund = request.AmountToRefund;

        //the gateway may have done it already: it waits until someone checked the payment at the gateway
        if (paymentTransaction.GatewayCheckRequired)
            return false;

        if (paymentTransaction.TransactionAmount == 0)
            return false;

        //uncomment the lines below in order to allow this operation for cancelled orders
        //if (order.OrderStatus == OrderStatus.Cancelled)
        //    return false;

        var canBeRefunded = paymentTransaction.AmountLeftToRefund();
        if (canBeRefunded <= 0)
            return false;

        if (amountToRefund > canBeRefunded)
            return false;

        return paymentTransaction.TransactionStatus is TransactionStatus.Paid or TransactionStatus.PartialPaid
                   or TransactionStatus.PartiallyRefunded &&
               await _paymentService.SupportPartiallyRefund(paymentTransaction.PaymentMethodSystemName);
    }
}