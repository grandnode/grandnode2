using Braintree;
using Braintree.Exceptions;
using Grand.Business.Core.Enums.Checkout;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Payments.BrainTree.Models;
using Payments.BrainTree.Validators;
using Environment = Braintree.Environment;
using TransactionStatus = Grand.Domain.Payments.TransactionStatus;
using Grand.Web.Common.Localization;

namespace Payments.BrainTree;

public class BrainTreePaymentProvider : IPaymentProvider
{
    //card data is collected by Braintree Hosted Fields only, so the session holds the nonce and nothing else
    private const string CardNonceSessionKey = "CardNonce";

    private readonly BrainTreePaymentSettings _brainTreePaymentSettings;
    private readonly IContextAccessor _contextAccessor;
    private readonly ICurrencyService _currencyService;
    private readonly ICustomerService _customerService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<BrainTreePaymentProvider> _logger;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly IShoppingCartSubTotalService _shoppingCartSubTotalService;
    private readonly IRequestTranslationService _translationService;

    public BrainTreePaymentProvider(
        IRequestTranslationService translationService,
        ICustomerService customerService,
        IHttpContextAccessor httpContextAccessor,
        IShoppingCartSubTotalService shoppingCartSubTotalService,
        ICurrencyService currencyService,
        IContextAccessor contextAccessor,
        IPaymentTransactionService paymentTransactionService,
        ILogger<BrainTreePaymentProvider> logger,
        BrainTreePaymentSettings brainTreePaymentSettings)
    {
        _translationService = translationService;
        _customerService = customerService;
        _httpContextAccessor = httpContextAccessor;
        _shoppingCartSubTotalService = shoppingCartSubTotalService;
        _currencyService = currencyService;
        _contextAccessor = contextAccessor;
        _paymentTransactionService = paymentTransactionService;
        _logger = logger;
        _brainTreePaymentSettings = brainTreePaymentSettings;
    }

    //the card is entered and paid for within the storefront's checkout requests
    private ISession Session => _httpContextAccessor.HttpContext?.Session
                                ?? throw new InvalidOperationException("BrainTree keeps the card nonce in the session of a checkout request");

    public Task<string> GetControllerRouteName()
    {
        return Task.FromResult("Plugin.PaymentBrainTree");
    }

    /// <summary>
    ///     Init a process a payment transaction
    /// </summary>
    /// <returns>Payment transaction</returns>
    public async Task<PaymentTransaction?> InitPaymentTransaction()
    {
        return await Task.FromResult<PaymentTransaction?>(null);
    }

    public async Task<IList<string>> ValidatePaymentForm(IDictionary<string, string> model)
    {
        var warnings = new List<string>();
        //validate
        var validator = new PaymentInfoValidator(_translationService);
        var paymentInfoModel = new PaymentInfoModel();
        if (model.TryGetValue("CardNonce", out var cardNonce))
            paymentInfoModel.CardNonce = cardNonce;

        var validationResult = await validator.ValidateAsync(paymentInfoModel);
        if (validationResult.IsValid) return await Task.FromResult(warnings);
        warnings.AddRange(validationResult.Errors.Select(error => error.ErrorMessage));
        return await Task.FromResult(warnings);
    }

    public async Task<PaymentTransaction?> SavePaymentInfo(IDictionary<string, string> model)
    {
        if (model.TryGetValue("CardNonce", out var cardNonce) && !StringValues.IsNullOrEmpty(cardNonce))
            Session.SetString(CardNonceSessionKey, cardNonce);

        return await Task.FromResult<PaymentTransaction?>(null);
    }

    /// <summary>
    ///     Process a payment
    /// </summary>
    /// <returns>Process payment result</returns>
    public async Task<ProcessPaymentResult> ProcessPayment(PaymentTransaction paymentTransaction)
    {
        var processPaymentResult = new ProcessPaymentResult();

        //get customer
        var customer = await _customerService.GetCustomerById(paymentTransaction.CustomerId)
                       ?? throw new InvalidOperationException("The customer of the payment transaction does not exist");
        var billingAddress = customer.BillingAddress
                             ?? throw new InvalidOperationException("BrainTree needs the customer's billing address");

        var gateway = CreateGateway();

        //new transaction request, paid with the nonce of the card verified by 3D Secure
        var session = Session;
        var transactionRequest = new TransactionRequest {
            Amount = Convert.ToDecimal(paymentTransaction.TransactionAmount),
            PaymentMethodNonce = session.GetString(CardNonceSessionKey),
            //the number the store and the gateway know the payment by
            OrderId = paymentTransaction.OrderCode
        };

        //the nonce is used once, so it leaves the session before the gateway is called, whatever the result
        session.Remove(CardNonceSessionKey);

        //address request
        var addressRequest = new AddressRequest {
            FirstName = billingAddress.FirstName,
            LastName = billingAddress.LastName,
            StreetAddress = billingAddress.Address1,
            PostalCode = billingAddress.ZipPostalCode
        };
        transactionRequest.BillingAddress = addressRequest;
        transactionRequest.CurrencyIsoCode = paymentTransaction.CurrencyCode;

        //transaction options request
        var transactionOptionsRequest = new TransactionOptionsRequest {
            SubmitForSettlement = true
        };
        transactionRequest.Options = transactionOptionsRequest;

        //sending a request
        Result<Transaction> result;
        try
        {
            result = await gateway.Transaction.SaleAsync(transactionRequest);
        }
        catch (Exception exc) when (!RefusedByGateway(exc))
        {
            //the answer was lost, by a timeout or a dropped connection, but the card may have been charged
            if (!await CardCharged(gateway, paymentTransaction))
                return await PaymentNotConfirmed(paymentTransaction, exc);

            processPaymentResult.PaidAmount = paymentTransaction.TransactionAmount;
            processPaymentResult.NewPaymentTransactionStatus = TransactionStatus.Paid;
            return processPaymentResult;
        }

        //result
        if (result.IsSuccess())
        {
            processPaymentResult.PaidAmount = paymentTransaction.TransactionAmount;
            processPaymentResult.NewPaymentTransactionStatus = TransactionStatus.Paid;
        }
        else
        {
            processPaymentResult.AddError("Error processing payment." + result.Message);
        }

        return processPaymentResult;
    }

