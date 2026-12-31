using Microsoft.AspNetCore.Http;

namespace Grand.Infrastructure.Configuration;

public class SecurityConfig
{
    /// <summary>
    ///     The rate limiter policy of the Web API sign-in. Declared here because the API module, which names it,
    ///     does not reference the project that registers it
    /// </summary>
    public const string ApiLoginRateLimitPolicy = "ApiLogin";

    /// <summary>
    ///     Gets or sets a value indicating whether to use Forwards proxied headers onto current request
    /// </summary>
    public bool UseForwardedHeaders { get; set; }

    /// <summary>
    ///     Gets or sets the addresses of the proxies whose forwarded headers are applied, e.g. [ "10.0.0.5" ].
    ///     Loopback is always trusted; a proxy on another host must be listed here or in
    ///     ForwardedHeadersKnownNetworks, or its headers are ignored and every visitor has the proxy's address
    /// </summary>
    public string[]? ForwardedHeadersKnownProxies { get; set; }

    /// <summary>
    ///     Gets or sets the networks (CIDR notation) of the proxies whose forwarded headers are applied, e.g. [ "10.0.0.0/8" ]
    /// </summary>
    public string[]? ForwardedHeadersKnownNetworks { get; set; }

    /// <summary>
    ///     Gets or sets how many proxies in front of the application are read from the forwarded headers. Default 1
    /// </summary>
    public int ForwardedHeadersForwardLimit { get; set; } = 1;

    /// <summary>
    ///     Gets or sets a value indicating whether to force use https
    /// </summary>
    public bool ForceUseHTTPS { get; set; }

    /// <summary>
    ///     Gets or sets a value for allowedHosts, is used for host filtering to bind your app to specific hostnames
    /// </summary>
    public string? AllowedHosts { get; set; }

