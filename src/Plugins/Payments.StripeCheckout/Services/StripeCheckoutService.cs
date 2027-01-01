using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Infrastructure;
using Grand.Mediator;
using Microsoft.Extensions.Logging;
using System.Diagnostics.CodeAnalysis;
using Stripe;
using Stripe.Checkout;

namespace Payments.StripeCheckout.Services;

public class StripeCheckoutService : IStripeCheckoutService
{
    private const string OrderGuidKey = "order_guid";
    private const string RecurringPaymentIdKey = "recurring_payment_id";

    //the first invoice of a subscription pays the order the customer placed, each renewal one cycle; any other
    //(an update or a one-off invoice made in the Stripe dashboard) is not a cycle of the recurring payment
    private const string SubscriptionCreate = "subscription_create";
    private const string SubscriptionCycle = "subscription_cycle";

    //one client for every store: it keeps the connections, and a call to Stripe never holds a webhook, a checkout or
    //a cancel for long; no retry, so a slow Stripe costs one timeout and the webhook is resent or the action repeated
    private static readonly IHttpClient SharedHttpClient = new SystemNetHttpClient(
        new HttpClient { Timeout = StripeCheckoutDefaults.RequestTimeout }, 0);

    private readonly ILogger<StripeCheckoutService> _logger;
    private readonly IMediator _mediator;
    private readonly IOrderService _orderService;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly IRecurringPaymentService _recurringPaymentService;
    private readonly ISettingService _settingService;
    private readonly StripeCheckoutPaymentSettings _stripeCheckoutPaymentSettings;
    private readonly IContextAccessor _contextAccessor;

    public StripeCheckoutService(
        IContextAccessor contextAccessor,
        StripeCheckoutPaymentSettings stripeCheckoutPaymentSettings,
        ILogger<StripeCheckoutService> logger,
        IMediator mediator,
        IOrderService orderService,
        IPaymentTransactionService paymentTransactionService,
        IRecurringPaymentService recurringPaymentService,
        ISettingService settingService)
    {
        _contextAccessor = contextAccessor;
        _stripeCheckoutPaymentSettings = stripeCheckoutPaymentSettings;
        _logger = logger;
        _mediator = mediator;
        _orderService = orderService;
        _paymentTransactionService = paymentTransactionService;
        _recurringPaymentService = recurringPaymentService;
        _settingService = settingService;
    }

    public async Task<string> CreateRedirectUrl(Order order)
    {
        var session = await CreateUrlSession(order);
        return session.Url;
    }

