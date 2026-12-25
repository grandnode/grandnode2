using Grand.Business.Core.Interfaces.Authentication;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Utilities.Authentication;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Infrastructure.Configuration;
using Grand.Web.Common.RequestCustomerResolvers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using System.Security.Cryptography;

namespace Grand.Web.Common.Security.Authentication;

/// <summary>
///     Represents service using cookie middleware for the authentication
/// </summary>
public class CookieAuthenticationService : IGrandAuthenticationService
{
    #region Ctor

    /// <summary>
    ///     Ctor
    /// </summary>
    /// <param name="customerSettings">Customer settings</param>
    /// <param name="customerService">Customer service</param>
    /// <param name="groupService">Group service</param>
    /// <param name="httpContextAccessor">HTTP context accessor</param>
    /// <param name="securityConfig">SecurityConfig</param>
    /// <param name="oidcSessionService">Server-side sessions of provider sign-ins</param>
    /// <param name="externalSignInPolicy">Accounts that must sign in through an external provider</param>
    /// <param name="oidcLinkService">Whether the provider sessions belong to the configured identity provider</param>
    /// <param name="dataProtectionProvider">Protects the guest cookie</param>
    /// <param name="logger">Logger</param>
    public CookieAuthenticationService(
        CustomerSettings customerSettings,
        ICustomerService customerService,
        IGroupService groupService,
        IHttpContextAccessor httpContextAccessor,
        ICookieOptionsFactory cookieOptionsFactory,
        SecurityConfig securityConfig,
        IOidcSessionService oidcSessionService,
        IExternalSignInPolicy externalSignInPolicy,
        IOidcLinkService oidcLinkService,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<CookieAuthenticationService> logger)
    {
        _customerCookieProtector = dataProtectionProvider.CreateProtector(CustomerCookiePurpose);
        _customerSettings = customerSettings;
        _customerService = customerService;
        _groupService = groupService;
        _httpContextAccessor = httpContextAccessor;
        _cookieOptionsFactory = cookieOptionsFactory;
        _securityConfig = securityConfig;
        _oidcSessionService = oidcSessionService;
        _externalSignInPolicy = externalSignInPolicy;
        _oidcLinkService = oidcLinkService;
        _logger = logger;
    }

    #endregion

    #region Const

    private string CustomerCookieName => $"{_securityConfig.CookiePrefix}Customer";

    //claim carrying the customer's stable id, so the authenticated session can be re-resolved unambiguously
    //(works regardless of per-store customer identity - the id is globally unique, unlike e-mail/username)
    private const string CustomerIdClaimType = "grand:customerId";

    //the guest cookie is protected: the customer GUID is also public (the shared wishlist URL), so a bare GUID
    //must not be enough to become that guest
    private const string CustomerCookiePurpose = "Grand.Web.Customer.Guest";

    #endregion

    #region Fields

    private readonly CustomerSettings _customerSettings;
    private readonly ICustomerService _customerService;
    private readonly IGroupService _groupService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ICookieOptionsFactory _cookieOptionsFactory;

    private readonly SecurityConfig _securityConfig;
    private readonly IOidcSessionService _oidcSessionService;
    private readonly IExternalSignInPolicy _externalSignInPolicy;
    private readonly IOidcLinkService _oidcLinkService;
    private readonly IDataProtector _customerCookieProtector;
    private readonly ILogger<CookieAuthenticationService> _logger;

    #endregion

    #region Methods

    /// <summary>
    ///     Sign in
    /// </summary>
    /// <param name="customer">Customer</param>
    /// <param name="isPersistent">Whether the authentication session is persisted across multiple requests</param>
    public virtual async Task SignIn(Customer customer, bool isPersistent)
    {
        ArgumentNullException.ThrowIfNull(customer);

        //a re-sign-in of the same customer (password, e-mail or username change) keeps the server-side
        //session of a provider sign-in, so idle/max lifetime, revalidation and back-channel logout still apply
        await SignIn(customer, isPersistent, await CurrentOidcSessionIdOf(customer));
    }

