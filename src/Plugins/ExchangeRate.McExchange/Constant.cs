namespace ExchangeRate.McExchange;

public static class Constant
{
    public static string DefaultHttpClientName => "ExchangeRateHttpClient";
    public static string EcbUrl => "https://www.ecb.int/stats/eurofxref/eurofxref-daily.xml";
    public static string NbpUrl => "https://api.nbp.pl/api/exchangerates/tables/A/";
}