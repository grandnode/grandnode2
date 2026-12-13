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

public class CaptureCommandHandler : IRequestHandler<CaptureCommand, IList<string>>
{
    private readonly ILogger<CaptureCommandHandler> _logger;
    private readonly IMediator _mediator;
    private readonly IOrderService _orderService;
    private readonly IPaymentService _paymentService;
    private readonly IPaymentTransactionService _paymentTransaction;
    private readonly IPaymentTransactionHistoryService _paymentTransactionHistoryService;

    public CaptureCommandHandler(
        IPaymentService paymentService,
        IPaymentTransactionService paymentTransaction,
        IMediator mediator,
        IOrderService orderService,
        ILogger<CaptureCommandHandler> logger,
        IPaymentTransactionHistoryService paymentTransactionHistoryService)
    {
        _paymentService = paymentService;
        _paymentTransaction = paymentTransaction;
        _mediator = mediator;
        _orderService = orderService;
        _logger = logger;
        _paymentTransactionHistoryService = paymentTransactionHistoryService;
    }

    public async Task<IList<string>> Handle(CaptureCommand command, CancellationToken cancellationToken)
    {
        var paymentTransaction = command.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        var canCapture = await _mediator.Send(new CanCaptureQuery { PaymentTransaction = paymentTransaction },
            cancellationToken);
        if (!canCapture)
            throw new GrandException("Cannot do capture for order.");

        CapturePaymentResult result;
        try
        {
            result = await _paymentService.Capture(paymentTransaction) ??
                     throw new GrandException("The payment provider returned no result");
        }
        catch (Exception exc)
        {
            //an exception leaves the outcome unknown: a timeout may come after the gateway captured the payment
            return [await PaymentGatewayOutcome.RecordUnknown(_paymentTransaction, _logger, paymentTransaction,
                "captured", exc)];
        }

        try
        {
            //event notification
            await _mediator.CapturePaymentTransactionDetailsEvent(result, paymentTransaction);
            if (!result.Success)
            {
                _logger.LogError("Error capturing order code # {PaymentTransactionOrderCode}. Error: {Error}",
                    paymentTransaction.OrderCode, string.Join(". ", result.Errors));
                return result.Errors;
            }

            paymentTransaction = await _paymentTransaction.GetById(paymentTransaction.Id) ??
                                 throw new GrandException("The payment transaction was deleted while it was processed");
            //a capture the gateway settles later is not money in yet: it is paid, and recorded, when it is
            var captured = result.NewPaymentStatus == TransactionStatus.Paid
                ? paymentTransaction.AmountLeftToPay()
                : 0;
            paymentTransaction.PaidAmount += captured;
            paymentTransaction.CaptureTransactionId = result.CaptureTransactionId;
            paymentTransaction.CaptureTransactionResult = result.CaptureTransactionResult;
            paymentTransaction.TransactionStatus = result.NewPaymentStatus;

            await _paymentTransaction.UpdatePaymentTransaction(paymentTransaction);

            var order = await _orderService.GetOrderByGuid(paymentTransaction.OrderGuid);
            if (paymentTransaction.TransactionStatus == TransactionStatus.Paid)
                await _paymentTransactionHistoryService.Record(paymentTransaction, order,
                    PaymentTransactionEntryType.Capture, captured, command.CreatedBy,
                    result.CaptureTransactionId);

            if (order != null && paymentTransaction.TransactionStatus == TransactionStatus.Paid)
            {
                order.PaidAmount = paymentTransaction.PaidAmount;
                order.PaymentStatusId = PaymentStatus.Paid;
                order.PaidDateUtc = DateTime.UtcNow;
                await _orderService.UpdateOrder(order);
                await _mediator.Send(new CheckOrderStatusCommand { Order = order }, cancellationToken);
                if (order.PaymentStatusId == PaymentStatus.Paid)
                    await _mediator.Send(new ProcessOrderPaidCommand { Order = order }, cancellationToken);
            }
        }
        catch (Exception exc) when (result.Success)
        {
            return [await PaymentGatewayOutcome.RecordNotSaved(_paymentTransaction, _logger, paymentTransaction,
                "captured", exc)];
        }
        catch (Exception exc)
        {
            //the gateway refused: its errors are what the admin needs, the failed notification is only logged
            _logger.LogError(exc, "Error capturing order code # {PaymentTransactionOrderCode}", paymentTransaction.OrderCode);
            return result.Errors;
        }

        return result.Errors;
    }
}