    public async Task<IList<string>> Refund(PaymentTransaction paymentTransaction, double? amount)
    {
        //a payment staff marked as paid by hand never went through Stripe
        if (string.IsNullOrEmpty(paymentTransaction.AuthorizationTransactionId))
            return ["The payment has no Stripe payment id. Check the Stripe dashboard: if Stripe took the money, refund it there, then record the refund offline."];

        //the refund is made in the panel, whose store is not the order's: the key comes from the
        //transaction's store, as two stores may use two Stripe accounts
        var settings = await _settingService.LoadSetting<StripeCheckoutPaymentSettings>(paymentTransaction.StoreId);
        if (string.IsNullOrEmpty(settings.ApiKey))
            return ["The Stripe API key is not set for the store of this payment."];

        //in the smallest unit of the currency, as the session was created; a full refund leaves the amount to
        //Stripe, which refunds what is left of the charge
        var currencyCode = paymentTransaction.CurrencyCode;
        var amountInSmallestUnit = amount.HasValue
            ? (long)Math.Round(StripeAmount.ToMinorUnits(amount.Value, currencyCode))
            : (long?)null;
        var recordedInSmallestUnit = (long)Math.Round(StripeAmount.ToMinorUnits(paymentTransaction.RefundedAmount, currencyCode));
        try
        {
            var refundService = new RefundService(CreateStripeClient(settings.ApiKey));
            var refunds = await refundService.ListAsync(new RefundListOptions {
                PaymentIntent = paymentTransaction.AuthorizationTransactionId,
                Limit = 100
            });
            //Stripe keeps an idempotency key for 24 hours only, so a refund Stripe made but the shop did not
            //save is caught here instead: refunding again would pay it out twice
            var refundedInSmallestUnit = refunds.Data.Where(r => r.Status is not ("failed" or "canceled")).Sum(r => r.Amount);
            if (refundedInSmallestUnit > recordedInSmallestUnit)
                return [$"Stripe has refunded {StripeAmount.Format(refundedInSmallestUnit, currencyCode)} of this payment, more than the {StripeAmount.Format(recordedInSmallestUnit, currencyCode)} recorded here. Check the Stripe dashboard and record the missing refund offline."];

            var refund = await refundService.CreateAsync(
                new RefundCreateOptions {
                    PaymentIntent = paymentTransaction.AuthorizationTransactionId,
                    Amount = amountInSmallestUnit
                },
                //a double submit sends the same key, so Stripe pays out once; any refund made since, a failed
                //one included, changes the key, as Stripe would replay a failure saved under the old one
                new RequestOptions {
                    IdempotencyKey =
                        $"{paymentTransaction.Id}-refund-{refunds.Data.Count}-{amountInSmallestUnit?.ToString() ?? "full"}"
                });
            //the request that made the refund records it; a replay must not record it a second time
            if (refund.StripeResponse?.Headers != null
                && refund.StripeResponse.Headers.TryGetValues("Idempotent-Replayed", out var replayed)
                && replayed.Contains("true"))
                return [$"Stripe refund {refund.Id} was already made by an earlier request. Reload the payment before refunding again."];
            //a pending refund is accepted: Stripe settles card refunds later
            if (refund.Status is "failed" or "canceled")
                return [$"Stripe refund {refund.Id} {refund.Status}."];
        }
        catch (StripeException e)
        {
            _logger.LogError(e, "Stripe refund of order #{OrderCode} failed", paymentTransaction.OrderCode);
            return [e.StripeError?.Message ?? e.Message];
        }
        catch (Exception e)
        {
            //a timeout leaves it unknown whether Stripe refunded; the check above catches a refund made after all
            _logger.LogError(e, "Stripe refund of order #{OrderCode} failed", paymentTransaction.OrderCode);
            return [$"Stripe could not be reached ({e.Message}). Check the Stripe dashboard before refunding again."];
        }

        return [];
    }

