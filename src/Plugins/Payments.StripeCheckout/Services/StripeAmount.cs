using System.Globalization;

namespace Payments.StripeCheckout.Services;

/// <summary>
///     Amounts as Stripe takes them: in the smallest unit of the currency, see https://docs.stripe.com/currencies
/// </summary>
public static class StripeAmount
{
    //taken in whole units; ISK and UGX dropped their decimals too, but Stripe still takes them with two
    private static readonly HashSet<string> ZeroDecimalCurrencies = new(StringComparer.OrdinalIgnoreCase) {
        "BIF", "CLP", "DJF", "GNF", "JPY", "KMF", "KRW", "MGA", "PYG", "RWF", "VND", "VUV", "XAF", "XOF", "XPF"
    };

    //taken in thousandths, which the plugin does not convert: the payment method is hidden for them
    private static readonly HashSet<string> ThreeDecimalCurrencies = new(StringComparer.OrdinalIgnoreCase) {
        "BHD", "JOD", "KWD", "OMR", "TND"
    };

    public static bool IsSupported(string? currencyCode)
    {
        return currencyCode == null || !ThreeDecimalCurrencies.Contains(currencyCode);
    }

    public static decimal ToMinorUnits(double amount, string? currencyCode)
    {
        return (decimal)amount * Multiplier(currencyCode);
    }

    public static double FromMinorUnits(long amount, string? currencyCode)
    {
        return amount / (double)Multiplier(currencyCode);
    }

    public static string Format(long amount, string? currencyCode)
    {
        return FromMinorUnits(amount, currencyCode)
            .ToString(Multiplier(currencyCode) == 1 ? "0" : "0.00", CultureInfo.InvariantCulture);
    }

    private static int Multiplier(string? currencyCode)
    {
        return currencyCode != null && ZeroDecimalCurrencies.Contains(currencyCode) ? 1 : 100;
    }
}
