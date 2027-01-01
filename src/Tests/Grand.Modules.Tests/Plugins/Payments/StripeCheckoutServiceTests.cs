using System.Net;
using System.Security.Cryptography;
using System.Text;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Payments.StripeCheckout;
using Payments.StripeCheckout.Services;
using Stripe;

namespace Grand.Modules.Tests.Plugins.Payments;

[TestClass]
public class StripeCheckoutServiceTests
{
    private const string WebhookSecret = "whsec_test";

    private FakeStripeHandler _handler;
    private Mock<ILogger<StripeCheckoutService>> _logger;
    private Mock<IMediator> _mediator;
    private Mock<IOrderService> _orderService;
    private Mock<IPaymentTransactionService> _paymentTransactionService;
    private Mock<IRecurringPaymentService> _recurringPaymentService;
    private TestStripeCheckoutService _service;
    private Mock<ISettingService> _settingService;
    //the injected settings are the current store's, never the transaction's
    private readonly StripeCheckoutPaymentSettings _settings = new() {
        ApiKey = "sk_current", WebhookEndpointSecret = WebhookSecret, Line = "Order {0}"
    };

    public StripeCheckoutServiceTests()
    {
        _handler = new FakeStripeHandler();
        _settingService = new Mock<ISettingService>();
        _settingService.Setup(s => s.LoadSetting<StripeCheckoutPaymentSettings>("s2"))
            .ReturnsAsync(new StripeCheckoutPaymentSettings { ApiKey = "sk_s2", WebhookEndpointSecret = WebhookSecret });
        _logger = new Mock<ILogger<StripeCheckoutService>>();
        _mediator = new Mock<IMediator>();
        _orderService = new Mock<IOrderService>();
        _paymentTransactionService = new Mock<IPaymentTransactionService>();
        _recurringPaymentService = new Mock<IRecurringPaymentService>();
        _recurringPaymentService.Setup(x => x.GetRecurringPaymentById("rp1"))
            .ReturnsAsync(new RecurringPayment { Id = "rp1", StoreId = "s2" });
        var storeContext = new Mock<IStoreContext>();
        storeContext.Setup(x => x.CurrentHost).Returns(new DomainHost { Url = "https://shop.test/" });
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(x => x.StoreContext).Returns(storeContext.Object);
        _service = new TestStripeCheckoutService(_handler, contextAccessor.Object, _settings,
            _logger.Object, _mediator.Object, _orderService.Object,
            _paymentTransactionService.Object, _recurringPaymentService.Object, _settingService.Object);
    }

    private static PaymentTransaction Transaction(string? paymentIntentId = "pi_1")
    {
        return new PaymentTransaction { StoreId = "s2", AuthorizationTransactionId = paymentIntentId };
    }

    private const string NoRefunds = """{"object":"list","data":[],"has_more":false,"url":"/v1/refunds"}""";
    private const string Succeeded = """{"id":"re_1","object":"refund","status":"succeeded"}""";

    private static string Refunds(params (long amount, string status)[] refunds)
    {
        var data = string.Join(",", refunds.Select((r, i) =>
            $$"""{"id":"re_{{i}}","object":"refund","amount":{{r.amount}},"status":"{{r.status}}"}"""));
        return $$"""{"object":"list","data":[{{data}}],"has_more":false,"url":"/v1/refunds"}""";
    }

