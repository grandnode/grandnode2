using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Payments;
using Grand.Mediator;

namespace Grand.Business.Checkout.Queries.Handlers.Orders;

public class CanCaptureQueryHandler : IRequestHandler<CanCaptureQuery, bool>
{
    private readonly IPaymentService _paymentService;

    public CanCaptureQueryHandler(IPaymentService paymentService)
    {
        _paymentService = paymentService;
    }

    public async Task<bool> Handle(CanCaptureQuery request, CancellationToken cancellationToken)
    {
        var paymentTransaction = request.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        //the gateway may have done it already: it waits until someone checked the payment at the gateway
        if (paymentTransaction.GatewayCheckRequired)
            return false;

        if (paymentTransaction.TransactionStatus is TransactionStatus.Canceled or TransactionStatus.Pending)
            return false;

        return paymentTransaction.TransactionStatus == TransactionStatus.Authorized &&
               await _paymentService.SupportCapture(paymentTransaction.PaymentMethodSystemName);
    }
}