    /// <summary>
    ///     Gets or sets a value for Key persistence location
    /// </summary>
    public string? KeyPersistenceLocation { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating for cookie expires in hours - default 24 * 365 = 8760
    /// </summary>
    public int CookieAuthExpires { get; set; }

    /// <summary>
    ///     Gets or sets a value for Cookie prefix
    /// </summary>
    public string? CookiePrefix { get; set; }

    /// <summary>
    ///     Gets or sets a value for Cookie SameSite
    /// </summary>
    public SameSiteMode CookieSameSite { get; set; }

    /// <summary>
    ///     Gets or sets a value for Cookie SameSite for external authentication
    /// </summary>
    public SameSiteMode CookieSameSiteExternalAuth { get; set; }

    /// <summary>
    ///     Gets or sets a value for Cookie claim issuer
    /// </summary>
    public string? CookieClaimsIssuer { get; set; }

    /// <summary>
    ///     Gets or sets a value of "Cookie SecurePolicy Always"
    /// </summary>
    public bool CookieSecurePolicyAlways { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether use the default security headers for your application
    /// </summary>
    public bool UseDefaultSecurityHeaders { get; set; }

    /// <summary>
    ///     HTTP Strict Transport Security Protocol
    ///     isn't recommended in development because the HSTS header is highly cacheable by browsers
    /// </summary>
    public bool UseHsts { get; set; }

    /// <summary>
    ///     Enforce HTTPS in ASP.NET Core
    /// </summary>
    public bool UseHttpsRedirection { get; set; }

    public int HttpsRedirectionRedirect { get; set; }
    public int? HttpsRedirectionHttpsPort { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether to verify access to a specific controller and action in the admin panel
    ///     using menu configuration.
    /// </summary>
    public bool AuthorizeAdminMenu { get; set; }

    /// <summary>
    ///     Server-side secret ("pepper") mixed into the PBKDF2 password hash. Optional but recommended: it must be stored
    ///     outside the database (appsettings/secret store), so a database-only leak is not enough to verify hashes offline.
    ///     Leave empty to hash without a pepper.
    ///     IMPORTANT: changing this value invalidates all existing PBKDF2 hashes (affected customers must reset their
    ///     password); legacy SHA hashes are unaffected. Set it once, before going live.
    /// </summary>
    public string? PasswordHashKey { get; set; }

    /// <summary>
    ///     PBKDF2 (HMAC-SHA256) iteration count for newly created/upgraded password hashes. Default 210000 (OWASP 2023).
    ///     The value is embedded in each stored hash, so raising it later does not break existing hashes.
    /// </summary>
    public int PasswordHashIterations { get; set; }

    /// <summary>
    ///     Hosts whose iframes survive HTML sanitization of rich-text content (product descriptions, blog posts, pages).
    ///     An iframe pointing anywhere else is removed, because its src is otherwise attacker-controlled.
    ///     Matching is case-insensitive on the host only; a leading "*." matches any subdomain.
    ///     Leave empty to fall back to the built-in video-embed defaults; set to a single empty entry to block every iframe.
    /// </summary>
    public string[]? SanitizerAllowedIframeHosts { get; set; }

    /// <summary>
    ///     Attributes allowed in rich-text content on top of the HtmlSanitizer defaults (href, src, alt, title, style
    ///     and the other formatting attributes). Event handlers (on*), data-* and Vue directives must never be listed:
    ///     the content is rendered unencoded inside Vue islands.
    ///     Leave unset to fall back to the built-in defaults (class and the iframe embed attributes); set to [] to allow
    ///     none of them. "id" is not a default: the storefront scripts look elements and globals up by id, and content
    ///     can take those names over.
    /// </summary>
    public string[]? SanitizerAllowedAttributes { get; set; }

    /// <summary>
    ///     Hosts on the internal network that picture URLs in Excel imports may point to. Any other host must resolve to
    ///     a public address, because the URL is written by whoever prepared the import file and would otherwise let it
    ///     reach services only the server can see. A listed host may also use a port other than 80/443.
    ///     Matching is case-insensitive on the host only; a leading "*." matches any subdomain. Empty by default.
    /// </summary>
    public string[]? PictureImportAllowedPrivateHosts { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether [SanitizeHtml] and [NoHtml] reject markup on save. Default true.
    ///     This is an operational escape hatch, not a security setting: turn it off only temporarily, if the
    ///     allowlist is found to reject legitimate content in production, while a fix is prepared - every field
    ///     these attributes guard (Vendor/Store-manager-editable rich text rendered unencoded via Html.Raw/v-html)
    ///     goes back to accepting raw, unsanitized HTML the moment this is false. Re-enable as soon as possible.
    /// </summary>
    public bool EnableHtmlSanitization { get; set; } = true;

    /// <summary>
    ///     How many times one IP address may ask for the link to a guest order within the window. Default 5; 0 = no limit
    /// </summary>
    public int GuestOrderRateLimitPermits { get; set; } = 5;

    /// <summary>
    ///     The window of the guest-order limit, in minutes. Default 10
    /// </summary>
    public int GuestOrderRateLimitWindowMinutes { get; set; } = 10;

    /// <summary>
    ///     How many times one IP address may send one storefront form (contact, reviews, comments, newsletter,
    ///     password recovery, attribute uploads, discount and gift voucher codes) within the window. Default 10; 0 = no limit
    /// </summary>
    public int StorefrontFormRateLimitPermits { get; set; } = 10;

    /// <summary>
    ///     The window of the storefront form limit, in minutes. Default 10
    /// </summary>
    public int StorefrontFormRateLimitWindowMinutes { get; set; } = 10;

    /// <summary>
    ///     How many times one IP address may ask for search suggestions within the window. The search box asks at most
    ///     once per 600 ms. Default 600; 0 = no limit
    /// </summary>
    public int SearchAutoCompleteRateLimitPermits { get; set; } = 600;

    /// <summary>
    ///     The window of the search suggestions limit, in minutes. Default 1
    /// </summary>
    public int SearchAutoCompleteRateLimitWindowMinutes { get; set; } = 1;

    /// <summary>
    ///     How many times one IP address may ask the Web API for a token (/Api/Token/Create) within the window.
    ///     Default 10; 0 = no limit
    /// </summary>
    public int ApiLoginRateLimitPermits { get; set; } = 10;

    /// <summary>
    ///     The window of the Web API sign-in limit, in minutes. Default 1
    /// </summary>
    public int ApiLoginRateLimitWindowMinutes { get; set; } = 1;
}