    private async Task<string?> CurrentOidcSessionIdOf(Customer customer)
    {
        if (_httpContextAccessor.HttpContext == null || string.IsNullOrEmpty(customer.Id))
            return null;

        var authenticateResult = await _httpContextAccessor.HttpContext.AuthenticateAsync(
            GrandCookieAuthenticationDefaults.AuthenticationScheme);
        if (authenticateResult?.Succeeded != true)
            return null;

        var customerId = authenticateResult.Principal?.FindFirst(claim =>
            claim.Type == CustomerIdClaimType &&
            claim.Issuer.Equals(_securityConfig.CookieClaimsIssuer, StringComparison.InvariantCultureIgnoreCase))?.Value;

        return customerId == customer.Id ? OidcSessionId(authenticateResult.Principal) : null;
    }

    /// <summary>
    ///     Sign in with a session started at the identity provider
    /// </summary>
    /// <param name="customer">Customer</param>
    /// <param name="isPersistent">Whether the authentication session is persisted across multiple requests</param>
    /// <param name="oidcSessionId">Id of the OidcSession; null or empty = an ordinary sign-in</param>
    public virtual async Task SignIn(Customer customer, bool isPersistent, string? oidcSessionId)
    {
        ArgumentNullException.ThrowIfNull(customer);

        //the same customer signing in through the provider again: the cookie that referenced the previous session is
        //replaced, so that session would never be used or ended again
        if (!string.IsNullOrEmpty(oidcSessionId) &&
            await CurrentOidcSessionIdOf(customer) is { Length: > 0 } previous && previous != oidcSessionId)
            await EndOidcSession(previous);

        //create claims for customer's username and email
        var claims = new List<Claim>();

        if (!string.IsNullOrEmpty(customer.Username))
            claims.Add(new Claim(ClaimTypes.Name, customer.Username, ClaimValueTypes.String,
                _securityConfig.CookieClaimsIssuer));

        if (!string.IsNullOrEmpty(customer.Email))
            claims.Add(new Claim(ClaimTypes.Email, customer.Email, ClaimValueTypes.Email,
                _securityConfig.CookieClaimsIssuer));

        //store the customer's stable id so the session is re-resolved by id (GetCustomerById) rather than by
        //e-mail/username, which is not unique when per-store customer identity is enabled
        if (!string.IsNullOrEmpty(customer.Id))
            claims.Add(new Claim(CustomerIdClaimType, customer.Id, ClaimValueTypes.String,
                _securityConfig.CookieClaimsIssuer));

        //add token
        var passwordToken = customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.PasswordToken);
        if (string.IsNullOrEmpty(passwordToken))
        {
            var passwordGuid = Guid.NewGuid().ToString();
            await _customerService.UpdateUserField(customer, SystemCustomerFieldNames.PasswordToken, passwordGuid);
            claims.Add(new Claim(ClaimTypes.UserData, passwordGuid, ClaimValueTypes.String,
                _securityConfig.CookieClaimsIssuer));
        }
        else
        {
            claims.Add(new Claim(ClaimTypes.UserData, passwordToken, ClaimValueTypes.String,
                _securityConfig.CookieClaimsIssuer));
        }

        //the server-side session of a provider sign-in: ending it ends this cookie
        if (!string.IsNullOrEmpty(oidcSessionId))
            claims.Add(new Claim(OidcSessionDefaults.SessionIdClaimType, oidcSessionId, ClaimValueTypes.String,
                _securityConfig.CookieClaimsIssuer));

        //create principal for the present scheme of authentication
        var userIdentity = new ClaimsIdentity(claims, GrandCookieAuthenticationDefaults.AuthenticationScheme);
        var userPrincipal = new ClaimsPrincipal(userIdentity);

        //set value that indicates whether the session is persisted and the time at which the authentication was issued
        var authenticationProperties = new AuthenticationProperties {
            IsPersistent = isPersistent,
            IssuedUtc = DateTime.UtcNow,
            ExpiresUtc = DateTime.UtcNow.AddHours(_securityConfig.CookieAuthExpires)
        };

