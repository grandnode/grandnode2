using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Events.Checkout.Orders;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.SharedKernel;
using Grand.Mediator;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class RefundCommandHandler : IRequestHandler<RefundCommand, IList<string>>
{
    private readonly LanguageSettings _languageSettings;
    private readonly ILogger<RefundCommandHandler> _logger;
    private readonly IMediator _mediator;
    private readonly IOrderMessageProviderService _orderMessageProviderService;
    private readonly IOrderService _orderService;
    private readonly IPaymentService _paymentService;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly IPaymentTransactionHistoryService _paymentTransactionHistoryService;

    public RefundCommandHandler(
        IMediator mediator,
        IPaymentService paymentService,
        IPaymentTransactionService paymentTransactionService,
        IOrderService orderService,
        IOrderMessageProviderService orderMessageProviderService,
        ILogger<RefundCommandHandler> logger,
        LanguageSettings languageSettings,
        IPaymentTransactionHistoryService paymentTransactionHistoryService)
    {
        _mediator = mediator;
        _paymentService = paymentService;
        _paymentTransactionService = paymentTransactionService;
        _orderService = orderService;
        _orderMessageProviderService = orderMessageProviderService;
        _logger = logger;
        _languageSettings = languageSettings;
        _paymentTransactionHistoryService = paymentTransactionHistoryService;
    }


    public async Task<IList<string>> Handle(RefundCommand command, CancellationToken cancellationToken)
    {
        var paymentTransaction = command.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        //the whole paid amount is refunded, so nothing may have been refunded before
        var canRefund = await _mediator.Send(new CanRefundQuery { PaymentTransaction = paymentTransaction },
            cancellationToken);
        if (!canRefund)
            throw new GrandException("You can't refund this payment transaction");

        var request = new RefundPaymentRequest {
            PaymentTransaction = paymentTransaction,
            AmountToRefund = paymentTransaction.PaidAmount,
            IsPartialRefund = false
        };
        RefundPaymentResult result;
        try
        {
            result = await _paymentService.Refund(request) ??
                     throw new GrandException("The payment provider returned no result");
        }
        catch (Exception exc)
        {
            //an exception leaves the outcome unknown: a timeout may come after the gateway refunded the payment
            return [await PaymentGatewayOutcome.RecordUnknown(_paymentTransactionService, _logger, paymentTransaction,
                "refunded", exc)];
        }

        if (!result.Success)
        {
            _logger.LogError("Error refunding order #{PaymentTransactionOrderCode}. Error: {Error}",
                paymentTransaction.OrderCode, string.Join(". ", result.Errors));
            return result.Errors;
        }

        Order? order;
        try
        {
            paymentTransaction.RefundedAmount += request.AmountToRefund;
            //a provider that gives no status leaves the one the refunded amount comes to, as the partial
            //refund sets it: a transaction left pending could be marked as paid again
            paymentTransaction.TransactionStatus = result.NewTransactionStatus != TransactionStatus.Pending
                ? result.NewTransactionStatus
                : paymentTransaction.TransactionStatusAfterRefund();
            await _paymentTransactionService.UpdatePaymentTransaction(paymentTransaction);

            order = await _orderService.GetOrderByGuid(paymentTransaction.OrderGuid);
            ArgumentNullException.ThrowIfNull(order);

            //update order info
            order.RefundedAmount += request.AmountToRefund;
            order.PaymentStatusId = paymentTransaction.PaymentStatusAfterRefund();
            await _orderService.UpdateOrder(order);
            await _paymentTransactionHistoryService.Record(paymentTransaction, order, PaymentTransactionEntryType.Refund,
                request.AmountToRefund, command.CreatedBy);

            //check order status
            await _mediator.Send(new CheckOrderStatusCommand { Order = order }, cancellationToken);
        }
        catch (Exception exc)
        {
            return [await PaymentGatewayOutcome.RecordNotSaved(_paymentTransactionService, _logger, paymentTransaction,
                "refunded", exc)];
        }

        //the refund is saved: each notice and the event run on their own, and one that fails is only logged
        await AfterRefund(paymentTransaction, "the store owner's notice", () =>
            _orderMessageProviderService.SendOrderRefundedStoreOwnerMessage(order, request.AmountToRefund,
                _languageSettings.DefaultAdminLanguageId));
        await AfterRefund(paymentTransaction, "the customer's notice", () =>
            _orderMessageProviderService.SendOrderRefundedCustomerMessage(order, request.AmountToRefund,
                order.CustomerLanguageId));
        await AfterRefund(paymentTransaction, "the refunded event", () =>
            _mediator.Publish(new PaymentTransactionRefundedEvent(paymentTransaction, request.AmountToRefund),
                cancellationToken));

        return result.Errors;
    }

    private async Task AfterRefund(PaymentTransaction paymentTransaction, string what, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exc)
        {
            _logger.LogError(exc, "Order #{PaymentTransactionOrderCode} was refunded, but {What} failed",
                paymentTransaction.OrderCode, what);
        }
    }
}