using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Payments;
using Grand.SharedKernel;
using Grand.Mediator;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class VoidCommandHandler : IRequestHandler<VoidCommand, IList<string>>
{
    private readonly ILogger<VoidCommandHandler> _logger;
    private readonly IMediator _mediator;
    private readonly IOrderService _orderService;
    private readonly IPaymentService _paymentService;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly IPaymentTransactionHistoryService _paymentTransactionHistoryService;

    public VoidCommandHandler(
        IOrderService orderService,
        IMediator mediator,
        IPaymentService paymentService,
        IPaymentTransactionService paymentTransactionService,
        ILogger<VoidCommandHandler> logger,
        IPaymentTransactionHistoryService paymentTransactionHistoryService)
    {
        _orderService = orderService;
        _mediator = mediator;
        _paymentService = paymentService;
        _paymentTransactionService = paymentTransactionService;
        _logger = logger;
        _paymentTransactionHistoryService = paymentTransactionHistoryService;
    }

    public async Task<IList<string>> Handle(VoidCommand command, CancellationToken cancellationToken)
    {
        var paymentTransaction = command.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        var canVoid = await _mediator.Send(new CanVoidQuery { PaymentTransaction = paymentTransaction },
            cancellationToken);
        if (!canVoid)
            throw new GrandException("Cannot do void for order.");

        VoidPaymentResult result;
        try
        {
            result = await _paymentService.Void(paymentTransaction) ??
                     throw new GrandException("The payment provider returned no result");
        }
        catch (Exception exc)
        {
            //an exception leaves the outcome unknown: a timeout may come after the gateway voided the payment
            return [await PaymentGatewayOutcome.RecordUnknown(_paymentTransactionService, _logger, paymentTransaction,
                "voided", exc)];
        }

        try
        {
            //event notification
            await _mediator.VoidPaymentTransactionDetailsEvent(result, paymentTransaction);
            if (!result.Success)
            {
                _logger.LogError("Error voiding order #{PaymentTransactionOrderCode}. Error: {Error}",
                    paymentTransaction.OrderCode, string.Join(". ", result.Errors));
                return result.Errors;
            }

            //update order info
            paymentTransaction.TransactionStatus = result.NewTransactionStatus;
            await _paymentTransactionService.UpdatePaymentTransaction(paymentTransaction);

            var order = await _orderService.GetOrderByGuid(paymentTransaction.OrderGuid);
            ArgumentNullException.ThrowIfNull(order);

            //a provider that voids later leaves the transaction as it was: nothing is voided yet
            if (paymentTransaction.TransactionStatus == TransactionStatus.Voided)
            {
                await _paymentTransactionHistoryService.Record(paymentTransaction, order,
                    PaymentTransactionEntryType.Void, paymentTransaction.TransactionAmount, command.CreatedBy);

                order.PaymentStatusId = PaymentStatus.Voided;
                await _orderService.UpdateOrder(order);

                //check order status
                await _mediator.Send(new CheckOrderStatusCommand { Order = order }, cancellationToken);
            }
        }
        catch (Exception exc) when (result.Success)
        {
            return [await PaymentGatewayOutcome.RecordNotSaved(_paymentTransactionService, _logger, paymentTransaction,
                "voided", exc)];
        }
        catch (Exception exc)
        {
            //the gateway refused: its errors are what the admin needs, the failed notification is only logged
            _logger.LogError(exc, "Error voiding order #{PaymentTransactionOrderCode}", paymentTransaction.OrderCode);
            return result.Errors;
        }

        return result.Errors;
    }
}