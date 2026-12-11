using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Authentication;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Queries.Customers;
using Grand.Business.Core.Utilities.Authentication;
using Grand.Business.Core.Utilities.Customers;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Extensions;
using Grand.SharedKernel.Attributes;
using Grand.Web.Commands.Models.Customers;
using Grand.Web.Common.Audit;
using Grand.Web.Common.Controllers;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Security.Authentication;
using Grand.Web.Common.Security.Authorization;
using Grand.Web.Common.Security.Captcha;
using Grand.Web.Common.Security.ExternalRegistration;
using Grand.Web.Common.Security.Oidc;
using Grand.Web.Common.Startup;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Common;
using Grand.Web.Features.Models.Customers;
using Grand.Web.Models.Common;
using Grand.Web.Models.Customer;
using Grand.Web.Services;
using Grand.Mediator;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Cryptography;
using Grand.Web.Common.Localization;

namespace Grand.Web.Controllers;

[DenySystemAccount]
[ApiGroup(SharedKernel.Extensions.ApiConstants.ApiGroupNameV2)]
public class AccountController : BasePublicController
{
    #region Ctor

    public AccountController(
        IGrandAuthenticationService authenticationService,
        IRequestTranslationService translationService,
        IContextAccessor contextAccessor,
        ICustomerService customerService,
        IGroupService groupService,
        ICustomerManagerService customerManagerService,
        ICountryService countryService,
        IMediator mediator,
        ICustomerMessageProviderService customerMessageProviderService,
        CaptchaSettings captchaSettings,
        CustomerSettings customerSettings,
        IGuestOrderGrantService guestOrderGrantService)
    {
        _authenticationService = authenticationService;
        _translationService = translationService;
        _contextAccessor = contextAccessor;
        _customerService = customerService;
        _groupService = groupService;
        _customerManagerService = customerManagerService;
        _customerSettings = customerSettings;
        _countryService = countryService;
        _customerMessageProviderService = customerMessageProviderService;
        _captchaSettings = captchaSettings;
        _mediator = mediator;
        _guestOrderGrantService = guestOrderGrantService;
    }

    #endregion

    #region My account / Auctions

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> Auctions()
    {
        if (_customerSettings.HideAuctionsTab)
            return RedirectToRoute("CustomerInfo");

        var model = await _mediator.Send(new GetAuctions
            { Customer = _contextAccessor.WorkContext.CurrentCustomer, Language = _contextAccessor.WorkContext.WorkingLanguage });

        return View(model);
    }

    #endregion

    #region My account / Notes

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> Notes()
    {
        if (_customerSettings.HideNotesTab)
            return RedirectToRoute("CustomerInfo");

        var model = await _mediator.Send(new GetNotes { Customer = _contextAccessor.WorkContext.CurrentCustomer });

        return View(model);
    }

    #endregion

    #region My account / Documents

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> Documents(DocumentPagingModel command)
    {
        if (_customerSettings.HideDocumentsTab)
            return RedirectToRoute("CustomerInfo");

        var model = await _mediator.Send(new GetDocuments {
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Command = command
        });

        return View(model);
    }

    #endregion

    #region My account / Reviews

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> Reviews()
    {
        if (_customerSettings.HideReviewsTab)
            return RedirectToRoute("CustomerInfo");

        var model = await _mediator.Send(new GetReviews
            { Customer = _contextAccessor.WorkContext.CurrentCustomer, Language = _contextAccessor.WorkContext.WorkingLanguage });

        return View(model);
    }

    #endregion

    #region My account / Courses

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> Courses()
    {
        if (_customerSettings.HideCoursesTab)
            return RedirectToRoute("CustomerInfo");

        var model = await _mediator.Send(new GetCourses {
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Language = _contextAccessor.WorkContext.WorkingLanguage
        });

        return View(model);
    }

    #endregion

    #region Fields

    private readonly IGrandAuthenticationService _authenticationService;
    private readonly IRequestTranslationService _translationService;
    private readonly IContextAccessor _contextAccessor;
    private readonly ICustomerService _customerService;
    private readonly IGroupService _groupService;
    private readonly ICustomerManagerService _customerManagerService;
    private readonly ICountryService _countryService;
    private readonly IMediator _mediator;
    private readonly ICustomerMessageProviderService _customerMessageProviderService;
    private readonly CustomerSettings _customerSettings;
    private readonly IGuestOrderGrantService _guestOrderGrantService;
    private readonly CaptchaSettings _captchaSettings;

    #endregion

    #region Login / logout

    //available even when navigation is not allowed
    [PublicStore(true)]
    [ClosedStore(true)]
    [IgnoreApi]
    public virtual async Task<IActionResult> Login(bool? checkoutAsGuest, string returnUrl,
        [FromServices] OidcLoginConfig oidcLoginConfig,
        [FromServices] IExternalAuthenticationService externalAuthenticationService)
    {
        var model = new LoginModel {
            UsernamesEnabled = _customerSettings.UsernamesEnabled,
            CheckoutAsGuest = checkoutAsGuest.GetValueOrDefault(),
            DisplayCaptcha = _captchaSettings.Enabled && _captchaSettings.ShowOnLoginPage,
            DisplayGuestOrderLink = _guestOrderGrantService.Allowed
        };
        if (!oidcLoginConfig.ProviderOnly)
            return View(model);

        //a signed-in account the store does not let through (e.g. no "Public store. Allow navigation") is sent here:
        //the provider would sign it in again and return to the same page (a loop), so offer the sign-out instead
        if (await _groupService.IsRegistered(_contextAccessor.WorkContext.CurrentCustomer))
        {
            model.SignedInWithoutAccess = true;
            return View(model);
        }

        //the identity provider is the only sign-in: go there, or say it cannot be reached (never redirect back here)
        var signInUrl = await ProviderSignInUrl(externalAuthenticationService, returnUrl);
        if (signInUrl != null)
            return Redirect(signInUrl);
        model.ExternalSignInUnavailable = true;
        return View(model);
    }

    /// <summary>
    ///     The sign-in address of the first active provider that can sign in, or null. Only a local return url is passed on.
    /// </summary>
    private async Task<string?> ProviderSignInUrl(IExternalAuthenticationService externalAuthenticationService,
        string? returnUrl)
    {
        var local = !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        var providers = externalAuthenticationService.LoadActiveAuthenticationProviders(
            _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore);
        foreach (var provider in providers.OfType<IExternalSignInPathProvider>())
        {
            var path = await provider.GetSignInPath(local);
            if (!string.IsNullOrEmpty(path))
                return HttpContext.Request.PathBase + path;
        }

        return null;
    }