    //the gateway turned the request away before it was processed, so no card was charged
    private static bool RefusedByGateway(Exception exception)
    {
        return exception is AuthenticationException or AuthorizationException or ConfigurationException
            or NotFoundException or TooManyRequestsException or UpgradeRequiredException;
    }

    private async Task<bool> CardCharged(IBraintreeGateway gateway, PaymentTransaction paymentTransaction)
    {
        try
        {
            var charges = await gateway.Transaction.SearchAsync(new TransactionSearchRequest()
                .OrderId.Is(paymentTransaction.OrderCode)
                .Status.IncludedIn(Braintree.TransactionStatus.SUBMITTED_FOR_SETTLEMENT,
                    Braintree.TransactionStatus.SETTLEMENT_PENDING, Braintree.TransactionStatus.SETTLING,
                    Braintree.TransactionStatus.SETTLED));
            return charges.MaximumCount > 0;
        }
        catch (Exception exc)
        {
            _logger.LogError(exc, "Could not look up the payment of the order code {OrderCode} in BrainTree",
                paymentTransaction.OrderCode);
            return false;
        }
    }

    /// <summary>
    ///     It stays unknown whether the card was charged: the store has to check the payment in BrainTree
    /// </summary>
    private async Task<ProcessPaymentResult> PaymentNotConfirmed(PaymentTransaction paymentTransaction,
        Exception exception)
    {
        _logger.LogCritical(exception,
            "BrainTree gave no answer for the payment transaction {PaymentTransactionId} (order code {OrderCode}); the card may have been charged, but no order is placed",
            paymentTransaction.Id, paymentTransaction.OrderCode);
        try
        {
            //no longer temporary, so the panel does not hide it among the abandoned checkouts
            paymentTransaction.GatewayCheckRequired = true;
            paymentTransaction.Temp = false;
            await _paymentTransactionService.UpdatePaymentTransaction(paymentTransaction);
        }
        catch (Exception exc)
        {
            //the critical entry above is what the store owner settles it from
            _logger.LogError(exc, "Could not flag the payment transaction {PaymentTransactionId}",
                paymentTransaction.Id);
        }

        var result = new ProcessPaymentResult();
        result.AddError(string.Format(_translationService.GetResource("Checkout.PaymentNotConfirmed"),
            paymentTransaction.OrderCode));
        return result;
    }

    protected virtual IBraintreeGateway CreateGateway()
    {
        return new BraintreeGateway {
            Environment = _brainTreePaymentSettings.UseSandBox ? Environment.SANDBOX : Environment.PRODUCTION,
            MerchantId = _brainTreePaymentSettings.MerchantId,
            PublicKey = _brainTreePaymentSettings.PublicKey,
            PrivateKey = _brainTreePaymentSettings.PrivateKey
        };
    }

    /// <summary>
    ///     Post process payment
    /// </summary>
    public Task PostProcessPayment(PaymentTransaction paymentTransaction)
    {
        //nothing
        return Task.CompletedTask;
    }

    /// <summary>
    ///     Post redirect payment (used by payment gateways that redirecting to a another URL)
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    public Task<string> PostRedirectPayment(PaymentTransaction paymentTransaction)
    {
        //nothing
        return Task.FromResult(string.Empty);
    }

    /// <summary>
    ///     Returns a value indicating whether payment method should be hidden during checkout
    /// </summary>
    /// <param name="cart">Shopping cart</param>
    /// <returns>true - hide; false - display.</returns>
    public async Task<bool> HidePaymentMethod(IList<ShoppingCartItem> cart)
    {
        //you can put any logic here
        //for example, hide this payment method if all products in the cart are downloadable
        //or hide this payment method if current customer is from certain country
        //return false;
        return await Task.FromResult(false);
    }

