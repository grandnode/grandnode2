using Grand.Business.Core.Enums.Checkout;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Infrastructure.Plugins;

namespace Grand.Business.Core.Interfaces.Checkout.Payments;

/// <summary>
///     Provides an interface for creating payment gateways & methods
/// </summary>
public interface IPaymentProvider : IProvider
{
    #region Methods

    /// <summary>
    ///     Init a process a payment transaction
    /// </summary>
    /// <returns>Payment transaction, or null when the method keeps none before the order is placed</returns>
    Task<PaymentTransaction?> InitPaymentTransaction();

    /// <summary>
    ///     Process a payment
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    /// <returns>Process payment result</returns>
    Task<ProcessPaymentResult> ProcessPayment(PaymentTransaction paymentTransaction);

    /// <summary>
    ///     Post process payment
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    Task PostProcessPayment(PaymentTransaction paymentTransaction);

    /// <summary>
    ///     Post redirect payment (used by payment gateways that redirecting to a another URL)
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    Task<string> PostRedirectPayment(PaymentTransaction paymentTransaction);

    /// <summary>
    ///     Returns a value indicating whether payment method should be hidden during checkout
    /// </summary>
    /// <param name="cart">Shopping cart</param>
    /// <returns>true - hide; false - display.</returns>
    Task<bool> HidePaymentMethod(IList<ShoppingCartItem> cart);

    /// <summary>
    ///     Gets additional handling fee
    /// </summary>
    /// <param name="cart">Shopping cart</param>
    /// <returns>Additional handling fee</returns>
    Task<double> GetAdditionalHandlingFee(IList<ShoppingCartItem> cart);

    /// <summary>
    ///     Captures payment
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    /// <returns>Capture payment result</returns>
    Task<CapturePaymentResult> Capture(PaymentTransaction paymentTransaction);

    /// <summary>
    ///     Refunds a payment
    /// </summary>
    /// <param name="refundPaymentRequest">Request</param>
    /// <returns>Result</returns>
    Task<RefundPaymentResult> Refund(RefundPaymentRequest refundPaymentRequest);

    /// <summary>
    ///     Voids a payment
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    /// <returns>Result</returns>
    Task<VoidPaymentResult> Void(PaymentTransaction paymentTransaction);

    /// <summary>
    ///     Cancel payment transaction
    /// </summary>
    /// <remarks>
    ///     Called for a cancelled order while the payment transaction is locked, so do not send a command that
    ///     registers a payment for it from here
    /// </remarks>
    /// <param name="paymentTransaction">Payment transaction</param>
    Task CancelPayment(PaymentTransaction paymentTransaction);

    /// <summary>
    ///     Gets a value indicating whether customers can complete a payment after order is placed but not completed (for
    ///     redirection payment methods)
    /// </summary>
    /// <param name="paymentTransaction">PaymentTransaction</param>
    /// <returns>Result</returns>
    Task<bool> CanRePostRedirectPayment(PaymentTransaction paymentTransaction);

    /// <summary>
    ///     Validate payment form
    /// </summary>
    /// <param name="model">Dictionary</param>
    /// <returns>List of validating errors</returns>
    Task<IList<string>> ValidatePaymentForm(IDictionary<string, string> model);

    /// <summary>
    ///     Get payment information
    /// </summary>
    /// <param name="model">Dictionary</param>
    /// <returns>Payment info holder, or null when the method keeps none before the order is placed</returns>
    Task<PaymentTransaction?> SavePaymentInfo(IDictionary<string, string> model);

    /// <summary>
    ///     Gets a route url for displaying plugin in public store ("payment info" checkout step)
    /// </summary>
    Task<string> GetControllerRouteName();

    /// <summary>
    ///     Gets a friendly name in the given language, for text that does not follow the current request
    ///     (e.g. order e-mails). Defaults to <see cref="IProvider.FriendlyName" />.
    /// </summary>
    /// <param name="languageId">Language identifier</param>
    string GetFriendlyName(string languageId) => FriendlyName;

    #endregion

    #region Properties

    /// <summary>
    ///     Gets a payment method type
    /// </summary>
    PaymentMethodType PaymentMethodType { get; }

    /// <summary>
    ///     Gets whether the checkout asks for the buyer's purchase order number when this method is chosen
    /// </summary>
    PurchaseOrderNumberMode PurchaseOrderNumberMode => PurchaseOrderNumberMode.Disabled;

    /// <summary>
    ///     Gets a value indicating whether we should display a payment information page for this plugin
    /// </summary>
    Task<bool> SkipPaymentInfo();

    /// <summary>
    ///     Gets a payment method description that will be displayed on checkout pages in the public store
    /// </summary>
    Task<string> Description();

    /// <summary>
    ///     Gets a logo URL
    /// </summary>
    string LogoURL { get; }

    /// <summary>
    ///     Gets a value indicating whether capture is supported
    /// </summary>
    Task<bool> SupportCapture();

    /// <summary>
    ///     Gets a value indicating whether partial refund is supported
    /// </summary>
    Task<bool> SupportPartiallyRefund();

    /// <summary>
    ///     Gets a value indicating whether refund is supported
    /// </summary>
    Task<bool> SupportRefund();

    /// <summary>
    ///     Gets a value indicating whether void is supported
    /// </summary>
    Task<bool> SupportVoid();

    /// <summary>
    ///     Gets a value indicating whether the provider runs recurring payments: it starts the gateway's schedule in its
    ///     payment flow, charges every cycle and reports each one to the shop, the first one (the initial order's
    ///     payment) included
    /// </summary>
    Task<bool> SupportRecurringPayment() => Task.FromResult(false);

    /// <summary>
    ///     Cancels a recurring payment at the gateway, so no further cycle is charged
    /// </summary>
    /// <param name="recurringPayment">Recurring payment</param>
    /// <returns>Result</returns>
    Task<CancelRecurringPaymentResult> CancelRecurringPayment(RecurringPayment recurringPayment)
    {
        var result = new CancelRecurringPaymentResult();
        result.AddError("Recurring payment method not supported");
        return Task.FromResult(result);
    }

    #endregion
}