    [HttpPost]
    //available even when navigation is not allowed
    [PublicStore(true)]
    [ClosedStore(true)]
    [IgnoreApi]
    public virtual async Task<IActionResult> Login(LoginModel model, string returnUrl)
    {
        if (ModelState.IsValid)
        {
            var loginResult =
                await _customerManagerService.LoginCustomer(
                    _customerSettings.UsernamesEnabled ? model.Username : model.Email, model.Password, _contextAccessor.StoreContext.CurrentStore.Id,
                    SignInSurface.Storefront);
            switch (loginResult)
            {
                case CustomerLoginResults.Successful:
                {
                    var customer = (_customerSettings.UsernamesEnabled
                                       ? await _customerService.GetCustomerByUsername(model.Username, _contextAccessor.StoreContext.CurrentStore.Id)
                                       : await _customerService.GetCustomerByEmail(model.Email, _contextAccessor.StoreContext.CurrentStore.Id))
                                   ?? throw new InvalidOperationException("The customer who signed in could not be loaded");
                    //sign in
                    return await SignInAction(customer, model.RememberMe, returnUrl);
                }
                case CustomerLoginResults.RequiresTwoFactor:
                {
                    var userName = _customerSettings.UsernamesEnabled ? model.Username : model.Email;
                    //the customer signed in with it
                    ArgumentException.ThrowIfNullOrEmpty(userName);
                    HttpContext.Session.SetString("RequiresTwoFactor", userName);
                    //the sign-in that follows the code must still go where the login was asked to go
                    if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                        HttpContext.Session.SetString("RequiresTwoFactorReturnUrl", returnUrl);
                    else
                        HttpContext.Session.Remove("RequiresTwoFactorReturnUrl");
                    return RedirectToRoute("TwoFactorAuthorization");
                }
            }
        }

        //If we got this far, something failed, redisplay form
        model.UsernamesEnabled = _customerSettings.UsernamesEnabled;
        model.DisplayCaptcha = _captchaSettings.Enabled && _captchaSettings.ShowOnLoginPage;
        model.DisplayGuestOrderLink = _guestOrderGrantService.Allowed;

        return View(model);
    }

    //the second step of Login, so available wherever Login is
    [PublicStore(true)]
    [ClosedStore(true)]
    [IgnoreApi]
    public async Task<IActionResult> TwoFactorAuthorization()
    {
        if (!_customerSettings.TwoFactorAuthenticationEnabled)
            return RedirectToRoute("Login");

        var username = HttpContext.Session.GetString("RequiresTwoFactor");
        if (string.IsNullOrEmpty(username))
            return RedirectToRoute("HomePage");

        var customer = _customerSettings.UsernamesEnabled
            ? await _customerService.GetCustomerByUsername(username, _contextAccessor.StoreContext.CurrentStore.Id)
            : await _customerService.GetCustomerByEmail(username, _contextAccessor.StoreContext.CurrentStore.Id);
        if (customer == null)
            return RedirectToRoute("HomePage");

        if (!customer.GetUserFieldFromEntity<bool>(SystemCustomerFieldNames.TwoFactorEnabled))
            return RedirectToRoute("HomePage");

        if (_customerSettings.TwoFactorAuthenticationType != TwoFactorAuthenticationType.AppVerification)
            await _mediator.Send(new GetTwoFactorAuthentication {
                Host = _contextAccessor.StoreContext.CurrentHost,
                Customer = customer,
                Language = _contextAccessor.WorkContext.WorkingLanguage,
                Store = _contextAccessor.StoreContext.CurrentStore
            });

        return View();
    }

    [PublicStore(true)]
    [ClosedStore(true)]
    [IgnoreApi]
    [HttpPost]
    public async Task<IActionResult> TwoFactorAuthorization(string token,
        [FromServices] ITwoFactorSignInService twoFactorSignInService)
    {
        if (!_customerSettings.TwoFactorAuthenticationEnabled)
            return RedirectToRoute("Login");

        var username = HttpContext.Session.GetString("RequiresTwoFactor");
        if (string.IsNullOrEmpty(username))
            return RedirectToRoute("HomePage");

        var customer = _customerSettings.UsernamesEnabled
            ? await _customerService.GetCustomerByUsername(username, _contextAccessor.StoreContext.CurrentStore.Id)
            : await _customerService.GetCustomerByEmail(username, _contextAccessor.StoreContext.CurrentStore.Id);
        if (customer == null)
            return RedirectToRoute("Login");

        switch (await twoFactorSignInService.CheckCode(customer, token, _customerSettings.TwoFactorAuthenticationType))
        {
            case TwoFactorSignInResult.Passed:
                //remove session
                HttpContext.Session.Remove("RequiresTwoFactor");
                var returnUrl = HttpContext.Session.GetString("RequiresTwoFactorReturnUrl");
                HttpContext.Session.Remove("RequiresTwoFactorReturnUrl");

                //sign in
                return await SignInAction(customer, false, returnUrl);
            case TwoFactorSignInResult.LockedOut:
                //the waiting sign-in is dropped: it starts again with the password once the lockout ends
                HttpContext.Session.Remove("RequiresTwoFactor");
                HttpContext.Session.Remove("RequiresTwoFactorReturnUrl");
                ModelState.AddModelError("",
                    _translationService.GetResource("Account.Login.WrongCredentials.LockedOut"));
                break;
            default:
                ModelState.AddModelError("", _translationService.GetResource(string.IsNullOrEmpty(token)
                    ? "Account.TwoFactorAuth.SecurityCodeIsRequired"
                    : "Account.TwoFactorAuth.WrongSecurityCode"));
                break;
        }

        return View();
    }

    [IgnoreApi]
    private async Task<IActionResult> SignInAction(Customer customer, bool createPersistentCookie = false,
        string? returnUrl = null)
    {
        //raise event       
        await _mediator.Publish(new CustomerLoggedInEvent(customer,
            _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore.Id,
            _contextAccessor.WorkContext.WorkingLanguage));

        //sign in new customer
        await _authenticationService.SignIn(customer, createPersistentCookie);

        if (string.IsNullOrEmpty(returnUrl) || !Url.IsLocalUrl(returnUrl))
            return RedirectToRoute("HomePage");

        return Redirect(returnUrl);
    }

