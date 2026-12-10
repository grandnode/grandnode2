using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Domain.Payments;

namespace Grand.Business.Core.Extensions;

/// <summary>
///     Payment extensions
/// </summary>
public static class PaymentExtensions
{
    /// <summary>
    ///     Is payment method active?
    /// </summary>
    /// <param name="paymentMethod">Payment method</param>
    /// <param name="paymentSettings">Payment settings</param>
    /// <returns>Result</returns>
    public static bool IsPaymentMethodActive(this IPaymentProvider paymentMethod,
        PaymentSettings paymentSettings)
    {
        ArgumentNullException.ThrowIfNull(paymentMethod);
        ArgumentNullException.ThrowIfNull(paymentSettings);

        return paymentSettings.ActivePaymentProviderSystemNames != null &&
               paymentSettings.ActivePaymentProviderSystemNames.Any(activeMethodSystemName =>
                   paymentMethod.SystemName.Equals(activeMethodSystemName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Gets what is left to refund of a payment transaction: only what was paid can be given back, so a partly
    ///     paid transaction refunds no more than its payments
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    /// <returns>The amount, never below zero</returns>
    public static double AmountLeftToRefund(this PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        //amounts refunded in parts add up with floating-point residue (0.1 + 0.2 is not 0.3), which is rounded off
        //so that a transaction refunded in full has nothing left. No currency has six decimals.
        return Math.Max(Math.Round(paymentTransaction.PaidAmount - paymentTransaction.RefundedAmount, 6), 0);
    }

    /// <summary>
    ///     Gets the status of a payment transaction after a refund: refunded once all that was paid is back
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction, with the refund counted in its refunded amount</param>
    /// <returns>Refunded or partially refunded</returns>
    public static TransactionStatus TransactionStatusAfterRefund(this PaymentTransaction paymentTransaction)
    {
        return paymentTransaction.AmountLeftToRefund() > 0
            ? TransactionStatus.PartiallyRefunded
            : TransactionStatus.Refunded;
    }

    /// <summary>
    ///     Gets the payment status of an order after a refund of its payment transaction: refunded once all that was
    ///     paid is back
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction, with the refund counted in its refunded amount</param>
    /// <returns>Refunded or partially refunded</returns>
    public static PaymentStatus PaymentStatusAfterRefund(this PaymentTransaction paymentTransaction)
    {
        return paymentTransaction.AmountLeftToRefund() > 0
            ? PaymentStatus.PartiallyRefunded
            : PaymentStatus.Refunded;
    }
}