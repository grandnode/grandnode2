using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Domain.Payments;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

/// <summary>
///     What the capture, refund and void commands do when it is not plain whether the money moved: the error must not
///     read as one the gateway refused, and the transaction is blocked, as doing it again could move the money twice
/// </summary>
internal static class PaymentGatewayOutcome
{
    /// <summary>
    ///     The gateway did its part, but the shop could not save it: logged as critical and written on the payment
    ///     transaction, where the store owner settles it
    /// </summary>
    /// <param name="done">What the gateway did, as in "the payment gateway {done} the payment"</param>
    /// <returns>The error to show</returns>
    public static async Task<string> RecordNotSaved(IPaymentTransactionService paymentTransactionService,
        ILogger logger, PaymentTransaction paymentTransaction, string done, Exception exception)
    {
        logger.LogCritical(exception,
            "The payment gateway {Done} the payment transaction {PaymentTransactionId} (order code {OrderCode}), but the shop could not save it",
            done, paymentTransaction.Id, paymentTransaction.OrderCode);

        var error =
            $"The payment gateway {done} the payment, but the shop could not save it: {exception.Message}. Check the payment at the gateway before you try again.";
        await WriteError(paymentTransactionService, logger, paymentTransaction, error);
        return error;
    }

    /// <summary>
    ///     The gateway call threw: a timeout may come after the gateway did it, so the outcome is unknown. Logged and
    ///     written on the payment transaction, so nobody tries again before checking the gateway
    /// </summary>
    /// <param name="done">What the gateway may have done, as in "it may have {done} the payment"</param>
    /// <returns>The error to show</returns>
    public static async Task<string> RecordUnknown(IPaymentTransactionService paymentTransactionService,
        ILogger logger, PaymentTransaction paymentTransaction, string done, Exception exception)
    {
        logger.LogError(exception,
            "The payment gateway gave no answer for the payment transaction {PaymentTransactionId} (order code {OrderCode}); it may have {Done} it",
            paymentTransaction.Id, paymentTransaction.OrderCode, done);

        var error =
            $"The payment gateway gave no answer: {exception.Message}. It may have {done} the payment: check the payment at the gateway before you try again.";
        await WriteError(paymentTransactionService, logger, paymentTransaction, error);
        return error;
    }

    private static async Task WriteError(IPaymentTransactionService paymentTransactionService, ILogger logger,
        PaymentTransaction paymentTransaction, string error)
    {
        try
        {
            //capture, refund and void wait until someone checked the payment at the gateway
            await paymentTransactionService.RequireGatewayCheck(paymentTransaction.Id);

            //only these fields are written: the rest of the transaction may be changed meanwhile, by a gateway report
            var stored = await paymentTransactionService.GetById(paymentTransaction.Id);
            var errors = stored?.Errors?.ToList() ?? [];
            errors.Add(error);
            await paymentTransactionService.SetError(paymentTransaction.Id, errors);
        }
        catch (Exception exc)
        {
            //the entry logged before is what the store owner settles it from
            logger.LogError(exc, "Could not record the error on the payment transaction {PaymentTransactionId}",
                paymentTransaction.Id);
        }
    }
}