    //available even when a store is closed
    [ClosedStore(true)]
    //available even when navigation is not allowed
    [PublicStore(true)]
    [IgnoreApi]
    public virtual async Task<IActionResult> Logout(
        [FromServices] StoreInformationSettings storeInformationSettings,
        [FromServices] IProviderSignOut providerSignOut,
        [FromServices] IAuditEventRecorder auditEventRecorder)
    {
        if (_contextAccessor.WorkContext.OriginalCustomerIfImpersonated != null)
        {
            //logout impersonated customer
            await _customerService.UpdateUserField<int?>(_contextAccessor.WorkContext.OriginalCustomerIfImpersonated,
                SystemCustomerFieldNames.ImpersonatedCustomerId, null);
            await auditEventRecorder.ImpersonationEnd(_contextAccessor.WorkContext.CurrentCustomer);

            //redirect back to customer details page (admin area)
            return RedirectToAction("Edit", "Customer",
                new { id = _contextAccessor.WorkContext.CurrentCustomer.Id, area = "Admin" });
        }

        //raise event       
        await _mediator.Publish(new CustomerLoggedOutEvent(_contextAccessor.WorkContext.CurrentCustomer));

        //standard logout, and the provider's end-session URL when the sign-in came from the identity provider
        var providerUrl = await providerSignOut.SignOut();

        //Cookie
        if (storeInformationSettings.DisplayCookieInformation) TempData["Grand.IgnoreCookieInformation"] = true;

        return providerUrl != null ? Redirect(providerUrl) : RedirectToRoute("HomePage");
    }

    #endregion

    #region Password recovery