    public async Task<IList<string>> CancelSubscription(RecurringPayment recurringPayment)
    {
        if (string.IsNullOrEmpty(recurringPayment.ProviderReference))
            return ["The recurring payment has no Stripe subscription id. Check the Stripe dashboard and cancel the subscription there."];

        //cancelled from the panel or My account, or by the shop when the cycles are paid: the key comes from the
        //recurring payment's store, as two stores may use two Stripe accounts
        var settings = await _settingService.LoadSetting<StripeCheckoutPaymentSettings>(recurringPayment.StoreId);
        if (string.IsNullOrEmpty(settings.ApiKey))
            return ["The Stripe API key is not set for the store of this recurring payment."];

        var subscriptionService = new SubscriptionService(CreateStripeClient(settings.ApiKey));
        try
        {
            //at once and without a refund: the cycle paid last stays paid, nothing more is charged
            var subscription = await subscriptionService.CancelAsync(recurringPayment.ProviderReference);
            return subscription.Status == "canceled"
                ? []
                : [$"Stripe left subscription {subscription.Id} {subscription.Status}."];
        }
        catch (StripeException e)
        {
            //Stripe refuses to cancel a subscription twice: one it ended already is what was asked for
            if (await IsSubscriptionCanceled(subscriptionService, recurringPayment.ProviderReference))
                return [];

            _logger.LogError(e, "Stripe subscription {SubscriptionId} could not be cancelled",
                recurringPayment.ProviderReference);
            return [e.StripeError?.Message ?? e.Message];
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Stripe subscription {SubscriptionId} could not be cancelled",
                recurringPayment.ProviderReference);
            return [$"Stripe could not be reached ({e.Message}). Try again, or cancel the subscription in the Stripe dashboard."];
        }
    }

    private async Task<bool> IsSubscriptionCanceled(SubscriptionService subscriptionService, string subscriptionId)
    {
        try
        {
            return (await subscriptionService.GetAsync(subscriptionId)).Status == "canceled";
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Stripe subscription {SubscriptionId} could not be read", subscriptionId);
            return false;
        }
    }

    public async Task<bool> WebHookProcessPayment(string stripeSignature, string json)
    {
        Event stripeEvent;
        try
        {
            var secret = _stripeCheckoutPaymentSettings.WebhookEndpointSecret;
            if (string.IsNullOrWhiteSpace(secret))
                throw new InvalidOperationException("The webhook secret is not set for the store of this request");
            stripeEvent = EventUtility.ConstructEvent(json, stripeSignature, secret);
        }
        catch (Exception e)
        {
            //a wrong or rotated signing secret must not drop payments silently; a warning without the stack, as anyone
            //can post to the webhook
            _logger.LogWarning("Stripe webhook: the event could not be verified: {Error}", e.Message);
            throw;
        }

        //an event that fails throws, so the webhook answers with an error and Stripe sends it again; the recurring
        //payment commands record each report once, and an order paid already is not paid again
        try
        {
            switch (stripeEvent.Type)
            {
                case EventTypes.PaymentIntentSucceeded:
                    await CreatePaymentTransaction(stripeEvent.Id, stripeEvent.Data.Object as PaymentIntent);
                    return true;
                case EventTypes.CheckoutSessionCompleted:
                    await RecordSubscriptionStarted(stripeEvent.Id, stripeEvent.Data.Object as Session);
                    return true;
                case EventTypes.InvoicePaid:
                    await RecordInvoicePaid(stripeEvent.Id, stripeEvent.Data.Object as Invoice);
                    return true;
                case EventTypes.InvoicePaymentFailed:
                    await RecordInvoiceFailed(stripeEvent.Id, stripeEvent.Data.Object as Invoice);
                    return true;
                case EventTypes.CustomerSubscriptionDeleted:
                    await RecordSubscriptionEnded(stripeEvent.Id, stripeEvent.Data.Object as Subscription);
                    return true;
            }
        }
        catch (Exception e)
        {
            //the event id finds the delivery in the Stripe dashboard
            _logger.LogError(e, "Stripe webhook: the event {EventId} of type {EventType} could not be processed",
                stripeEvent.Id, stripeEvent.Type);
            throw;
        }

        return false;
    }

    /// <summary>
    ///     An event names its order or recurring payment by id, whichever store it belongs to: it is taken only when that
    ///     store's webhook secret is the one the event was verified with, as it is for stores sharing one endpoint.
    /// </summary>
    private async Task<bool> IsSignedForStore(string eventId, string? storeId)
    {
        var settings = await _settingService.LoadSetting<StripeCheckoutPaymentSettings>(storeId);
        if (settings.WebhookEndpointSecret == _stripeCheckoutPaymentSettings.WebhookEndpointSecret)
            return true;

        //the webhook answers 200 either way, so an endpoint of another store on the same Stripe account keeps working
        _logger.LogError("Stripe event {EventId}: it is not signed with the webhook secret of store {StoreId}, " +
                         "whose payment it names; nothing was recorded", eventId, storeId);
        return false;
    }

    private async Task<bool> IsRecurringPaymentSignedForStore(string eventId, string recurringPaymentId)
    {
        var recurringPayment = await _recurringPaymentService.GetRecurringPaymentById(recurringPaymentId);
        return recurringPayment != null && await IsSignedForStore(eventId, recurringPayment.StoreId);
    }

    private async Task RecordSubscriptionStarted(string eventId, Session? session)
    {
        //a one-off payment has no subscription; its payment intent marks the order paid
        if (session is not { Mode: "subscription" } || string.IsNullOrEmpty(session.SubscriptionId) ||
            session.Metadata == null || !session.Metadata.TryGetValue(RecurringPaymentIdKey, out var recurringPaymentId))
            return;

        if (!await IsRecurringPaymentSignedForStore(eventId, recurringPaymentId))
            return;

        await _mediator.Send(new RecordRecurringPaymentReferenceCommand {
            RecurringPaymentId = recurringPaymentId, ProviderReference = session.SubscriptionId
        });
    }

    private async Task RecordInvoicePaid(string eventId, Invoice? invoice)
    {
        if (!IsRecurringCycle(invoice, out var subscription, out var recurringPaymentId))
            return;

        //in the smallest unit of the currency, as the price was created
        var amount = StripeAmount.FromMinorUnits(invoice.AmountPaid, invoice.Currency);
        if (invoice.BillingReason == SubscriptionCreate)
            await MarkInitialOrderPaid(eventId, invoice, subscription.Metadata, amount);

        if (!await IsRecurringPaymentSignedForStore(eventId, recurringPaymentId))
            return;

        await _mediator.Send(new RecordRecurringPaymentCycleCommand {
            RecurringPaymentId = recurringPaymentId,
            ProviderReference = subscription.SubscriptionId,
            CycleReference = invoice.Id,
            Amount = amount,
            PaidOnUtc = invoice.StatusTransitions?.PaidAt ?? DateTime.UtcNow,
            //the end of the period the invoice paid for is when Stripe charges the next one
            NextPaymentDateUtc = invoice.Lines?.Data?.FirstOrDefault()?.Period?.End
        });
    }

    private async Task MarkInitialOrderPaid(string eventId, Invoice invoice, Dictionary<string, string> metadata,
        double amount)
    {
        if (metadata?.TryGetValue(OrderGuidKey, out var value) != true || !Guid.TryParse(value, out var orderGuid))
        {
            _logger.LogError("Stripe invoice {InvoiceId}: the subscription names no order", invoice.Id);
            return;
        }

        var paymentTransaction = await _paymentTransactionService.GetOrderByGuid(orderGuid);
        if (paymentTransaction != null && !await IsSignedForStore(eventId, paymentTransaction.StoreId))
            return;

        if (paymentTransaction == null ||
            !invoice.Currency.Equals(paymentTransaction.CurrencyCode, StringComparison.InvariantCultureIgnoreCase))
        {
            _logger.LogError("Stripe invoice {InvoiceId}: paymentTransaction is null or currency is not equal",
                invoice.Id);
            return;
        }

        if (!PaysTheOrder(paymentTransaction, invoice.AmountPaid, invoice.Id))
            return;

        //paid by an earlier delivery of this event, or by staff
        if (!await _mediator.Send(new CanMarkPaymentTransactionAsPaidQuery { PaymentTransaction = paymentTransaction }))
        {
            //a session paid after the order was cancelled: the subscription it started keeps charging
            if (paymentTransaction.TransactionStatus != TransactionStatus.Paid)
                _logger.LogError("Stripe invoice {InvoiceId}: subscription took the money for order #{OrderCode}, " +
                                 "whose payment is {TransactionStatus}; nothing was recorded",
                    invoice.Id, paymentTransaction.OrderCode, paymentTransaction.TransactionStatus);
            return;
        }

        //a refund of the order goes to the payment intent, which a subscription's invoice does not carry
        var paymentIntentId = await GetInvoicePaymentIntentId(invoice.Id, paymentTransaction.StoreId);
        paymentTransaction.AuthorizationTransactionId = paymentIntentId;
        await _mediator.Send(new MarkAsPaidCommand {
            PaymentTransaction = paymentTransaction,
            CreatedBy = StripeCheckoutDefaults.ProviderSystemName,
            Amount = amount,
            Reference = paymentIntentId ?? invoice.Id
        });
    }

    private async Task<string?> GetInvoicePaymentIntentId(string invoiceId, string? storeId)
    {
        var settings = await _settingService.LoadSetting<StripeCheckoutPaymentSettings>(storeId);
        var payments = await new InvoicePaymentService(CreateStripeClient(ApiKey(settings)))
            .ListAsync(new InvoicePaymentListOptions { Invoice = invoiceId, Status = "paid" });
        return payments.Data.FirstOrDefault()?.Payment?.PaymentIntentId;
    }

    private async Task RecordInvoiceFailed(string eventId, Invoice? invoice)
    {
        if (!IsRecurringCycle(invoice, out var subscription, out var recurringPaymentId))
            return;

        if (!await IsRecurringPaymentSignedForStore(eventId, recurringPaymentId))
            return;

        await _mediator.Send(new RecordRecurringPaymentFailureCommand {
            RecurringPaymentId = recurringPaymentId,
            ProviderReference = subscription.SubscriptionId,
            CycleReference = invoice.Id,
            Reason = $"Stripe could not charge invoice {invoice.Number ?? invoice.Id} (attempt {invoice.AttemptCount})"
        });
    }

    private async Task RecordSubscriptionEnded(string eventId, Subscription? subscription)
    {
        if (subscription?.Metadata == null ||
            !subscription.Metadata.TryGetValue(RecurringPaymentIdKey, out var recurringPaymentId))
            return;

        if (!await IsRecurringPaymentSignedForStore(eventId, recurringPaymentId))
            return;

        await _mediator.Send(new RecordRecurringPaymentEndedCommand {
            RecurringPaymentId = recurringPaymentId, ProviderReference = subscription.Id
        });
    }

    /// <summary>
    ///     Whether a payment Stripe reports pays the order: the order is paid with Stripe, and Stripe took what was left
    ///     to pay. A payment the order did not ask for, or a smaller one (an amount changed in the dashboard), leaves it
    ///     unpaid for staff to check.
    /// </summary>
    /// <param name="amountInSmallestUnit">What Stripe took, in the smallest unit of the currency</param>
    private bool PaysTheOrder(PaymentTransaction paymentTransaction, long amountInSmallestUnit, string stripeId)
    {
        if (paymentTransaction.PaymentMethodSystemName != StripeCheckoutDefaults.ProviderSystemName)
        {
            _logger.LogError("Stripe {StripeId}: order {OrderCode} is paid with {PaymentMethod}, not with Stripe",
                stripeId, paymentTransaction.OrderCode, paymentTransaction.PaymentMethodSystemName);
            return false;
        }

        //the session asks for the order total in the smallest unit, which Stripe rounds to a whole unit: one unit less
        //is the rounding
        var currencyCode = paymentTransaction.CurrencyCode;
        var dueInSmallestUnit =
            (long)Math.Round(StripeAmount.ToMinorUnits(paymentTransaction.AmountLeftToPay(), currencyCode));
        if (amountInSmallestUnit >= dueInSmallestUnit - 1)
            return true;

        _logger.LogError("Stripe {StripeId}: took {Paid} of the {Due} order {OrderCode} has left to pay; the order stays unpaid",
            stripeId, StripeAmount.FromMinorUnits(amountInSmallestUnit, currencyCode),
            StripeAmount.FromMinorUnits(dueInSmallestUnit, currencyCode), paymentTransaction.OrderCode);
        return false;
    }

    private static bool IsRecurringCycle([NotNullWhen(true)] Invoice? invoice,
        [NotNullWhen(true)] out InvoiceParentSubscriptionDetails? subscription,
        [NotNullWhen(true)] out string? recurringPaymentId)
    {
        subscription = invoice?.Parent?.SubscriptionDetails;
        recurringPaymentId = null;
        return invoice?.BillingReason is SubscriptionCreate or SubscriptionCycle &&
               !string.IsNullOrEmpty(subscription?.SubscriptionId) &&
               subscription.Metadata?.TryGetValue(RecurringPaymentIdKey, out recurringPaymentId) == true;
    }

    private async Task CreatePaymentTransaction(string eventId, PaymentIntent? paymentIntent)
    {
        //a subscription's payments carry no order: its invoices record them
        if (paymentIntent?.Metadata?.ContainsKey(OrderGuidKey) != true)
            return;

        if (paymentIntent.Metadata.TryGetValue(OrderGuidKey, out var order_guid)
            && Guid.TryParse(order_guid, out var orderGuid))
        {
            var paymentTransaction = await _paymentTransactionService.GetOrderByGuid(orderGuid);
            if (paymentTransaction != null && !await IsSignedForStore(eventId, paymentTransaction.StoreId))
                return;

            if (paymentTransaction == null ||
                !paymentIntent.Currency.Equals(paymentTransaction.CurrencyCode,
                    StringComparison.InvariantCultureIgnoreCase))
            {
                _logger.LogError("paymentTransaction is null or currency is not equal");
                return;
            }

            if (!PaysTheOrder(paymentTransaction, paymentIntent.Amount, paymentIntent.Id))
                return;

            if (!await _mediator.Send(new CanMarkPaymentTransactionAsPaidQuery { PaymentTransaction = paymentTransaction }))
            {
                //the webhook answers 200 either way: sending the event again cannot change what is logged here
                await LogPaymentNotMarkedAsPaid(eventId, paymentTransaction, paymentIntent.Id);
                return;
            }

            try
            {
                paymentTransaction.AuthorizationTransactionId = paymentIntent.Id;
                await _mediator.Send(new MarkAsPaidCommand {
                    PaymentTransaction = paymentTransaction,
                    CreatedBy = StripeCheckoutDefaults.ProviderSystemName,
                    //in the smallest unit of the currency, as the session was created
                    Amount = StripeAmount.FromMinorUnits(paymentIntent.Amount, paymentIntent.Currency),
                    Reference = paymentIntent.Id
                });
            }
            catch (Exception e)
            {
                //the customer paid: the webhook answers with an error, so Stripe sends the event again
                _logger.LogError(e, "Stripe event {EventId}: order #{OrderCode} could not be marked as paid by payment {PaymentIntentId}",
                    eventId, paymentTransaction.OrderCode, paymentIntent.Id);
                throw;
            }
        }
        else
        {
            _logger.LogError("order_guid can't get from metadata or orderGuid is not valid");
        }
    }

    private async Task LogPaymentNotMarkedAsPaid(string eventId, PaymentTransaction paymentTransaction,
        string paymentIntentId)
    {
        if (paymentTransaction.TransactionStatus != TransactionStatus.Paid)
        {
            _logger.LogError("Stripe event {EventId}: payment {PaymentIntentId} took the money for order #{OrderCode}, " +
                             "whose payment is {TransactionStatus}; nothing was recorded",
                eventId, paymentIntentId, paymentTransaction.OrderCode, paymentTransaction.TransactionStatus);
            return;
        }

        //the transaction keeps the payment that paid it, so any other one is money the shop did not record: the customer
        //paid twice, or staff marked the order paid by hand
        if (paymentTransaction.AuthorizationTransactionId != paymentIntentId)
        {
            _logger.LogError("Stripe event {EventId}: payment {PaymentIntentId} took the money for order #{OrderCode}, " +
                             "which is already paid ({RecordedPaymentId}); nothing was recorded, check whether it must be refunded",
                eventId, paymentIntentId, paymentTransaction.OrderCode,
                paymentTransaction.AuthorizationTransactionId ?? "no Stripe payment");
            return;
        }

        //paid by an earlier delivery of this event
        var order = await _orderService.GetOrderByGuid(paymentTransaction.OrderGuid);
        if (order?.PaymentStatusId == PaymentStatus.Paid)
            return;

        //marking it paid failed after the payment was saved, so it cannot be done again
        _logger.LogError("Stripe event {EventId}: the payment of order #{OrderCode} is recorded as paid by payment " +
                         "{PaymentIntentId}, but the order is not; the order needs manual attention",
            eventId, paymentTransaction.OrderCode, paymentIntentId);
    }

    private async Task<Session> CreateUrlSession(Order order)
    {
        //the payment method is hidden for such a currency, but an order may still come in it: the currency changed
        //after the method was chosen, or the order was placed before the method was hidden
        if (!StripeAmount.IsSupported(order.CustomerCurrencyCode))
            throw new InvalidOperationException($"Stripe Checkout does not support the currency {order.CustomerCurrencyCode}");

        var storeLocation = _contextAccessor.StoreContext.CurrentHost.Url.TrimEnd('/');

        //a recurring payment cancelled before the order was paid leaves an order to pay once
        var recurringPayment = await _recurringPaymentService.GetRecurringPaymentByInitialOrderId(order.Id);
        if (recurringPayment != null && recurringPayment.Status.HasEnded())
            recurringPayment = null;

        //the charge is what the payment is checked against when Stripe reports it: what the transaction has left to
        //pay. Every cycle of a subscription charges the whole order total.
        var amount = order.OrderTotal;
        if (recurringPayment == null)
        {
            var paymentTransaction = await _paymentTransactionService.GetOrderByGuid(order.OrderGuid);
            if (paymentTransaction != null)
                amount = paymentTransaction.AmountLeftToPay();
        }

        var metadata = new Dictionary<string, string> { { OrderGuidKey, order.OrderGuid.ToString() } };
        var options = new SessionCreateOptions {
            LineItems = [
                new SessionLineItemOptions {
                    PriceData = new SessionLineItemPriceDataOptions {
                        UnitAmountDecimal = StripeAmount.ToMinorUnits(amount, order.CustomerCurrencyCode),
                        ProductData = new SessionLineItemPriceDataProductDataOptions {
                            Name = string.Format(_stripeCheckoutPaymentSettings.Line
                                                 ?? throw new InvalidOperationException("The Stripe order line is not configured"),
                                order.OrderNumber)
                        },
                        Currency = order.CustomerCurrencyCode,
                        //every cycle charges the order total again, as each cycle order is a copy of this one
                        Recurring = recurringPayment == null
                            ? null
                            : new SessionLineItemPriceDataRecurringOptions {
                                Interval = Interval(recurringPayment.CyclePeriodId),
                                IntervalCount = recurringPayment.CycleLength
                            }
                    },
                    Quantity = 1
                }
            ],
            ClientReferenceId = order.Id,
            CustomerEmail = order.CustomerEmail,
            Mode = recurringPayment == null ? "payment" : "subscription",
            SuccessUrl = $"{storeLocation}/orderdetails/{order.Id}",
            CancelUrl = $"{storeLocation}/Plugins/PaymentStripeCheckout/CancelOrder/{order.Id}"
        };
        if (recurringPayment == null)
        {
            options.PaymentIntentData = new SessionPaymentIntentDataOptions { Metadata = metadata };
        }
        else
        {
            //the session names the recurring payment for the subscription's reference, the subscription for its
            //invoices; the total number of cycles stays with the shop, which cancels the subscription when the
            //last one is paid
            metadata[RecurringPaymentIdKey] = recurringPayment.Id;
            options.Metadata = metadata;
            options.SubscriptionData = new SessionSubscriptionDataOptions { Metadata = metadata };
        }
        //the api key is store-specific, so it travels with the client - the static
        //StripeConfiguration.ApiKey is process-wide and two stores checking out at the same time
        //would overwrite each other's credentials
        var service = new SessionService(CreateStripeClient(ApiKey(_stripeCheckoutPaymentSettings)));
        var session = await service.CreateAsync(options);

        return session;
    }

    private static string Interval(RecurringCyclePeriod period)
    {
        return period switch {
            RecurringCyclePeriod.Days => "day",
            RecurringCyclePeriod.Weeks => "week",
            RecurringCyclePeriod.Months => "month",
            RecurringCyclePeriod.Years => "year",
            _ => throw new ArgumentOutOfRangeException(nameof(period), period, "Unknown recurring cycle period")
        };
    }

    private static string ApiKey(StripeCheckoutPaymentSettings settings)
    {
        return !string.IsNullOrEmpty(settings.ApiKey)
            ? settings.ApiKey
            : throw new InvalidOperationException("The Stripe API key is not configured");
    }

    protected virtual IStripeClient CreateStripeClient(string apiKey)
    {
        return new StripeClient(apiKey, httpClient: SharedHttpClient);
    }
}