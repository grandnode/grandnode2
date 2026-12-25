using Microsoft.AspNetCore.Http;

namespace Grand.Web.Common.Extensions;

public static class GlobalPrivacyControlExtensions
{
    public const string HeaderName = "Sec-GPC";

    /// <summary>
    ///     Whether the request carries the Global Privacy Control signal (Sec-GPC: 1), the visitor's browser-wide
    ///     opt-out of the sale and sharing of their data
    /// </summary>
    public static bool HasGlobalPrivacyControl(this HttpRequest request)
    {
        //the specification defines only the value 1; anything else is no signal
        return request.Headers.TryGetValue(HeaderName, out var value) && value.ToString().Trim() == "1";
    }
}