    //available even when navigation is not allowed
    [PublicStore(true)]
    [HttpGet]
    public virtual IActionResult PasswordRecovery([FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (oidcLoginConfig.ProviderOnly)
            return RedirectToRoute("Login");

        var model = new PasswordRecoveryModel {
            DisplayCaptcha = _captchaSettings.Enabled && _captchaSettings.ShowOnPasswordRecoveryPage
        };
        return View(model);
    }

    [EnableRateLimiting(GrandCommonStartup.StorefrontFormRateLimitPolicy)]
    [HttpPost]
    [PublicStore(true)]
    public virtual async Task<ActionResult<PasswordRecoveryModel>> PasswordRecovery(PasswordRecoveryModel model,
        [FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (oidcLoginConfig.ProviderOnly)
            return RedirectToRoute("Login");

        if (!ModelState.IsValid) return View(model);

        var customer = await _customerService.GetCustomerByEmail(model.Email, _contextAccessor.StoreContext.CurrentStore.Id);
        await _mediator.Send(new PasswordRecoverySendCommand {
            Host = _contextAccessor.StoreContext.CurrentHost,
            Customer = customer,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Model = model
        });

        model.Result = _translationService.GetResource("Account.PasswordRecovery.EmailHasBeenSent");
        model.Send = true;
        return View(model);
    }

    [HttpGet]
    [PublicStore(true)]
    public virtual async Task<ActionResult<PasswordRecoveryConfirmModel>> PasswordRecoveryConfirm(string token, string email,
        [FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (oidcLoginConfig.ProviderOnly)
            return RedirectToRoute("Login");

        var customer = await _customerService.GetCustomerByEmail(email, _contextAccessor.StoreContext.CurrentStore.Id);
        var model = await _mediator.Send(new GetPasswordRecoveryConfirm { Customer = customer, Token = token });

        return View(model);
    }

    [HttpPost]
    //available even when navigation is not allowed
    [PublicStore(true)]
    public virtual async Task<IActionResult> PasswordRecoveryConfirm(PasswordRecoveryConfirmModel model,
        [FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (oidcLoginConfig.ProviderOnly)
            return RedirectToRoute("Login");

        if (!ModelState.IsValid) return View(model);

        var customer = await _customerService.GetCustomerByEmail(model.Email, _contextAccessor.StoreContext.CurrentStore.Id)
                       ?? throw new ArgumentException("No customer has the e-mail");
        //the validator requires the new password
        ArgumentException.ThrowIfNullOrEmpty(model.NewPassword);

        await _customerManagerService.ChangePassword(new ChangePasswordRequest(model.Email,
            _customerSettings.DefaultPasswordFormat, model.NewPassword), _contextAccessor.StoreContext.CurrentStore.Id);

        await _customerService.UpdateUserField(customer, SystemCustomerFieldNames.PasswordRecoveryToken, "");

        model.DisablePasswordChanging = true;
        model.Result = _translationService.GetResource("Account.PasswordRecovery.PasswordHasBeenChanged");

        return View(model);
    }

    #endregion

    #region Register

    //available even when navigation is not allowed
    [PublicStore(true)]
    [HttpGet]
    public virtual async Task<ActionResult<RegisterModel>> Register(
        [FromServices] IExternalRegistrationContext externalRegistrationContext,
        [FromServices] IExternalAuthenticationService externalAuthenticationService,
        [FromServices] OidcLoginConfig oidcLoginConfig,
        string? returnUrl = null)
    {
        //check whether registration is allowed; with AutoProvision the provider creates accounts whatever the store's type
        if (_customerSettings.UserRegistrationType == UserRegistrationType.Disabled &&
            oidcLoginConfig is not { ProviderOnly: true, AutoProvision: true })
            return RedirectToRoute("RegisterResult", new { resultId = (int)UserRegistrationType.Disabled });

        //check if customer is registered.
        if (await _groupService.IsRegistered(_contextAccessor.WorkContext.CurrentCustomer)) return RedirectToRoute("HomePage");

        var pendingIdentity = await externalRegistrationContext.GetPending();
        //AutoProvision never leaves a pending identity for the form: every visitor goes to the provider
        if (oidcLoginConfig.ProviderOnly && (pendingIdentity == null || oidcLoginConfig.AutoProvision))
        {
            //accounts come from the identity provider: send the visitor there, or say it cannot be reached
            var signInUrl = await ProviderSignInUrl(externalAuthenticationService, returnUrl);
            if (signInUrl != null)
                return Redirect(signInUrl);
            return View("Login", new LoginModel {
                UsernamesEnabled = _customerSettings.UsernamesEnabled,
                ExternalSignInUnavailable = true,
                DisplayGuestOrderLink = _guestOrderGrantService.Allowed
            });
        }

        var model = await _mediator.Send(new GetRegister {
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            ExcludeProperties = false,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore
        });

        PrepareExternalRegistration(model, pendingIdentity, externalAuthenticationService);
        return View(model);
    }

    private static void PrepareExternalRegistration(RegisterModel model, ExternalRegistrationIdentity? pending,
        IExternalAuthenticationService externalAuthenticationService)
    {
        model.ExternalRegistration = pending != null;
        model.ExternalConnects = ExternalRegistrationPolicy.ConnectsAtRegistration(pending);
        if (pending == null)
            return;

        model.Email = pending.Email;
        if (string.IsNullOrEmpty(model.FirstName)) model.FirstName = pending.FirstName;
        if (string.IsNullOrEmpty(model.LastName)) model.LastName = pending.LastName;
        model.ExternalProviderName =
            externalAuthenticationService.LoadAuthenticationProviderBySystemName(pending.ProviderSystemName)?.FriendlyName
            ?? pending.ProviderSystemName;
    }

    [HttpPost]
    //available even when navigation is not allowed
    [PublicStore(true)]
    public virtual async Task<IActionResult> Register(RegisterModel model, string returnUrl,
        [FromServices] IExternalRegistrationContext externalRegistrationContext,
        [FromServices] IExternalAuthenticationService externalAuthenticationService,
        [FromServices] OidcLoginConfig oidcLoginConfig)
    {
        //check whether registration is allowed
        if (_customerSettings.UserRegistrationType == UserRegistrationType.Disabled)
            return RedirectToRoute("RegisterResult", new { resultId = (int)UserRegistrationType.Disabled });

        //check if customer is registered. 
        if (await _groupService.IsRegistered(_contextAccessor.WorkContext.CurrentCustomer)) return RedirectToRoute("HomePage");

        var pending = await externalRegistrationContext.GetPending();
        //the identity provider is the only way to an account, and only through its verified e-mail
        if (oidcLoginConfig.ProviderOnly && pending is not { EmailVerified: true })
            return RedirectToRoute("Login");
        if (pending != null)
            model.Email = pending.Email;
        var registrationType = pending == null
            ? _customerSettings.UserRegistrationType
            : ExternalRegistrationPolicy.EffectiveRegistrationType(_customerSettings.UserRegistrationType, pending.EmailVerified);
        var connects = ExternalRegistrationPolicy.ConnectsAtRegistration(pending);

        if (ModelState.IsValid)
        {
            if (_customerSettings.UsernamesEnabled && model.Username != null) model.Username = model.Username.Trim();

            var isApproved = registrationType == UserRegistrationType.Standard;
            var username = _customerSettings.UsernamesEnabled ? model.Username : model.Email;
            var password = connects ? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) : model.Password;
            //the validator requires them
            ArgumentException.ThrowIfNullOrEmpty(model.Email);
            ArgumentException.ThrowIfNullOrEmpty(username);
            ArgumentException.ThrowIfNullOrEmpty(password);
            var registrationRequest = new RegistrationRequest(_contextAccessor.WorkContext.CurrentCustomer, model.Email,
                username,
                password,
                _customerSettings.DefaultPasswordFormat, _contextAccessor.StoreContext.CurrentStore.Id, isApproved);
            await _customerManagerService.RegisterCustomer(registrationRequest);

            //connect the provider identity before anything can sign the customer in
            var connected = false;
            if (connects)
            {
                var linkResult = await externalRegistrationContext.Complete(_contextAccessor.WorkContext.CurrentCustomer,
                    _contextAccessor.StoreContext.CurrentStore.Id);
                //the account is still the customer's (verified e-mail), only signing in with the provider is not connected
                connected = linkResult == OidcLinkResult.Linked;
                if (!connected)
                    Warning(_translationService.GetResource("Account.Register.External.NotConnected"));
            }
            else if (pending != null)
            {
                await externalRegistrationContext.Clear();
            }

            var customerAttributes = await _mediator.Send(new GetParseCustomAttributes
                { SelectedAttributes = model.SelectedAttributes });

            var newsletterActivationSent = await _mediator.Send(new CustomerRegisteredCommand {
                Host = _contextAccessor.StoreContext.CurrentHost,
                Language = _contextAccessor.WorkContext.WorkingLanguage,
                Customer = _contextAccessor.WorkContext.CurrentCustomer,
                CustomerAttributes = customerAttributes,
                Model = model,
                Store = _contextAccessor.StoreContext.CurrentStore
            });
            //the subscription waits for the confirmation from that e-mail
            if (newsletterActivationSent)
                Success(_translationService.GetResource("Newsletter.SubscribeEmailSent"));

            //login customer now
            if (isApproved)
                await _authenticationService.SignIn(_contextAccessor.WorkContext.CurrentCustomer, true);

            //raise event       
            await _mediator.Publish(new CustomerRegisteredEvent(_contextAccessor.WorkContext.CurrentCustomer,
                _contextAccessor.WorkContext.WorkingLanguage));

            IActionResult result;
            switch (registrationType)
            {
                case UserRegistrationType.EmailValidation:
                {
                    //email validation message
                    await _customerService.UpdateUserField(_contextAccessor.WorkContext.CurrentCustomer,
                        SystemCustomerFieldNames.AccountActivationToken, Guid.NewGuid().ToString());
                    await _customerMessageProviderService.SendCustomerEmailValidationMessage(
                        _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore,
                        _contextAccessor.WorkContext.WorkingLanguage.Id,
                        host: _contextAccessor.StoreContext.CurrentHost);

                    //result
                    result = RedirectToRoute("RegisterResult",
                        new { resultId = (int)UserRegistrationType.EmailValidation });
                    break;
                }
                case UserRegistrationType.AdminApproval:
                {
                    result = RedirectToRoute("RegisterResult",
                        new { resultId = (int)UserRegistrationType.AdminApproval });
                    break;
                }
                case UserRegistrationType.Standard:
                {
                    //send customer welcome message
                    await _customerMessageProviderService.SendCustomerWelcomeMessage(_contextAccessor.WorkContext.CurrentCustomer,
                        _contextAccessor.StoreContext.CurrentStore, _contextAccessor.WorkContext.WorkingLanguage.Id,
                        host: _contextAccessor.StoreContext.CurrentHost);

                    var redirectUrl = Url.RouteUrl("RegisterResult",
                                          new { resultId = (int)UserRegistrationType.Standard }, HttpContext.Request.Scheme)
                                      ?? throw new InvalidOperationException("The RegisterResult route is not registered");
                    if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                        redirectUrl = CommonExtensions.ModifyQueryString(redirectUrl, "returnurl", returnUrl);

                    result = Redirect(redirectUrl);
                    break;
                }
                default:
                {
                    result = RedirectToRoute("HomePage");
                    break;
                }
            }

            //a registration that connected the provider identity signs in once more through the provider: its session is
            //still open, so it answers without a prompt and the callback starts a session-backed cookie the provider controls
            if (connected && isApproved &&
                externalAuthenticationService.LoadAuthenticationProviderBySystemName(pending?.ProviderSystemName)
                    is IExternalSignInPathProvider signInPathProvider)
            {
                //only the Standard arm approves, and it redirects to an absolute url; the provider accepts local urls only
                var target = (result as RedirectResult)?.Url;
                //http(s) only: on Linux a path starting with "/" also parses as an absolute file:// URI, whose
                //PathAndQuery escapes the query ("?" becomes "%3F")
                if (Uri.TryCreate(target, UriKind.Absolute, out var absolute) &&
                    (absolute.Scheme == Uri.UriSchemeHttps || absolute.Scheme == Uri.UriSchemeHttp))
                    target = absolute.PathAndQuery;
                if (!Url.IsLocalUrl(target))
                    target = null;
                var path = await signInPathProvider.GetSignInPath(target);
                if (!string.IsNullOrEmpty(path))
                    return Redirect(HttpContext.Request.PathBase + path);
            }

            return result;
        }

        //If we got this far, something failed, redisplay form
        model = await _mediator.Send(new GetRegister {
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            ExcludeProperties = true,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Model = model,
            OverrideCustomCustomerAttributes = await _mediator.Send(new GetParseCustomAttributes
                { SelectedAttributes = model.SelectedAttributes })
        });

        PrepareExternalRegistration(model, pending, externalAuthenticationService);
        return View(model);
    }

    //available even when navigation is not allowed
    [PublicStore(true)]
    [HttpGet]
    public virtual async Task<IActionResult> RegisterExternalCancel(
        [FromServices] IExternalRegistrationContext externalRegistrationContext,
        [FromServices] OidcLoginConfig oidcLoginConfig)
    {
        await externalRegistrationContext.Clear();
        //in provider-only mode Register goes back to the provider, which returns to the form at once: cancel goes home
        return RedirectToRoute(oidcLoginConfig.ProviderOnly ? "HomePage" : "Register");
    }

    //available even when navigation is not allowed
    [PublicStore(true)]
    [IgnoreApi]
    [HttpGet]
    public virtual IActionResult RegisterResult(int resultId)
    {
        var resultText = "";
        switch ((UserRegistrationType)resultId)
        {
            case UserRegistrationType.Disabled:
                resultText = _translationService.GetResource("Account.Register.Result.Disabled");
                break;
            case UserRegistrationType.Standard:
                resultText = _translationService.GetResource("Account.Register.Result.Standard");
                break;
            case UserRegistrationType.AdminApproval:
                resultText = _translationService.GetResource("Account.Register.Result.AdminApproval");
                break;
            case UserRegistrationType.EmailValidation:
                resultText = _translationService.GetResource("Account.Register.Result.EmailValidation");
                break;
        }

        var model = new RegisterResultModel {
            Result = resultText
        };
        return View(model);
    }

    [HttpPost]
    //available even when navigation is not allowed
    [PublicStore(true)]
    public virtual async Task<IActionResult> CheckUsernameAvailability(string username)
    {
        var usernameAvailable = false;
        var statusText = _translationService.GetResource("Account.CheckUsernameAvailability.NotAvailable");

        if (!_customerSettings.UsernamesEnabled || string.IsNullOrWhiteSpace(username))
            return Json(new { Available = false, Text = statusText });

        if (_contextAccessor.WorkContext.CurrentCustomer is { Username: not null } &&
            _contextAccessor.WorkContext.CurrentCustomer.Username.Equals(username, StringComparison.OrdinalIgnoreCase))
        {
            statusText = _translationService.GetResource("Account.CheckUsernameAvailability.CurrentUsername");
        }
        else
        {
            var customer = await _customerService.GetCustomerByUsername(username, _contextAccessor.StoreContext.CurrentStore.Id);
            if (customer != null) return Json(new { Available = false, Text = statusText });
            statusText = _translationService.GetResource("Account.CheckUsernameAvailability.Available");
            usernameAvailable = true;
        }

        return Json(new { Available = usernameAvailable, Text = statusText });
    }

    //available even when navigation is not allowed
    [HttpGet]
    [PublicStore(true)]
    public virtual async Task<IActionResult> AccountActivation(string token, string email)
    {
        var customer = await _customerService.GetCustomerByEmail(email, _contextAccessor.StoreContext.CurrentStore.Id);
        if (customer == null)
            return RedirectToRoute("HomePage");

        var activationToken = customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.AccountActivationToken);
        if (string.IsNullOrEmpty(activationToken))
            return RedirectToRoute("HomePage");

        if (!activationToken.Equals(token, StringComparison.OrdinalIgnoreCase))
            return RedirectToRoute("HomePage");

        //activate user account
        customer.Active = true;
        customer.StoreId = _contextAccessor.StoreContext.CurrentStore.Id;
        await _customerService.UpdateActive(customer);
        await _customerService.UpdateUserField(customer, SystemCustomerFieldNames.AccountActivationToken, "");

        //send welcome message
        await _customerMessageProviderService.SendCustomerWelcomeMessage(customer, _contextAccessor.StoreContext.CurrentStore,
            _contextAccessor.WorkContext.WorkingLanguage.Id, host: _contextAccessor.StoreContext.CurrentHost);

        var model = new AccountActivationModel {
            Result = _translationService.GetResource("Account.AccountActivation.Activated")
        };
        return View(model);
    }

    #endregion

    #region My account / Info

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<ActionResult<CustomerInfoModel>> Info()
    {
        var model = await _mediator.Send(new GetInfo {
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            ExcludeProperties = false,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore
        });
        return View(model);
    }

    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<ActionResult<CustomerInfoModel>> Info(CustomerInfoModel model)
    {
        if (ModelState.IsValid)
        {
            var newsletterActivationSent = await _mediator.Send(new UpdateCustomerInfoCommand {
                Customer = _contextAccessor.WorkContext.CurrentCustomer,
                CustomerAttributes = await _mediator.Send(new GetParseCustomAttributes {
                    SelectedAttributes = model.SelectedAttributes,
                    CustomerCustomAttribute = _contextAccessor.WorkContext.CurrentCustomer.Attributes.ToList()
                }),
                Model = model,
                OriginalCustomerIfImpersonated = _contextAccessor.WorkContext.OriginalCustomerIfImpersonated,
                Store = _contextAccessor.StoreContext.CurrentStore,
                Host = _contextAccessor.StoreContext.CurrentHost,
                Language = _contextAccessor.WorkContext.WorkingLanguage
            });
            //the box stays unticked until the subscription is confirmed from that e-mail
            if (newsletterActivationSent)
                Success(_translationService.GetResource("Newsletter.SubscribeEmailSent"));
            return RedirectToRoute("CustomerInfo");
        }

        //If we got this far, something failed, redisplay form
        model = await _mediator.Send(new GetInfo {
            Model = model,
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            ExcludeProperties = true,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore,
            OverrideCustomCustomerAttributes = await _mediator.Send(new GetParseCustomAttributes {
                SelectedAttributes = model.SelectedAttributes,
                CustomerCustomAttribute = _contextAccessor.WorkContext.CurrentCustomer.Attributes.ToList()
            })
        });

        return View(model);
    }

    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> RemoveExternalAssociation(string id,
        [FromServices] IExternalAuthenticationService openAuthenticationService,
        [FromServices] OidcLoginConfig oidcLoginConfig)
    {
        //ensure it's our record
        var ear = (await openAuthenticationService.GetExternalIdentifiers(_contextAccessor.WorkContext.CurrentCustomer))
            .FirstOrDefault(x => x.Id == id);

        //the identity provider owns the OpenID Connect connection in provider-only mode
        if (ear == null || (oidcLoginConfig.ProviderOnly &&
                            ear.ProviderSystemName == OidcResourceServerDefaults.ProviderSystemName))
            return Json(new {
                redirect = Url.Action("Info")
            });

        await openAuthenticationService.DeleteExternalAuthentication(ear);

        return Json(new {
            redirect = Url.Action("Info")
        });
    }

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> Export()
    {
        if (!_customerSettings.AllowUsersToExportData)
            return Challenge();

        var model = await _mediator.Send(new GetCustomerData(_contextAccessor.WorkContext.CurrentCustomer));

        return File(model, "text/xls", "PersonalInfo.xlsx");
    }

    #endregion

    #region My account / Addresses

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<ActionResult<CustomerAddressListModel>> Addresses()
    {
        var model = await _mediator.Send(new GetAddressList {
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore
        });
        return View(model);
    }

    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> AddressDelete(string addressId)
    {
        var customer = _contextAccessor.WorkContext.CurrentCustomer;

        //find address (ensure that it belongs to the current customer)
        var address = customer.Addresses.FirstOrDefault(a => a.Id == addressId);
        if (address == null)
            return Json(new {
                redirect = Url.RouteUrl("CustomerAddresses")
            });
        customer.RemoveAddress(address);
        await _customerService.DeleteAddress(address, customer.Id);

        return Json(new {
            redirect = Url.RouteUrl("CustomerAddresses")
        });
    }

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<ActionResult<CustomerAddressEditModel>> AddressAdd()
    {
        var countries =
            await _countryService.GetAllCountries(_contextAccessor.WorkContext.WorkingLanguage.Id, _contextAccessor.StoreContext.CurrentStore.Id);
        var model = new CustomerAddressEditModel {
            Address = await _mediator.Send(new GetAddressModel {
                Language = _contextAccessor.WorkContext.WorkingLanguage,
                Store = _contextAccessor.StoreContext.CurrentStore,
                Model = null,
                Address = null,
                ExcludeProperties = false,
                PrePopulateWithCustomerFields = true,
                Customer = _contextAccessor.WorkContext.CurrentCustomer,
                LoadCountries = () => countries
            })
        };

        return View(model);
    }

    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<ActionResult<AddressModel>> AddressAdd(CustomerAddressEditModel model,
        [FromServices] AddressSettings addressSettings)
    {
        var customer = _contextAccessor.WorkContext.CurrentCustomer;

        if (ModelState.IsValid)
        {
            var address = model.Address.ToEntity(_contextAccessor.WorkContext.CurrentCustomer, addressSettings);
            address.Attributes = await _mediator.Send(new GetParseCustomAddressAttributes
                { SelectedAttributes = model.Address.SelectedAttributes });
            customer.Addresses.Add(address);

            await _customerService.InsertAddress(address, customer.Id);

            return RedirectToRoute("CustomerAddresses");
        }

        var countries =
            await _countryService.GetAllCountries(_contextAccessor.WorkContext.WorkingLanguage.Id, _contextAccessor.StoreContext.CurrentStore.Id);
        //If we got this far, something failed, redisplay form
        model.Address = await _mediator.Send(new GetAddressModel {
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Model = model.Address,
            Address = null,
            ExcludeProperties = true,
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            LoadCountries = () => countries,
            OverrideAttributes = await _mediator.Send(new GetParseCustomAddressAttributes
                { SelectedAttributes = model.Address.SelectedAttributes })
        });

        return View(model);
    }

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<ActionResult<CustomerAddressEditModel>> AddressEdit(string addressId)
    {
        var customer = _contextAccessor.WorkContext.CurrentCustomer;
        //find address (ensure that it belongs to the current customer)
        var address = customer.Addresses.FirstOrDefault(a => a.Id == addressId);
        if (address == null)
            //address is not found
            return RedirectToRoute("CustomerAddresses");

        var countries =
            await _countryService.GetAllCountries(_contextAccessor.WorkContext.WorkingLanguage.Id, _contextAccessor.StoreContext.CurrentStore.Id);
        var model = new CustomerAddressEditModel();
        model.Address = await _mediator.Send(new GetAddressModel {
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Model = model.Address,
            Address = address,
            ExcludeProperties = false,
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            LoadCountries = () => countries
        });

        return View(model);
    }

    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<ActionResult<CustomerAddressEditModel>> AddressEdit(CustomerAddressEditModel model,
        [FromServices] AddressSettings addressSettings)
    {
        var customer = _contextAccessor.WorkContext.CurrentCustomer;
        //find address (ensure that it belongs to the current customer)
        var address = customer.Addresses.FirstOrDefault(a => a.Id == model.Address.Id);
        if (address == null)
            //address is not found
            return RedirectToRoute("CustomerAddresses");

        if (ModelState.IsValid)
        {
            address = model.Address.ToEntity(address, _contextAccessor.WorkContext.CurrentCustomer, addressSettings);
            address.Attributes = await _mediator.Send(new GetParseCustomAddressAttributes
                { SelectedAttributes = model.Address.SelectedAttributes });
            await _customerService.UpdateAddress(address, customer.Id);

            if (customer.BillingAddress?.Id == address.Id)
                await _customerService.UpdateBillingAddress(address, customer.Id);
            if (customer.ShippingAddress?.Id == address.Id)
            {
                await _customerService.UpdateShippingAddress(address, customer.Id);
                //the shipping method and its rate were chosen for the address as it was
                await _customerService.ResetCheckoutData(customer, _contextAccessor.StoreContext.CurrentStore.Id,
                    clearLoyaltyPoints: false, clearPayment: false);
            }

            return RedirectToRoute("CustomerAddresses");
        }

        var countries =
            await _countryService.GetAllCountries(_contextAccessor.WorkContext.WorkingLanguage.Id, _contextAccessor.StoreContext.CurrentStore.Id);
        //If we got this far, something failed, redisplay form
        model.Address = await _mediator.Send(new GetAddressModel {
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Model = model.Address,
            Address = address,
            ExcludeProperties = true,
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            LoadCountries = () => countries,
            OverrideAttributes = await _mediator.Send(new GetParseCustomAddressAttributes
                { SelectedAttributes = model.Address.SelectedAttributes })
        });

        return View(model);
    }

    #endregion

    #region My account / Downloadable products

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> DownloadableProducts()
    {
        if (_customerSettings.HideDownloadableProductsTab)
            return RedirectToRoute("CustomerInfo");

        var model = await _mediator.Send(new GetDownloadableProducts {
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Store = _contextAccessor.StoreContext.CurrentStore,
            Language = _contextAccessor.WorkContext.WorkingLanguage
        });
        return View(model);
    }

    [HttpGet]
    public virtual async Task<IActionResult> UserAgreement(Guid orderItemId)
    {
        var model = await _mediator.Send(new GetUserAgreement { OrderItemId = orderItemId });
        return model == null ? RedirectToRoute("HomePage") : View(model);
    }

    #endregion

    #region My account / Change password

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> ChangePassword([FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (oidcLoginConfig.ProviderOnly)
            return RedirectToRoute("CustomerInfo");

        var model = new ChangePasswordModel {
            PasswordIsExpired = await _mediator.Send(new GetPasswordIsExpiredQuery
                { Customer = _contextAccessor.WorkContext.CurrentCustomer })
        };

        return View(model);
    }

    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> ChangePassword(ChangePasswordModel model,
        [FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (oidcLoginConfig.ProviderOnly)
            return RedirectToRoute("CustomerInfo");

        if (!ModelState.IsValid) return View(model);

        //the validator requires the new password
        ArgumentException.ThrowIfNullOrEmpty(model.NewPassword);
        await _customerManagerService.ChangePassword(_contextAccessor.WorkContext.CurrentCustomer,
            _customerSettings.DefaultPasswordFormat, model.NewPassword);
        var customer = await _customerService.GetCustomerById(_contextAccessor.WorkContext.CurrentCustomer.Id)
                       ?? _contextAccessor.WorkContext.CurrentCustomer;

        //sign in
        await _authenticationService.SignIn(customer, true);

        model.Result = _translationService.GetResource("Account.ChangePassword.Success");
        return View(model);
    }

    #endregion

    #region My account / Delete account

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual IActionResult DeleteAccount([FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (!_customerSettings.AllowUsersToDeleteAccount)
            return RedirectToRoute("CustomerInfo");

        var model = new DeleteAccountModel { PasswordRequired = !oidcLoginConfig.ProviderOnly };

        return View(model);
    }

    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> DeleteAccount(DeleteAccountModel model,
        [FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (!_customerSettings.AllowUsersToDeleteAccount)
            return RedirectToRoute("CustomerInfo");

        //the password field is not offered (nor required) in provider-only mode
        model.PasswordRequired = !oidcLoginConfig.ProviderOnly;
        if (!ModelState.IsValid) return View(model);

        //delete account 
        await _mediator.Send(new DeleteAccountCommand {
            Host = _contextAccessor.StoreContext.CurrentHost,
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Store = _contextAccessor.StoreContext.CurrentStore,
            IpAddress = HttpContext.Connection?.RemoteIpAddress?.ToString()
        });

        //standard logout 
        await _authenticationService.SignOut();

        //Show success full message 
        Success(_translationService.GetResource("Account.Delete.Success"));

        return RedirectToRoute("HomePage");
    }

    #endregion

    #region My account / TwoFactorAuth

    [IgnoreApi]
    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public async Task<IActionResult> EnableTwoFactorAuthenticator([FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (oidcLoginConfig.ProviderOnly || !_customerSettings.TwoFactorAuthenticationEnabled)
            return RedirectToRoute("CustomerInfo");

        if (_contextAccessor.WorkContext.CurrentCustomer.GetUserFieldFromEntity<bool>(SystemCustomerFieldNames.TwoFactorEnabled))
            return RedirectToRoute("CustomerInfo");

        var model = await _mediator.Send(new GetTwoFactorAuthentication {
            Host = _contextAccessor.StoreContext.CurrentHost,
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore
        });
        return View(model);
    }

    [IgnoreApi]
    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public async Task<IActionResult> EnableTwoFactorAuthenticator(
        CustomerInfoModel.TwoFactorAuthenticationModel model,
        [FromServices] ITwoFactorAuthenticationService twoFactorAuthenticationService,
        [FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (oidcLoginConfig.ProviderOnly || !_customerSettings.TwoFactorAuthenticationEnabled)
            return RedirectToRoute("CustomerInfo");

        if (_contextAccessor.WorkContext.CurrentCustomer.GetUserFieldFromEntity<bool>(SystemCustomerFieldNames.TwoFactorEnabled))
            return RedirectToRoute("CustomerInfo");

        if (string.IsNullOrEmpty(model.Code))
        {
            ModelState.AddModelError("",
                _translationService.GetResource("Account.TwoFactorAuth.SecurityCodeIsRequired"));
        }
        else
        {
            if (await twoFactorAuthenticationService.AuthenticateTwoFactor(model.SecretKey, model.Code,
                    _contextAccessor.WorkContext.CurrentCustomer, _customerSettings.TwoFactorAuthenticationType))
            {
                await _customerService.UpdateUserField(_contextAccessor.WorkContext.CurrentCustomer,
                    SystemCustomerFieldNames.TwoFactorEnabled, true);
                await _customerService.UpdateUserField(_contextAccessor.WorkContext.CurrentCustomer,
                    SystemCustomerFieldNames.TwoFactorSecretKey, model.SecretKey);

                Success(_translationService.GetResource("Account.TwoFactorAuth.Enabled"));

                return RedirectToRoute("CustomerInfo");
            }

            ModelState.AddModelError("",
                _translationService.GetResource("Account.TwoFactorAuth.WrongSecurityCode"));
        }

        return View(model);
    }

    [IgnoreApi]
    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public async Task<IActionResult> DisableTwoFactorAuthenticator([FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (oidcLoginConfig.ProviderOnly || !_customerSettings.TwoFactorAuthenticationEnabled)
            return RedirectToRoute("CustomerInfo");

        if (!_contextAccessor.WorkContext.CurrentCustomer.GetUserFieldFromEntity<bool>(SystemCustomerFieldNames.TwoFactorEnabled))
            return RedirectToRoute("CustomerInfo");

        _ = await _mediator.Send(new GetTwoFactorAuthentication {
            Host = _contextAccessor.StoreContext.CurrentHost,
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Language = _contextAccessor.WorkContext.WorkingLanguage,
            Store = _contextAccessor.StoreContext.CurrentStore
        });

        var model = new CustomerInfoModel.TwoFactorAuthorizationModel {
            TwoFactorAuthenticationType = _customerSettings.TwoFactorAuthenticationType
        };
        return View(model);
    }

    [IgnoreApi]
    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public async Task<IActionResult> DisableTwoFactorAuthenticator(
        CustomerInfoModel.TwoFactorAuthorizationModel model,
        [FromServices] ITwoFactorAuthenticationService twoFactorAuthenticationService,
        [FromServices] OidcLoginConfig oidcLoginConfig)
    {
        if (oidcLoginConfig.ProviderOnly || !_customerSettings.TwoFactorAuthenticationEnabled)
            return RedirectToRoute("CustomerInfo");

        if (!_contextAccessor.WorkContext.CurrentCustomer.GetUserFieldFromEntity<bool>(SystemCustomerFieldNames.TwoFactorEnabled))
            return RedirectToRoute("CustomerInfo");

        if (string.IsNullOrEmpty(model.Code))
        {
            ModelState.AddModelError("",
                _translationService.GetResource("Account.TwoFactorAuth.SecurityCodeIsRequired"));
        }
        else
        {
            var secretKey =
                _contextAccessor.WorkContext.CurrentCustomer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames
                    .TwoFactorSecretKey);
            if (await twoFactorAuthenticationService.AuthenticateTwoFactor(secretKey, model.Code,
                    _contextAccessor.WorkContext.CurrentCustomer, _customerSettings.TwoFactorAuthenticationType))
            {
                await _customerService.UpdateUserField(_contextAccessor.WorkContext.CurrentCustomer,
                    SystemCustomerFieldNames.TwoFactorEnabled, false);
                await _customerService.UpdateUserField<string>(_contextAccessor.WorkContext.CurrentCustomer,
                    SystemCustomerFieldNames.TwoFactorSecretKey, null);

                Success(_translationService.GetResource("Account.TwoFactorAuth.Disabled"));

                return RedirectToRoute("CustomerInfo");
            }

            ModelState.AddModelError("",
                _translationService.GetResource("Account.TwoFactorAuth.WrongSecurityCode"));
        }

        return View(model);
    }

    #endregion

    #region My account / Sub accounts

    /// <summary>
    ///     Null when the current customer may manage sub-accounts, otherwise the result to return. Every
    ///     sub-account action goes through it, so hiding the tab switches the feature off and not only the link.
    /// </summary>
    private async Task<IActionResult?> SubAccountsDenied()
    {
        if (!await _groupService.IsOwner(_contextAccessor.WorkContext.CurrentCustomer))
            return Challenge();

        if (_customerSettings.HideSubAccountsTab)
            return RedirectToRoute("CustomerInfo");

        return null;
    }

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> SubAccounts()
    {
        var denied = await SubAccountsDenied();
        if (denied != null) return denied;

        var model = await _mediator.Send(new GetSubAccounts { Customer = _contextAccessor.WorkContext.CurrentCustomer });

        return View(model);
    }

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> SubAccountAdd()
    {
        var denied = await SubAccountsDenied();
        if (denied != null) return denied;

        var model = new SubAccountCreateModel {
            Active = true
        };
        return View(model);
    }

    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> SubAccountAdd(SubAccountCreateModel model)
    {
        var denied = await SubAccountsDenied();
        if (denied != null) return denied;

        if (!ModelState.IsValid) return View(model);

        await _mediator.Send(new SubAccountAddCommand {
            Customer = _contextAccessor.WorkContext.CurrentCustomer,
            Model = model,
            Store = _contextAccessor.StoreContext.CurrentStore
        });

        return RedirectToRoute("CustomerSubAccounts");
    }

    [HttpGet]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> SubAccountEdit(string id)
    {
        var denied = await SubAccountsDenied();
        if (denied != null) return denied;

        var model = await _mediator.Send(new GetSubAccount
            { CustomerId = id, CurrentCustomer = _contextAccessor.WorkContext.CurrentCustomer });
        if (model == null)
            return RedirectToRoute("CustomerSubAccounts");

        return View(model);
    }

    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> SubAccountEdit(SubAccountEditModel model)
    {
        var denied = await SubAccountsDenied();
        if (denied != null) return denied;

        if (!ModelState.IsValid) return View(model);

        //the handler re-checks the ownership the validator already checked and changes nothing when it fails
        _ = await _mediator.Send(new SubAccountEditCommand {
            CurrentCustomer = _contextAccessor.WorkContext.CurrentCustomer,
            EditModel = model,
            Store = _contextAccessor.StoreContext.CurrentStore
        });

        return RedirectToRoute("CustomerSubAccounts");
    }

    [HttpPost]
    [CustomerGroupAuthorize(SystemCustomerGroupNames.Registered)]
    public virtual async Task<IActionResult> SubAccountDelete(string id)
    {
        var denied = await SubAccountsDenied();
        if (denied != null) return denied;

        var result = await _mediator.Send(new SubAccountDeleteCommand {
            CurrentCustomer = _contextAccessor.WorkContext.CurrentCustomer,
            CustomerId = id
        });

        return Json(new {
            redirect = Url.RouteUrl("CustomerSubAccounts"),
            success = result.success,
            error = result.error
        });
    }

    #endregion
}