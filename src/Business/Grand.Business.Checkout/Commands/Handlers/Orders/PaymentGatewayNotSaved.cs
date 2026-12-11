using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Domain.Payments;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

/// <summary>
///     What the capture, refund and void commands do when the payment gateway did its part, but the shop could not
///     save it: the error must not read as one the gateway refused, as doing it again could move the money twice
/// </summary>
internal static class PaymentGatewayNotSaved
{
    /// <summary>
    ///     Logs the failure as critical and writes it on the payment transaction, where the store owner settles it
    /// </summary>
    /// <param name="done">What the gateway did, as in "the payment gateway {done} the payment"</param>
    /// <returns>The error to show</returns>
    public static async Task<string> Record(IPaymentTransactionService paymentTransactionService, ILogger logger,
        PaymentTransaction paymentTransaction, string done, Exception exception)
    {
        logger.LogCritical(exception,
            "The payment gateway {Done} the payment transaction {PaymentTransactionId} (order code {OrderCode}), but the shop could not save it",
            done, paymentTransaction.Id, paymentTransaction.OrderCode);

        var error =
            $"The payment gateway {done} the payment, but the shop could not save it: {exception.Message}. Check the payment at the gateway before you try again.";
        try
        {
            var stored = await paymentTransactionService.GetById(paymentTransaction.Id);
            if (stored != null)
            {
                stored.Errors.Add(error);
                await paymentTransactionService.UpdatePaymentTransaction(stored);
            }
        }
        catch (Exception exc)
        {
            //the critical entry above is what the store owner settles it from
            logger.LogError(exc, "Could not record the error on the payment transaction {PaymentTransactionId}",
                paymentTransaction.Id);
        }

        return error;
    }
}
