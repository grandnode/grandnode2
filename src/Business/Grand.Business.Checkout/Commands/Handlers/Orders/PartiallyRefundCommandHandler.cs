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

public class PartiallyRefundCommandHandler : IRequestHandler<PartiallyRefundCommand, IList<string>>
{
    private readonly LanguageSettings _languageSettings;
    private readonly ILogger<PartiallyRefundCommandHandler> _logger;
    private readonly IMediator _mediator;
    private readonly IOrderMessageProviderService _orderMessageProviderService;
    private readonly IOrderService _orderService;
    private readonly IPaymentService _paymentService;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly IPaymentTransactionHistoryService _paymentTransactionHistoryService;

    public PartiallyRefundCommandHandler(
        IPaymentService paymentService,
        IPaymentTransactionService paymentTransactionService,
        IMediator mediator,
        IOrderMessageProviderService orderMessageProviderService,
        ILogger<PartiallyRefundCommandHandler> logger,
        IOrderService orderService,
        LanguageSettings languageSettings,
        IPaymentTransactionHistoryService paymentTransactionHistoryService)
    {
        _paymentService = paymentService;
        _paymentTransactionService = paymentTransactionService;
        _orderService = orderService;
        _mediator = mediator;
        _orderMessageProviderService = orderMessageProviderService;
        _logger = logger;
        _languageSettings = languageSettings;
        _paymentTransactionHistoryService = paymentTransactionHistoryService;
    }

    public async Task<IList<string>> Handle(PartiallyRefundCommand command, CancellationToken cancellationToken)
    {
        var paymentTransaction = command.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        var amountToRefund = command.AmountToRefund;

        var canPartiallyRefund =
            await _mediator.Send(
                new CanPartiallyRefundQuery
                    { AmountToRefund = amountToRefund, PaymentTransaction = paymentTransaction }, cancellationToken);
        if (!canPartiallyRefund)
            throw new GrandException("Cannot do partial refund for order.");

        var request = new RefundPaymentRequest {
            PaymentTransaction = paymentTransaction,
            AmountToRefund = amountToRefund,
            IsPartialRefund = true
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
            paymentTransaction = await _paymentTransactionService.GetById(paymentTransaction.Id) ??
                                 throw new GrandException("The payment transaction was deleted while it was processed");
            paymentTransaction.RefundedAmount += amountToRefund;
            //a provider that gives no status leaves the one the refunded amount comes to, as the offline partial
            //refund sets it: a transaction left pending could not be refunded again
            paymentTransaction.TransactionStatus = result.NewTransactionStatus != TransactionStatus.Pending
                ? result.NewTransactionStatus
                : paymentTransaction.TransactionStatusAfterRefund();
            await _paymentTransactionService.UpdatePaymentTransaction(paymentTransaction);

            order = await _orderService.GetOrderByGuid(paymentTransaction.OrderGuid);
            ArgumentNullException.ThrowIfNull(order);

            //total amount refunded: every partial refund counts, whatever status the provider gave the
            //transaction, as the offline partial refund counts it; refunded once all that was paid is back
            order.RefundedAmount += amountToRefund;
            order.PaymentStatusId = paymentTransaction.PaymentStatusAfterRefund();
            await _orderService.UpdateOrder(order);
            await _paymentTransactionHistoryService.Record(paymentTransaction, order, PaymentTransactionEntryType.Refund,
                amountToRefund, command.CreatedBy, command.Reference, command.Note);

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
            _orderMessageProviderService.SendOrderRefundedStoreOwnerMessage(order, amountToRefund,
                _languageSettings.DefaultAdminLanguageId));
        await AfterRefund(paymentTransaction, "the customer's notice", () =>
            _orderMessageProviderService.SendOrderRefundedCustomerMessage(order, amountToRefund,
                order.CustomerLanguageId));
        await AfterRefund(paymentTransaction, "the refunded event", () =>
            _mediator.Publish(new PaymentTransactionRefundedEvent(paymentTransaction, amountToRefund),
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