    [TestMethod]
    public async Task Refund_PostsPaymentIntentAndAmountInCents_WithTheTransactionStoreKey()
    {
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, NoRefunds);
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Succeeded);

        var errors = await _service.Refund(Transaction(), 19.99);

        Assert.AreEqual(0, errors.Count);
        var list = _handler.Requests[0];
        Assert.AreEqual(HttpMethod.Get, list.Request.Method);
        StringAssert.Contains(list.Request.RequestUri!.Query, "payment_intent=pi_1");
        var create = _handler.Requests[1];
        Assert.AreEqual("/v1/refunds", create.Request.RequestUri!.AbsolutePath);
        Assert.AreEqual("Bearer sk_s2", create.Request.Headers.Authorization!.ToString());
        StringAssert.Contains(create.Body, "payment_intent=pi_1");
        StringAssert.Contains(create.Body, "amount=1999");
    }

    //the value of one field of a form-encoded Stripe request
    private static string Field(string body, string name)
    {
        return body.Split('&').Select(f => f.Split('=', 2)).Select(f => (Name: Uri.UnescapeDataString(f[0]),
            Value: Uri.UnescapeDataString(f[1].Replace('+', ' ')))).Single(f => f.Name == name).Value;
    }

    [TestMethod]
    public async Task Refund_ZeroDecimalCurrency_PostsTheAmountUnscaled()
    {
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, NoRefunds);
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Succeeded);
        var transaction = Transaction();
        transaction.CurrencyCode = "JPY";

        var errors = await _service.Refund(transaction, 1500);

        Assert.AreEqual(0, errors.Count);
        Assert.AreEqual("1500", Field(_handler.Requests[1].Body, "amount"));
    }

    [TestMethod]
    public async Task Refund_ZeroDecimalCurrency_StripeRefundedMoreThanRecorded_Refuses()
    {
        //1000 JPY refunded in Stripe is 1000 yen, not a hundredth of what is recorded here
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, Refunds((1000, "succeeded")));
        var transaction = Transaction();
        transaction.CurrencyCode = "JPY";
        transaction.RefundedAmount = 999;

        var errors = await _service.Refund(transaction, 500);

        Assert.AreEqual(1, errors.Count);
        StringAssert.Contains(errors[0], "Stripe has refunded 1000 of this payment, more than the 999 recorded here");
        Assert.AreEqual(1, _handler.Requests.Count);
    }

    [TestMethod]
    public async Task Refund_Full_LeavesTheAmountToStripe()
    {
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, NoRefunds);
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Succeeded);

        var errors = await _service.Refund(Transaction(), null);

        Assert.AreEqual(0, errors.Count);
        Assert.IsFalse(_handler.Requests[1].Body.Contains("amount="));
    }

    [TestMethod]
    public async Task Refund_NoPaymentIntent_ReturnsErrorWithoutCallingStripe()
    {
        var errors = await _service.Refund(Transaction(null), 10);

        Assert.AreEqual(1, errors.Count);
        //the money may still be in Stripe (staff marked the order paid before the webhook came)
        StringAssert.Contains(errors[0], "Stripe dashboard");
        Assert.AreEqual(0, _handler.Requests.Count);
    }

    [TestMethod]
    public async Task Refund_NoApiKey_ReturnsErrorWithoutCallingStripe()
    {
        _settingService.Setup(s => s.LoadSetting<StripeCheckoutPaymentSettings>("s2"))
            .ReturnsAsync(new StripeCheckoutPaymentSettings());

        var errors = await _service.Refund(Transaction(), 10);

        Assert.AreEqual(1, errors.Count);
        Assert.AreEqual(0, _handler.Requests.Count);
    }

    [TestMethod]
    public async Task Refund_StripeRefundedMoreThanRecorded_RefusesWithoutRefunding()
    {
        //an earlier refund went through in Stripe but was not saved - a retry a day later included
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, Refunds((1000, "succeeded"), (500, "pending")));
        var transaction = Transaction();
        transaction.RefundedAmount = 10;

        var errors = await _service.Refund(transaction, 10);

        Assert.AreEqual(1, errors.Count);
        StringAssert.Contains(errors[0], "Stripe dashboard");
        Assert.AreEqual(1, _handler.Requests.Count);
    }

    [TestMethod]
    public async Task Refund_RefundsRecordedOffline_DoNotBlockTheRefund()
    {
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, NoRefunds);
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Succeeded);
        var transaction = Transaction();
        transaction.RefundedAmount = 5;

        var errors = await _service.Refund(transaction, 10);

        Assert.AreEqual(0, errors.Count);
        Assert.AreEqual(2, _handler.Requests.Count);
    }

    [TestMethod]
    public async Task Refund_IdempotencyKey_IsTheTransactionTheRefundsInStripeAndTheAmount()
    {
        //no culture-formatted number in the key: a Polish and an English admin send the same key
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, NoRefunds);
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Succeeded);
        var transaction = Transaction();
        transaction.Id = "t1";
        transaction.RefundedAmount = 5.5;

        await _service.Refund(transaction, 10);

        Assert.AreEqual("t1-refund-0-1000",
            _handler.Requests[1].Request.Headers.GetValues("Idempotency-Key").Single());
    }

    [TestMethod]
    public async Task Refund_AfterAFailedRefund_SendsANewIdempotencyKey()
    {
        //Stripe replays the saved response of a key for 24 hours, a failed refund included
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, Refunds((1000, "failed")));
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Succeeded);
        var transaction = Transaction();
        transaction.Id = "t1";

        var errors = await _service.Refund(transaction, 10);

        Assert.AreEqual(0, errors.Count);
        Assert.AreEqual("t1-refund-1-1000",
            _handler.Requests[1].Request.Headers.GetValues("Idempotency-Key").Single());
    }

    [TestMethod]
    public async Task Refund_ReplayedRefund_ReturnsErrorSoItIsNotRecordedTwice()
    {
        //a double submit: both requests send the same key, Stripe pays once and replays the refund to the second
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, NoRefunds);
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Succeeded, ("Idempotent-Replayed", "true"));

        var errors = await _service.Refund(Transaction(), 10);

        Assert.AreEqual(1, errors.Count);
        StringAssert.Contains(errors[0], "re_1");
    }

    [TestMethod]
    public async Task Refund_StripeRefusal_ReturnsStripeMessage()
    {
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, NoRefunds);
        _handler.Respond(HttpMethod.Post, HttpStatusCode.BadRequest,
            """{"error":{"type":"invalid_request_error","message":"Charge has already been refunded."}}""");

        var errors = await _service.Refund(Transaction(), 10);

        Assert.AreEqual(1, errors.Count);
        StringAssert.Contains(errors[0], "Charge has already been refunded.");
    }

    [TestMethod]
    public async Task Refund_StripeUnreachable_ReturnsErrorInsteadOfThrowing()
    {
        _handler.Fail(new HttpRequestException("No such host is known."));

        var errors = await _service.Refund(Transaction(), 10);

        Assert.AreEqual(1, errors.Count);
        StringAssert.Contains(errors[0], "Stripe dashboard");
    }

    [TestMethod]
    [DataRow("failed")]
    [DataRow("canceled")]
    public async Task Refund_FailedOrCanceledStatus_ReturnsError(string status)
    {
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, NoRefunds);
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK,
            $$"""{"id":"re_1","object":"refund","status":"{{status}}"}""");

        var errors = await _service.Refund(Transaction(), 10);

        Assert.AreEqual(1, errors.Count);
    }

    [TestMethod]
    public async Task Refund_PendingStatus_Succeeds()
    {
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, NoRefunds);
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK,
            """{"id":"re_1","object":"refund","status":"pending"}""");

        var errors = await _service.Refund(Transaction(), 10);

        Assert.AreEqual(0, errors.Count);
    }

    private static Order Order()
    {
        return new Order {
            Id = "o1", OrderGuid = Guid.Parse("11111111-1111-1111-1111-111111111111"), OrderNumber = 7,
            OrderTotal = 19.99, CustomerCurrencyCode = "USD", CustomerEmail = "c@shop.test"
        };
    }

    private const string Session = """{"id":"cs_1","object":"checkout.session","url":"https://checkout.stripe.test/cs_1"}""";

    [TestMethod]
    public async Task CreateRedirectUrl_StandardOrder_IsAOneOffPaymentNamingTheOrder()
    {
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Session);

        Assert.AreEqual("https://checkout.stripe.test/cs_1", await _service.CreateRedirectUrl(Order()));

        var body = Uri.UnescapeDataString(_handler.Requests[0].Body);
        StringAssert.Contains(body, "mode=payment");
        StringAssert.Contains(body, "payment_intent_data[metadata][order_guid]=11111111-1111-1111-1111-111111111111");
        Assert.IsFalse(body.Contains("recurring"));
        Assert.IsFalse(body.Contains("subscription_data"));
    }

    [TestMethod]
    [DataRow("USD", 19.99, "1999")]
    [DataRow("EUR", 5000, "500000")]
    [DataRow("JPY", 5000, "5000")]
    [DataRow("KRW", 12000, "12000")]
    //moved to zero decimals, but Stripe still takes them with two
    [DataRow("ISK", 500, "50000")]
    [DataRow("UGX", 500, "50000")]
    public async Task CreateRedirectUrl_AsksForTheOrderTotalInTheSmallestUnitOfTheCurrency(string currencyCode,
        double orderTotal, string unitAmount)
    {
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Session);
        var order = Order();
        order.CustomerCurrencyCode = currencyCode;
        order.OrderTotal = orderTotal;

        await _service.CreateRedirectUrl(order);

        Assert.AreEqual(decimal.Parse(unitAmount),
            decimal.Parse(Field(_handler.Requests[0].Body, "line_items[0][price_data][unit_amount_decimal]"),
                System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public async Task CreateRedirectUrl_TransactionHasLessToPay_AsksForWhatIsLeftToPay()
    {
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Session);
        var order = Order();
        order.OrderTotal = 100;
        //the charge and the check of the payment use the one amount
        _paymentTransactionService.Setup(x => x.GetOrderByGuid(order.OrderGuid)).ReturnsAsync(
            new PaymentTransaction { TransactionAmount = 60, CurrencyCode = "USD" });

        await _service.CreateRedirectUrl(order);

        Assert.AreEqual(6000m,
            decimal.Parse(Field(_handler.Requests[0].Body, "line_items[0][price_data][unit_amount_decimal]"),
                System.Globalization.CultureInfo.InvariantCulture));
    }

    //Stripe takes them in thousandths, which the plugin does not convert: the order would be paid at a tenth
    [TestMethod]
    [DataRow("KWD")]
    [DataRow("bhd")]
    public async Task CreateRedirectUrl_ThreeDecimalCurrency_ThrowsWithoutCallingStripe(string currencyCode)
    {
        var order = Order();
        order.CustomerCurrencyCode = currencyCode;

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _service.CreateRedirectUrl(order));
        Assert.AreEqual(0, _handler.Requests.Count);
    }

    [TestMethod]
    public async Task CreateRedirectUrl_RecurringOrder_StartsASubscriptionOfTheOrderTotalEveryCycle()
    {
        _recurringPaymentService.Setup(x => x.GetRecurringPaymentByInitialOrderId("o1")).ReturnsAsync(
            new RecurringPayment {
                Id = "rp1", CycleLength = 3, CyclePeriodId = RecurringCyclePeriod.Months, TotalCycles = 4
            });
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Session);

        await _service.CreateRedirectUrl(Order());

        var body = Uri.UnescapeDataString(_handler.Requests[0].Body);
        StringAssert.Contains(body, "mode=subscription");
        StringAssert.Contains(body, "line_items[0][price_data][recurring][interval]=month");
        StringAssert.Contains(body, "line_items[0][price_data][recurring][interval_count]=3");
        StringAssert.Contains(body, "line_items[0][price_data][unit_amount_decimal]=1999");
        StringAssert.Contains(body, "subscription_data[metadata][recurring_payment_id]=rp1");
        StringAssert.Contains(body, "subscription_data[metadata][order_guid]=11111111-1111-1111-1111-111111111111");
        StringAssert.Contains(body, "metadata[recurring_payment_id]=rp1");
        //Stripe refuses payment intent data on a subscription session
        Assert.IsFalse(body.Contains("payment_intent_data"));
    }

    [TestMethod]
    [DataRow(RecurringCyclePeriod.Days, "day")]
    [DataRow(RecurringCyclePeriod.Weeks, "week")]
    [DataRow(RecurringCyclePeriod.Years, "year")]
    public async Task CreateRedirectUrl_RecurringOrder_MapsTheCyclePeriod(RecurringCyclePeriod period, string interval)
    {
        _recurringPaymentService.Setup(x => x.GetRecurringPaymentByInitialOrderId("o1")).ReturnsAsync(
            new RecurringPayment { Id = "rp1", CycleLength = 1, CyclePeriodId = period });
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Session);

        await _service.CreateRedirectUrl(Order());

        StringAssert.Contains(Uri.UnescapeDataString(_handler.Requests[0].Body),
            $"line_items[0][price_data][recurring][interval]={interval}");
    }

    [TestMethod]
    [DataRow(RecurringPaymentStatus.Cancelled)]
    [DataRow(RecurringPaymentStatus.Completed)]
    public async Task CreateRedirectUrl_RecurringPaymentEnded_PaysTheOrderOnce(RecurringPaymentStatus status)
    {
        _recurringPaymentService.Setup(x => x.GetRecurringPaymentByInitialOrderId("o1")).ReturnsAsync(
            new RecurringPayment { Id = "rp1", CycleLength = 1, Status = status });
        _handler.Respond(HttpMethod.Post, HttpStatusCode.OK, Session);

        await _service.CreateRedirectUrl(Order());

        var body = Uri.UnescapeDataString(_handler.Requests[0].Body);
        StringAssert.Contains(body, "mode=payment");
        Assert.IsFalse(body.Contains("recurring"));
    }

    private static RecurringPayment Subscribed(string? subscriptionId = "sub_1")
    {
        return new RecurringPayment { Id = "rp1", StoreId = "s2", ProviderReference = subscriptionId };
    }

    private static string SubscriptionJson(string status)
    {
        return $$"""{"id":"sub_1","object":"subscription","status":"{{status}}"}""";
    }

    [TestMethod]
    public async Task CancelSubscription_CancelsItWithTheRecurringPaymentStoreKey()
    {
        _handler.Respond(HttpMethod.Delete, HttpStatusCode.OK, SubscriptionJson("canceled"));

        var errors = await _service.CancelSubscription(Subscribed());

        Assert.AreEqual(0, errors.Count);
        var request = _handler.Requests.Single().Request;
        Assert.AreEqual(HttpMethod.Delete, request.Method);
        Assert.AreEqual("/v1/subscriptions/sub_1", request.RequestUri!.AbsolutePath);
        Assert.AreEqual("Bearer sk_s2", request.Headers.Authorization!.ToString());
    }

    [TestMethod]
    public async Task CancelSubscription_StripeRefusesOneCancelledAlready_Succeeds()
    {
        _handler.Respond(HttpMethod.Delete, HttpStatusCode.BadRequest,
            """{"error":{"type":"invalid_request_error","message":"No such subscription: 'sub_1'"}}""");
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, SubscriptionJson("canceled"));

        Assert.AreEqual(0, (await _service.CancelSubscription(Subscribed())).Count);
    }

    [TestMethod]
    public async Task CancelSubscription_StripeRefusesOneStillRunning_ReturnsStripeMessage()
    {
        _handler.Respond(HttpMethod.Delete, HttpStatusCode.BadRequest,
            """{"error":{"type":"invalid_request_error","message":"Something is wrong."}}""");
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, SubscriptionJson("active"));

        var errors = await _service.CancelSubscription(Subscribed());

        Assert.AreEqual(1, errors.Count);
        StringAssert.Contains(errors[0], "Something is wrong.");
    }

    [TestMethod]
    public async Task CancelSubscription_StripeUnreachable_ReturnsErrorInsteadOfThrowing()
    {
        _handler.Fail(new TaskCanceledException("timeout"));

        var errors = await _service.CancelSubscription(Subscribed());

        Assert.AreEqual(1, errors.Count);
        StringAssert.Contains(errors[0], "Stripe dashboard");
    }

    [TestMethod]
    public async Task CancelSubscription_NoSubscriptionOrNoApiKey_ReturnsErrorWithoutCallingStripe()
    {
        Assert.AreEqual(1, (await _service.CancelSubscription(Subscribed(null))).Count);

        _settingService.Setup(s => s.LoadSetting<StripeCheckoutPaymentSettings>("s2"))
            .ReturnsAsync(new StripeCheckoutPaymentSettings());
        Assert.AreEqual(1, (await _service.CancelSubscription(Subscribed())).Count);

        Assert.AreEqual(0, _handler.Requests.Count);
    }

    private static string SignatureFor(string json, string secret = WebhookSecret)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var signature = Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{json}")));
        return $"t={timestamp},v1={signature}";
    }

    private Task<bool> Deliver(string type, string dataObject)
    {
        var json = $$$"""{"id":"evt_1","object":"event","api_version":"{{{StripeConfiguration.ApiVersion}}}","type":"{{{type}}}","data":{"object":{{{dataObject}}}}}""";
        return _service.WebHookProcessPayment(SignatureFor(json), json);
    }

    private const string SubscriptionMetadata =
        """{"recurring_payment_id":"rp1","order_guid":"11111111-1111-1111-1111-111111111111"}""";

    private static string InvoiceJson(string billingReason, string subscriptionMetadata = SubscriptionMetadata,
        long amountPaid = 1999, string currency = "usd")
    {
        //paid on 2026-01-01, the period it paid for ends on 2026-02-01
        return $$$"""
                  {"id":"in_2","object":"invoice","billing_reason":"{{{billingReason}}}","amount_paid":{{{amountPaid}}},
                   "currency":"{{{currency}}}","number":"INV-2","attempt_count":2,"status_transitions":{"paid_at":1767225600},
                   "lines":{"object":"list","data":[{"id":"il_1","object":"line_item","period":{"start":1767225600,"end":1769904000}}]},
                   "parent":{"type":"subscription_details","subscription_details":{"subscription":"sub_1",
                   "metadata":{{{subscriptionMetadata}}} } } }
                  """;
    }

    [TestMethod]
    public async Task WebHook_InvoicePaidForARenewal_RecordsTheCycle()
    {
        Assert.IsTrue(await Deliver("invoice.paid", InvoiceJson("subscription_cycle")));

        _mediator.Verify(x => x.Send(It.Is<RecordRecurringPaymentCycleCommand>(c =>
            c.RecurringPaymentId == "rp1" && c.ProviderReference == "sub_1" && c.CycleReference == "in_2" &&
            c.Amount == 19.99 && c.PaidOnUtc == new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) &&
            c.NextPaymentDateUtc == new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc)),
            It.IsAny<CancellationToken>()), Times.Once);
        //only the first invoice pays the order the customer placed
        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task WebHook_InvoicePaidForARenewal_ZeroDecimalCurrency_RecordsTheAmountUnscaled()
    {
        Assert.IsTrue(await Deliver("invoice.paid",
            InvoiceJson("subscription_cycle", amountPaid: 5000, currency: "jpy")));

        _mediator.Verify(x => x.Send(It.Is<RecordRecurringPaymentCycleCommand>(c => c.Amount == 5000),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    private PaymentTransaction SetupInitialPayment(bool canMarkPaid = true, double amount = 19.99,
        string paymentMethod = StripeCheckoutDefaults.ProviderSystemName,
        TransactionStatus status = TransactionStatus.Pending, string currencyCode = "USD")
    {
        var transaction = new PaymentTransaction {
            Id = "t1", StoreId = "s2", CurrencyCode = currencyCode, TransactionAmount = amount,
            PaymentMethodSystemName = paymentMethod, OrderGuid = Order().OrderGuid, OrderCode = "1001",
            TransactionStatus = status
        };
        _paymentTransactionService.Setup(x => x.GetOrderByGuid(Order().OrderGuid)).ReturnsAsync(transaction);
        _mediator.Setup(x => x.Send(It.IsAny<CanMarkPaymentTransactionAsPaidQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(canMarkPaid);
        return transaction;
    }

    [TestMethod]
    public async Task WebHook_InvoicePaidForTheSubscriptionStart_MarksTheOrderPaidAndRecordsCycleOne()
    {
        var transaction = SetupInitialPayment();
        _handler.Respond(HttpMethod.Get, HttpStatusCode.OK, """
            {"object":"list","data":[{"id":"inpay_1","object":"invoice_payment","status":"paid",
             "payment":{"type":"payment_intent","payment_intent":"pi_9"}}],"has_more":false,"url":"/v1/invoice_payments"}
            """);

        Assert.IsTrue(await Deliver("invoice.paid", InvoiceJson("subscription_create")));

        //a refund goes to the payment intent; the subscription's invoice is read with the order store's key
        Assert.AreEqual("pi_9", transaction.AuthorizationTransactionId);
        var list = _handler.Requests.Single().Request;
        StringAssert.Contains(list.RequestUri!.Query, "invoice=in_2");
        Assert.AreEqual("Bearer sk_s2", list.Headers.Authorization!.ToString());
        _mediator.Verify(x => x.Send(It.Is<MarkAsPaidCommand>(c =>
            c.PaymentTransaction == transaction && c.Amount == 19.99 && c.Reference == "pi_9" &&
            c.CreatedBy == StripeCheckoutDefaults.ProviderSystemName), It.IsAny<CancellationToken>()), Times.Once);
        _mediator.Verify(x => x.Send(It.Is<RecordRecurringPaymentCycleCommand>(c => c.CycleReference == "in_2"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    //a smaller payment (an amount changed in the dashboard) leaves the order unpaid for staff to check
    [TestMethod]
    public async Task WebHook_InvoicePaidForTheSubscriptionStart_LessThanTheOrder_OrderLeftUnpaid()
    {
        SetupInitialPayment(amount: 25);

        Assert.IsTrue(await Deliver("invoice.paid", InvoiceJson("subscription_create")));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediator.Verify(x => x.Send(It.IsAny<RecordRecurringPaymentCycleCommand>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private const string PaymentIntentOfTheOrder =
        """{"id":"pi_5","object":"payment_intent","amount":1999,"currency":"usd","metadata":{"order_guid":"11111111-1111-1111-1111-111111111111"}}""";

    [TestMethod]
    public async Task WebHook_PaymentIntentPaysTheOrder_MarksItPaid()
    {
        var transaction = SetupInitialPayment();

        Assert.IsTrue(await Deliver("payment_intent.succeeded", PaymentIntentOfTheOrder));

        Assert.AreEqual("pi_5", transaction.AuthorizationTransactionId);
        _mediator.Verify(x => x.Send(It.Is<MarkAsPaidCommand>(c =>
            c.PaymentTransaction == transaction && c.Amount == 19.99 && c.Reference == "pi_5"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    private static string PaymentIntentInYen(long amount)
    {
        return $$$"""{"id":"pi_5","object":"payment_intent","amount":{{{amount}}},"currency":"jpy","metadata":{"order_guid":"11111111-1111-1111-1111-111111111111"}}""";
    }

    [TestMethod]
    public async Task WebHook_PaymentIntentInAZeroDecimalCurrency_MarksTheOrderPaidWithTheAmountUnscaled()
    {
        var transaction = SetupInitialPayment(amount: 5000, currencyCode: "JPY");

        Assert.IsTrue(await Deliver("payment_intent.succeeded", PaymentIntentInYen(5000)));

        _mediator.Verify(x => x.Send(It.Is<MarkAsPaidCommand>(c =>
            c.PaymentTransaction == transaction && c.Amount == 5000 && c.Reference == "pi_5"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task WebHook_PaymentIntentInAZeroDecimalCurrency_LessThanTheOrder_OrderLeftUnpaid()
    {
        //one yen less is a rounding of the session amount; two is not
        SetupInitialPayment(amount: 5000, currencyCode: "JPY");

        Assert.IsTrue(await Deliver("payment_intent.succeeded", PaymentIntentInYen(4998)));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    //Stripe rounds the order total * 100 to a whole cent, so it may take one cent less
    [TestMethod]
    public async Task WebHook_PaymentIntentOneCentLessByRounding_MarksItPaid()
    {
        SetupInitialPayment(amount: 20);

        Assert.IsTrue(await Deliver("payment_intent.succeeded", PaymentIntentOfTheOrder));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task WebHook_PaymentIntentLessThanTheOrder_OrderLeftUnpaid()
    {
        SetupInitialPayment(amount: 25);

        Assert.IsTrue(await Deliver("payment_intent.succeeded", PaymentIntentOfTheOrder));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task WebHook_PaymentIntentForAnOrderPaidWithAnotherMethod_OrderLeftUnpaid()
    {
        SetupInitialPayment(paymentMethod: "Payments.CashOnDelivery");

        Assert.IsTrue(await Deliver("payment_intent.succeeded", PaymentIntentOfTheOrder));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    //the customer paid: an order left pending must make the webhook fail, so Stripe sends the event again
    [TestMethod]
    public async Task WebHook_PaymentIntentMarkAsPaidFails_Throws_SoStripeSendsItAgain()
    {
        SetupInitialPayment();
        _mediator.Setup(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database down"));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            Deliver("payment_intent.succeeded", PaymentIntentOfTheOrder));
    }

    private void VerifyErrorLogged(Times times, params string[] fragments)
    {
        _logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((v, _) => fragments.All(f => v!.ToString()!.Contains(f))),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), times);
    }

    //a resent event finds the order paid already by the payment it reports
    [TestMethod]
    public async Task WebHook_PaymentIntentForAnOrderPaidAlready_SucceedsWithoutPayingTwice()
    {
        SetupInitialPayment(canMarkPaid: false, status: TransactionStatus.Paid).AuthorizationTransactionId = "pi_5";
        _orderService.Setup(x => x.GetOrderByGuid(Order().OrderGuid))
            .ReturnsAsync(new Order { PaymentStatusId = PaymentStatus.Paid });

        Assert.IsTrue(await Deliver("payment_intent.succeeded", PaymentIntentOfTheOrder));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyErrorLogged(Times.Never());
    }

    //the customer paid twice (two checkout sessions), or staff marked the order paid by hand and Stripe took the money too
    [TestMethod]
    [DataRow("pi_1", "pi_1")]
    [DataRow(null, "no Stripe payment")]
    public async Task WebHook_AnotherPaymentIntentForAnOrderPaidAlready_LogsItForStaff(string? recordedPaymentId,
        string logged)
    {
        var transaction = SetupInitialPayment(canMarkPaid: false, status: TransactionStatus.Paid);
        transaction.AuthorizationTransactionId = recordedPaymentId;
        _orderService.Setup(x => x.GetOrderByGuid(Order().OrderGuid))
            .ReturnsAsync(new Order { PaymentStatusId = PaymentStatus.Paid });

        Assert.IsTrue(await Deliver("payment_intent.succeeded", PaymentIntentOfTheOrder));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.AreEqual(recordedPaymentId, transaction.AuthorizationTransactionId);
        VerifyErrorLogged(Times.Once(), "evt_1", "#1001", "pi_5", logged, "refunded");
    }

    //marking it paid failed after the payment was saved as paid: a resend cannot repair the order, staff must
    [TestMethod]
    public async Task WebHook_PaymentIntentForAPaidPaymentOfAnUnpaidOrder_LogsTheOrderForStaff()
    {
        SetupInitialPayment(canMarkPaid: false, status: TransactionStatus.Paid).AuthorizationTransactionId = "pi_5";
        _orderService.Setup(x => x.GetOrderByGuid(Order().OrderGuid))
            .ReturnsAsync(new Order { PaymentStatusId = PaymentStatus.Pending });

        Assert.IsTrue(await Deliver("payment_intent.succeeded", PaymentIntentOfTheOrder));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyErrorLogged(Times.Once(), "evt_1", "#1001", "pi_5", "manual attention");
    }

    //Stripe took the money for a payment the shop no longer takes: nothing is recorded, staff must refund it
    [TestMethod]
    [DataRow(TransactionStatus.Canceled)]
    [DataRow(TransactionStatus.Voided)]
    [DataRow(TransactionStatus.Refunded)]
    public async Task WebHook_PaymentIntentForAPaymentThatCannotBePaid_LogsIt(TransactionStatus status)
    {
        SetupInitialPayment(canMarkPaid: false, status: status);

        Assert.IsTrue(await Deliver("payment_intent.succeeded", PaymentIntentOfTheOrder));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _orderService.VerifyNoOtherCalls();
        VerifyErrorLogged(Times.Once(), "evt_1", "#1001", "pi_5", status.ToString());
    }

    [TestMethod]
    public async Task WebHook_InvoicePaidForTheSubscriptionStartAgain_RecordsTheCycleWithoutPayingTwice()
    {
        SetupInitialPayment(canMarkPaid: false, status: TransactionStatus.Paid);

        Assert.IsTrue(await Deliver("invoice.paid", InvoiceJson("subscription_create")));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.AreEqual(0, _handler.Requests.Count);
        _mediator.Verify(x => x.Send(It.IsAny<RecordRecurringPaymentCycleCommand>(), It.IsAny<CancellationToken>()),
            Times.Once);
        VerifyErrorLogged(Times.Never());
    }

    //a subscription session paid after the order was cancelled: nothing is recorded, staff must refund it
    [TestMethod]
    public async Task WebHook_InvoicePaidForTheSubscriptionStartOfACancelledPayment_LogsIt()
    {
        SetupInitialPayment(canMarkPaid: false, status: TransactionStatus.Canceled);

        Assert.IsTrue(await Deliver("invoice.paid", InvoiceJson("subscription_create")));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyErrorLogged(Times.Once(), "in_2", "#1001", nameof(TransactionStatus.Canceled));
    }

    [TestMethod]
    public async Task WebHook_InvoicePaidCommandFails_Throws_SoStripeSendsItAgain()
    {
        _mediator.Setup(x => x.Send(It.IsAny<RecordRecurringPaymentCycleCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database down"));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            Deliver("invoice.paid", InvoiceJson("subscription_cycle")));
    }

    [TestMethod]
    [DataRow("subscription_update")]
    [DataRow("manual")]
    public async Task WebHook_InvoiceNotACycle_RecordsNothing(string billingReason)
    {
        await Deliver("invoice.paid", InvoiceJson(billingReason));
        await Deliver("invoice.payment_failed", InvoiceJson(billingReason));

        _mediator.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task WebHook_InvoiceOfASubscriptionTheShopDidNotStart_RecordsNothing()
    {
        await Deliver("invoice.paid", InvoiceJson("subscription_cycle", "{}"));

        _mediator.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task WebHook_InvoicePaymentFailed_RecordsTheFailure()
    {
        Assert.IsTrue(await Deliver("invoice.payment_failed", InvoiceJson("subscription_cycle")));

        _mediator.Verify(x => x.Send(It.Is<RecordRecurringPaymentFailureCommand>(c =>
            c.RecurringPaymentId == "rp1" && c.ProviderReference == "sub_1" && c.CycleReference == "in_2" &&
            c.Reason == "Stripe could not charge invoice INV-2 (attempt 2)"), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task WebHook_SubscriptionDeleted_RecordsTheEndWithTheSubscription()
    {
        Assert.IsTrue(await Deliver("customer.subscription.deleted",
            $$$"""{"id":"sub_1","object":"subscription","status":"canceled","metadata":{{{SubscriptionMetadata}}}}"""));

        _mediator.Verify(x => x.Send(It.Is<RecordRecurringPaymentEndedCommand>(c =>
            c.RecurringPaymentId == "rp1" && c.ProviderReference == "sub_1"), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task WebHook_SubscriptionCheckoutCompleted_RecordsTheSubscriptionAtOnce()
    {
        Assert.IsTrue(await Deliver("checkout.session.completed",
            $$$"""{"id":"cs_1","object":"checkout.session","mode":"subscription","subscription":"sub_1","metadata":{{{SubscriptionMetadata}}}}"""));

        _mediator.Verify(x => x.Send(It.Is<RecordRecurringPaymentReferenceCommand>(c =>
            c.RecurringPaymentId == "rp1" && c.ProviderReference == "sub_1"), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task WebHook_OneOffCheckoutCompleted_RecordsNothing()
    {
        await Deliver("checkout.session.completed",
            """{"id":"cs_1","object":"checkout.session","mode":"payment","metadata":{}}""");

        _mediator.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task WebHook_PaymentIntentOfASubscription_IsLeftToTheInvoice()
    {
        await Deliver("payment_intent.succeeded",
            """{"id":"pi_9","object":"payment_intent","amount":1999,"currency":"usd","metadata":{}}""");

        _paymentTransactionService.VerifyNoOtherCalls();
        _mediator.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task WebHook_BadSignature_IsRefused()
    {
        //an error, so the webhook answers 400 and Stripe sends the event again
        await Assert.ThrowsAsync<StripeException>(() =>
            _service.WebHookProcessPayment("t=1,v1=00", """{"id":"evt_1","object":"event"}"""));

        _mediator.VerifyNoOtherCalls();
        //a warning without the stack: anyone can post to the webhook, and a wrong secret must still show
        _logger.Verify(x => x.Log(LogLevel.Warning, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), null,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    //the store of the payment uses another webhook secret than the one the event was verified with
    private void OtherSecretForStoreOfThePayment(string? secret = "whsec_other")
    {
        _settingService.Setup(s => s.LoadSetting<StripeCheckoutPaymentSettings>("s2"))
            .ReturnsAsync(new StripeCheckoutPaymentSettings { ApiKey = "sk_s2", WebhookEndpointSecret = secret });
    }

    [TestMethod]
    [DataRow("whsec_other")]
    [DataRow("")]
    [DataRow(null)]
    public async Task WebHook_PaymentIntentOfAStoreWithAnotherSecret_RecordsNothing(string? storeSecret)
    {
        var transaction = SetupInitialPayment();
        transaction.AuthorizationTransactionId = null;
        OtherSecretForStoreOfThePayment(storeSecret);

        //answered as handled: sending the event again cannot change the result
        Assert.IsTrue(await Deliver("payment_intent.succeeded", PaymentIntentOfTheOrder));

        Assert.IsNull(transaction.AuthorizationTransactionId);
        _mediator.VerifyNoOtherCalls();
        VerifyErrorLogged(Times.Once(), "evt_1", "s2");
    }

    [TestMethod]
    [DataRow("subscription_create")]
    [DataRow("subscription_cycle")]
    public async Task WebHook_InvoicePaidForAStoreWithAnotherSecret_RecordsNothing(string billingReason)
    {
        SetupInitialPayment();
        OtherSecretForStoreOfThePayment();

        Assert.IsTrue(await Deliver("invoice.paid", InvoiceJson(billingReason)));

        _mediator.VerifyNoOtherCalls();
        Assert.AreEqual(0, _handler.Requests.Count);
    }

    //the order and the recurring payment are named separately, so each one is checked
    [TestMethod]
    public async Task WebHook_InvoicePaidNamingTheOrderOfAStoreWithAnotherSecret_LeavesTheOrderUnpaid()
    {
        var transaction = SetupInitialPayment();
        transaction.StoreId = "s3";
        _settingService.Setup(s => s.LoadSetting<StripeCheckoutPaymentSettings>("s3"))
            .ReturnsAsync(new StripeCheckoutPaymentSettings { WebhookEndpointSecret = "whsec_other" });

        Assert.IsTrue(await Deliver("invoice.paid", InvoiceJson("subscription_create")));

        _mediator.Verify(x => x.Send(It.IsAny<MarkAsPaidCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediator.Verify(x => x.Send(It.IsAny<RecordRecurringPaymentCycleCommand>(), It.IsAny<CancellationToken>()),
            Times.Once);
        VerifyErrorLogged(Times.Once(), "evt_1", "s3");
    }

    [TestMethod]
    public async Task WebHook_InvoicePaymentFailedForAStoreWithAnotherSecret_RecordsNothing()
    {
        OtherSecretForStoreOfThePayment();

        Assert.IsTrue(await Deliver("invoice.payment_failed", InvoiceJson("subscription_cycle")));

        _mediator.VerifyNoOtherCalls();
        VerifyErrorLogged(Times.Once(), "evt_1", "s2");
    }

    [TestMethod]
    public async Task WebHook_SubscriptionDeletedForAStoreWithAnotherSecret_RecordsNothing()
    {
        OtherSecretForStoreOfThePayment();

        Assert.IsTrue(await Deliver("customer.subscription.deleted",
            $$$"""{"id":"sub_1","object":"subscription","status":"canceled","metadata":{{{SubscriptionMetadata}}}}"""));

        _mediator.VerifyNoOtherCalls();
        VerifyErrorLogged(Times.Once(), "evt_1", "s2");
    }

    [TestMethod]
    public async Task WebHook_SubscriptionCheckoutCompletedForAStoreWithAnotherSecret_RecordsNothing()
    {
        OtherSecretForStoreOfThePayment();

        Assert.IsTrue(await Deliver("checkout.session.completed",
            $$$"""{"id":"cs_1","object":"checkout.session","mode":"subscription","subscription":"sub_1","metadata":{{{SubscriptionMetadata}}}}"""));

        _mediator.VerifyNoOtherCalls();
        VerifyErrorLogged(Times.Once(), "evt_1", "s2");
    }

    //with an empty key anyone can compute the signature
    [TestMethod]
    [DataRow("")]
    [DataRow("  ")]
    [DataRow(null)]
    public async Task WebHook_NoWebhookSecret_IsRefused(string? secret)
    {
        _settings.WebhookEndpointSecret = secret;
        var json = $$$"""{"id":"evt_1","object":"event","api_version":"{{{StripeConfiguration.ApiVersion}}}","type":"payment_intent.succeeded","data":{"object":{{{PaymentIntentOfTheOrder}}}}}""";

        await Assert.ThrowsAsync<Exception>(() =>
            _service.WebHookProcessPayment(SignatureFor(json, secret ?? ""), json));

        _paymentTransactionService.VerifyNoOtherCalls();
        _mediator.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task WebHook_EventFails_LogsTheErrorWithTheEventId_AndThrows()
    {
        var exception = new InvalidOperationException("database down");
        _paymentTransactionService.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ThrowsAsync(exception);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Deliver("payment_intent.succeeded", PaymentIntentOfTheOrder));

        _logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => $"{state}".Contains("evt_1")), exception,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    private class TestStripeCheckoutService(
        FakeStripeHandler handler,
        IContextAccessor contextAccessor,
        StripeCheckoutPaymentSettings settings,
        ILogger<StripeCheckoutService> logger,
        IMediator mediator,
        IOrderService orderService,
        IPaymentTransactionService paymentTransactionService,
        IRecurringPaymentService recurringPaymentService,
        ISettingService settingService)
        : StripeCheckoutService(contextAccessor, settings, logger, mediator, orderService, paymentTransactionService,
            recurringPaymentService, settingService)
    {
        protected override IStripeClient CreateStripeClient(string apiKey)
        {
            return new StripeClient(apiKey, httpClient: new SystemNetHttpClient(new HttpClient(handler)));
        }
    }

    private class FakeStripeHandler : HttpMessageHandler
    {
        private readonly Dictionary<HttpMethod, (HttpStatusCode status, string json, (string name, string value)[] headers)>
            _responses = new();

        private Exception? _failure;

        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

        public void Respond(HttpMethod method, HttpStatusCode status, string json,
            params (string name, string value)[] headers)
        {
            _responses[method] = (status, json, headers);
        }

        public void Fail(Exception failure)
        {
            _failure = failure;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add((request,
                request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            if (_failure != null)
                throw _failure;

            var (status, json, headers) = _responses[request.Method];
            var response = new HttpResponseMessage(status) {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            foreach (var (name, value) in headers)
                response.Headers.Add(name, value);
            return response;
        }
    }
}