    /// <summary>
    ///     Gets additional handling fee
    /// </summary>
    /// <param name="cart">Shopping cart</param>
    /// <returns>Additional handling fee</returns>
    public async Task<double> GetAdditionalHandlingFee(IList<ShoppingCartItem> cart)
    {
        if (_brainTreePaymentSettings.AdditionalFee <= 0)
            return _brainTreePaymentSettings.AdditionalFee;

        if (_brainTreePaymentSettings.AdditionalFeePercentage)
        {
            //percentage of the subtotal, which is already in the working currency
            var subtotal = await _shoppingCartSubTotalService.GetShoppingCartSubTotal(cart,
                new CalculationContext(_contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore,
                _contextAccessor.WorkContext.WorkingCurrency, _contextAccessor.WorkContext.TaxDisplayType), true);
            return (float)subtotal.SubTotalWithDiscount * (float)_brainTreePaymentSettings.AdditionalFee / 100f;
        }

        //fixed value, kept in the primary store currency
        return await _currencyService.ConvertFromPrimaryStoreCurrency(_brainTreePaymentSettings.AdditionalFee,
            _contextAccessor.WorkContext.WorkingCurrency);
    }

    /// <summary>
    ///     Captures payment
    /// </summary>
    /// <returns>Capture payment result</returns>
    public async Task<CapturePaymentResult> Capture(PaymentTransaction paymentTransaction)
    {
        var result = new CapturePaymentResult();
        result.AddError("Capture method not supported");
        return await Task.FromResult(result);
    }

    /// <summary>
    ///     Refunds a payment
    /// </summary>
    /// <param name="refundPaymentRequest">Request</param>
    /// <returns>Result</returns>
    public async Task<RefundPaymentResult> Refund(RefundPaymentRequest refundPaymentRequest)
    {
        var result = new RefundPaymentResult();
        result.AddError("Refund method not supported");
        return await Task.FromResult(result);
    }

    /// <summary>
    ///     Voids a payment
    /// </summary>
    /// <returns>Result</returns>
    public async Task<VoidPaymentResult> Void(PaymentTransaction paymentTransaction)
    {
        var result = new VoidPaymentResult();
        result.AddError("Void method not supported");
        return await Task.FromResult(result);
    }

    /// <summary>
    ///     Cancel a payment
    /// </summary>
    /// <returns>Result</returns>
    public Task CancelPayment(PaymentTransaction paymentTransaction)
    {
        return Task.CompletedTask;
    }

    /// <summary>
    ///     Gets a value indicating whether customers can complete a payment after order is placed but not completed (for
    ///     redirection payment methods)
    /// </summary>
    /// <param name="paymentTransaction"></param>
    /// <returns>Result</returns>
    public async Task<bool> CanRePostRedirectPayment(PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        //it's not a redirection payment method. So we always return false
        return await Task.FromResult(false);
    }


    /// <summary>
    ///     Gets a value indicating whether capture is supported
    /// </summary>
    public async Task<bool> SupportCapture()
    {
        return await Task.FromResult(false);
    }

    /// <summary>
    ///     Gets a value indicating whether partial refund is supported
    /// </summary>
    public async Task<bool> SupportPartiallyRefund()
    {
        return await Task.FromResult(false);
    }

    /// <summary>
    ///     Gets a value indicating whether refund is supported
    /// </summary>
    public async Task<bool> SupportRefund()
    {
        return await Task.FromResult(false);
    }

    /// <summary>
    ///     Gets a value indicating whether void is supported
    /// </summary>
    public async Task<bool> SupportVoid()
    {
        return await Task.FromResult(false);
    }

    /// <summary>
    ///     Gets a payment method type
    /// </summary>
    public PaymentMethodType PaymentMethodType => PaymentMethodType.Standard;

    public string ConfigurationUrl => BrainTreeDefaults.ConfigurationUrl;

    public string SystemName => BrainTreeDefaults.ProviderSystemName;

    public string FriendlyName => _translationService.GetResource(BrainTreeDefaults.FriendlyName);

    public string GetFriendlyName(string languageId) =>
        _translationService.GetResource(BrainTreeDefaults.FriendlyName, languageId, returnEmptyIfNotFound: true);

    public int Priority => _brainTreePaymentSettings.DisplayOrder;

    public IList<string> LimitedToStores => new List<string>();

    public IList<string> LimitedToGroups => new List<string>();

    /// <summary>
    ///     Gets a value indicating whether we should display a payment information page for this plugin
    /// </summary>
    public async Task<bool> SkipPaymentInfo()
    {
        return await Task.FromResult(false);
    }

    /// <summary>
    ///     Gets a payment method description that will be displayed on checkout pages in the public store
    /// </summary>
    public async Task<string> Description()
    {
        return await Task.FromResult(
            _translationService.GetResource("Plugins.Payments.BrainTree.PaymentMethodDescription"));
    }

    public string LogoURL => "/Plugins/Payments.BrainTree/logo.jpg";
}