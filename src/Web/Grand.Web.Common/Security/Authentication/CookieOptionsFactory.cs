using Grand.Infrastructure.Configuration;
using Microsoft.AspNetCore.Http;

namespace Grand.Web.Common.Security.Authentication;

/// <summary>
/// Factory for creating secure cookie options
/// </summary>
public class CookieOptionsFactory(SecurityConfig securityConfig, IHttpContextAccessor httpContextAccessor)
    : ICookieOptionsFactory
{
    public string? CookiePrefix => securityConfig.CookiePrefix;

    /// <summary>
    /// Creates cookie options with proper security settings
    /// </summary>
    /// <param name="expiresDate">Optional explicit expiration date</param>
    /// <returns>Configured cookie options</returns>
    public CookieOptions Create(DateTime? expiresDate = null)
    {
        var cookieExpiresDate = expiresDate ?? DateTime.UtcNow.AddHours(securityConfig.CookieAuthExpires);

        var options = new CookieOptions {
            HttpOnly = true,
            Expires = cookieExpiresDate,
            //the same rule as the authentication and session cookies: Secure whenever the request is HTTPS
            Secure = securityConfig.CookieSecurePolicyAlways || httpContextAccessor.HttpContext?.Request.IsHttps == true,
            SameSite = securityConfig.CookieSameSite,
        };

        return options;
    }
}