        //sign in user
        if (_httpContextAccessor.HttpContext != null)
        {
            _httpContextAccessor.HttpContext.Response.Cookies.Delete(CustomerCookieName);

            await _httpContextAccessor.HttpContext.SignInAsync(GrandCookieAuthenticationDefaults.AuthenticationScheme, userPrincipal, authenticationProperties);
        }
    }

    /// <summary>
    ///     Sign out customer
    /// </summary>
    public virtual async Task SignOut()
    {
        //and then sign out customer from the present scheme of authentication
        if (_httpContextAccessor.HttpContext != null)
        {
            var authenticateResult = await _httpContextAccessor.HttpContext.AuthenticateAsync(
                GrandCookieAuthenticationDefaults.AuthenticationScheme);
            var oidcSessionId = authenticateResult?.Succeeded == true ? OidcSessionId(authenticateResult.Principal) : null;
            if (!string.IsNullOrEmpty(oidcSessionId))
                await EndOidcSession(oidcSessionId);
            if (authenticateResult?.Succeeded == true && _customerSettings.SignOutOnAllDevices)
                await ReplacePasswordToken(authenticateResult.Principal);

            await _httpContextAccessor.HttpContext.SignOutAsync(GrandCookieAuthenticationDefaults
                .AuthenticationScheme);
            //sign out also from other schema
            await _httpContextAccessor.HttpContext.SignOutAsync(GrandCookieAuthenticationDefaults
                .ExternalAuthenticationScheme);
        }
    }

    /// <summary>
    ///     Whether the current sign-in cookie references a session started at the identity provider
    /// </summary>
    public virtual async Task<bool> HasOidcSession()
    {
        if (_httpContextAccessor.HttpContext == null)
            return false;

        var authenticateResult = await _httpContextAccessor.HttpContext.AuthenticateAsync(
            GrandCookieAuthenticationDefaults.AuthenticationScheme);
        return authenticateResult?.Succeeded == true && !string.IsNullOrEmpty(OidcSessionId(authenticateResult.Principal));
    }

    /// <summary>
    ///     Get an authenticated customer
    /// </summary>
    /// <returns>Customer</returns>
    public virtual async Task<Customer?> GetAuthenticatedCustomer()
    {
        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext == null)
            return null;

        var authenticateResult = await httpContext.AuthenticateAsync(GrandCookieAuthenticationDefaults.AuthenticationScheme);
        if (!authenticateResult.Succeeded)
            return null;

        var customer = await RetrieveCustomer(authenticateResult.Principal);
        if (customer == null || !await IsValidCustomer(customer, authenticateResult.Principal))
            return null;

        return customer;
    }

    private async Task<Customer?> RetrieveCustomer(ClaimsPrincipal principal)
    {
        //prefer the stable customer id - unambiguous even with per-store customer identity
        var customerId = principal.FindFirst(claim =>
            claim.Type == CustomerIdClaimType &&
            claim.Issuer.Equals(_securityConfig.CookieClaimsIssuer, StringComparison.InvariantCultureIgnoreCase))
            ?.Value;

        if (!string.IsNullOrEmpty(customerId))
            return await _customerService.GetCustomerById(customerId);

        //fallback for sessions issued before the id claim existed (resolved globally, as before)
        if (_customerSettings.UsernamesEnabled)
        {
            var username = principal.FindFirst(claim =>
                claim.Type == ClaimTypes.Name &&
                claim.Issuer.Equals(_securityConfig.CookieClaimsIssuer, StringComparison.InvariantCultureIgnoreCase))
                ?.Value;

            if (!string.IsNullOrEmpty(username))
                return await _customerService.GetCustomerByUsername(username);
        }
        else
        {
            var email = principal.FindFirst(claim =>
                claim.Type == ClaimTypes.Email &&
                claim.Issuer.Equals(_securityConfig.CookieClaimsIssuer, StringComparison.InvariantCultureIgnoreCase))
                ?.Value;

            if (!string.IsNullOrEmpty(email))
                return await _customerService.GetCustomerByEmail(email);
        }

        return null;
    }

    private async Task<bool> IsValidCustomer(Customer customer, ClaimsPrincipal principal)
    {
        var passwordToken = customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.PasswordToken);
        if (!string.IsNullOrEmpty(passwordToken) && PasswordTokenOf(principal) != passwordToken)
            return false;

        if (!customer.Active || customer.Deleted || !await _groupService.IsRegistered(customer))
            return false;

        //a provider sign-in: the server-side session decides (ended, idle, refused by the provider)
        var oidcSessionId = OidcSessionId(principal);
        if (!string.IsNullOrEmpty(oidcSessionId))
            //a session of the previous provider is not confirmed at the configured one (its refresh token would go
            //there, and a refusal would revoke a subject of another provider): it is not used until the links are reviewed
            return await _oidcLinkService.LinksMatchProvider() &&
                   await _oidcSessionService.Validate(oidcSessionId, customer);

        //a cookie without a session (issued before the account was connected or before the provider became required)
        //would escape revalidation and back-channel logout: an account that must use the provider signs in again there;
        //in ProviderOnly only a break-glass account (password on the Admin panel) keeps a plain cookie
        return (await _externalSignInPolicy.PasswordSignIn(customer, SignInSurface.AdminPanel)).Allowed;
    }

    /// <summary>
    ///     The cookie is a ticket the server keeps no record of, so a copy taken before the sign-out would still be
    ///     accepted: the token it carries is replaced, which ends every sign-in of the account, on other devices too
    /// </summary>
    private async Task ReplacePasswordToken(ClaimsPrincipal principal)
    {
        var customer = await RetrieveCustomer(principal);
        var passwordToken = customer?.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.PasswordToken);
        //an old cookie, whose token was replaced already, does not end the sign-ins made after it
        if (customer == null || string.IsNullOrEmpty(passwordToken) || PasswordTokenOf(principal) != passwordToken)
            return;

        await _customerService.UpdateUserField(customer, SystemCustomerFieldNames.RefreshToken, "");
        await _customerService.UpdateUserField(customer, SystemCustomerFieldNames.PasswordToken,
            Guid.NewGuid().ToString());
    }

    private string? PasswordTokenOf(ClaimsPrincipal principal) =>
        principal.FindFirst(claim =>
            claim.Type == ClaimTypes.UserData &&
            claim.Issuer.Equals(_securityConfig.CookieClaimsIssuer, StringComparison.InvariantCultureIgnoreCase))?.Value;

    private async Task EndOidcSession(string sessionId)
    {
        try
        {
            await _oidcSessionService.End(sessionId, OidcSessionEndReason.SignOut);
        }
        catch (Exception ex)
        {
            //the cookie that referenced it is replaced anyway; the record goes with the cleanup task
            _logger.LogWarning(ex, "Could not end the OpenID Connect session {SessionId}", sessionId);
        }
    }

    private string? OidcSessionId(ClaimsPrincipal? principal) =>
        principal?.FindFirst(claim =>
            claim.Type == OidcSessionDefaults.SessionIdClaimType &&
            claim.Issuer.Equals(_securityConfig.CookieClaimsIssuer, StringComparison.InvariantCultureIgnoreCase))?.Value;

    /// <summary>
    ///     Get customer cookie
    /// </summary>
    /// <returns>String value of cookie</returns>
    public virtual Task<string?> GetCustomerGuid()
    {
        var cookie = _httpContextAccessor.HttpContext?.Request.Cookies[CustomerCookieName];
        if (string.IsNullOrEmpty(cookie))
            return Task.FromResult<string?>(null);

        try
        {
            return Task.FromResult<string?>(_customerCookieProtector.Unprotect(cookie));
        }
        catch (CryptographicException)
        {
            //not issued by the store (a bare GUID included), or protected with a key that is gone
            return Task.FromResult<string?>(null);
        }
    }

    /// <summary>
    ///     The bare GUID of a guest cookie written before the cookie was protected; null otherwise.
    ///     Transition only, removed in 2.6
    /// </summary>
    public virtual Task<string?> GetLegacyCustomerGuid()
    {
        var cookie = _httpContextAccessor.HttpContext?.Request.Cookies[CustomerCookieName];
        return Task.FromResult(GuestCustomerRules.TryParseCookie(cookie, out _) ? cookie : null);
    }

    /// <summary>
    ///     Set customer cookie
    /// </summary>
    /// <param name="customerGuid">Guid of the customer</param>
    public virtual Task SetCustomerGuid(Guid customerGuid)
    {
        if (_httpContextAccessor.HttpContext?.Response == null)
            return Task.CompletedTask;

        //Delete existing cookie value
        _httpContextAccessor.HttpContext.Response.Cookies.Delete(CustomerCookieName);

        //Get the date date of current cookie expiration
        var cookieExpiresDate = DateTime.UtcNow.AddHours(_securityConfig.CookieAuthExpires);

        //If provided guid is empty (only remove cookies)
        if (customerGuid == Guid.Empty)
            return Task.CompletedTask;

        //set new cookie value
        var options = _cookieOptionsFactory.Create(cookieExpiresDate);
        _httpContextAccessor.HttpContext.Response.Cookies.Append(CustomerCookieName,
            _customerCookieProtector.Protect(customerGuid.ToString()), options);

        return Task.CompletedTask;
    }

    #endregion
}