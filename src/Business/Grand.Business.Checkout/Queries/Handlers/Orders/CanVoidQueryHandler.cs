using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Payments;
using Grand.Mediator;

namespace Grand.Business.Checkout.Queries.Handlers.Orders;

public class CanVoidQueryHandler : IRequestHandler<CanVoidQuery, bool>
{
    private readonly IPaymentService _paymentService;

    public CanVoidQueryHandler(IPaymentService paymentService)
    {
        _paymentService = paymentService;
    }

    public async Task<bool> Handle(CanVoidQuery request, CancellationToken cancellationToken)
    {
        var paymentTransaction = request.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        //the gateway may have done it already: it waits until someone checked the payment at the gateway
        if (paymentTransaction.GatewayCheckRequired)
            return false;

        if (paymentTransaction.TransactionAmount == 0)
            return false;

        return paymentTransaction.TransactionStatus == TransactionStatus.Authorized &&
               await _paymentService.SupportVoid(paymentTransaction.PaymentMethodSystemName);
    }
}