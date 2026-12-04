using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Localization;
using Grand.Domain.Stores;
using Grand.Domain.Tax;
using Grand.Domain.Vendors;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Web.Common.RequestCustomerResolvers;
using Grand.Web.Common.Security.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Web.Common;

/// <summary>
///     Represents work context for web application / current customer / store / language / currency
/// </summary>
public class WorkContextSetter : IWorkContextSetter
{
    #region Fields

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IGrandAuthenticationService _authenticationService;
    private readonly ICurrencyService _currencyService;
    private readonly ICustomerService _customerService;
    private readonly ILanguageService _languageService;
    private readonly ITranslationService _translationService;
    private readonly IStoreService _storeService;
    private readonly IAclService _aclService;
    private readonly IVendorService _vendorService;

    private readonly TaxSettings _taxSettings;
    private readonly AppConfig _config;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<WorkContextSetter> _logger;

    private Customer? _originalCustomerIfImpersonated;

    #endregion
    #region Ctor

    public WorkContextSetter(
        IHttpContextAccessor httpContextAccessor,
        IGrandAuthenticationService authenticationService,
        ICurrencyService currencyService,
        ICustomerService customerService,
        ILanguageService languageService,
        ITranslationService translationService,
        IStoreService storeService,
        IAclService aclService,
        IVendorService vendorService,
        TaxSettings taxSettings,
        AppConfig config,
        IServiceProvider serviceProvider,
        ILogger<WorkContextSetter> logger)
    {
        _httpContextAccessor = httpContextAccessor;
        _authenticationService = authenticationService;
        _currencyService = currencyService;
        _customerService = customerService;
        _languageService = languageService;
        _translationService = translationService;
        _storeService = storeService;
        _aclService = aclService;
        _vendorService = vendorService;
        _taxSettings = taxSettings;
        _config = config;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    #endregion

    #region Utilities

    /// <summary>
    ///     Get language from the requested page URL
    /// </summary>
    /// <returns>The found language</returns>
    protected virtual async Task<Language?> GetLanguageFromUrl(IList<Language> languages, Store store)
    {
        if (_httpContextAccessor.HttpContext?.Request == null)
            return await Task.FromResult<Language?>(null);

        var path = _httpContextAccessor.HttpContext.Request.Path.Value;
        if (string.IsNullOrEmpty(path))
            return await Task.FromResult<Language?>(null);

        var firstSegment = path.Split(['/'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;

        if (string.IsNullOrEmpty(firstSegment))
            return await Task.FromResult<Language?>(null);

        var language = languages.FirstOrDefault(urlLanguage =>
            urlLanguage.UniqueSeoCode.Equals(firstSegment, StringComparison.OrdinalIgnoreCase));

        if (language is not { Published: true } || !_aclService.Authorize(language, store.Id))
            return await Task.FromResult<Language?>(null);

        return language;
    }

    /// <summary>
    ///     Get language from the request
    /// </summary>
    /// <returns>The found language</returns>
    protected virtual async Task<Language?> GetLanguageFromRequest(IList<Language> languages, Store store)
    {
        if (_httpContextAccessor.HttpContext?.Request == null)
            return await Task.FromResult<Language?>(null);

        //get request culture
        var requestCulture =
            _httpContextAccessor.HttpContext.Features.Get<IRequestCultureFeature>()?.RequestCulture;
        if (requestCulture == null)
            return await Task.FromResult<Language?>(null);

        //try to get language by culture name
        var requestLanguage = languages.FirstOrDefault(language =>
            string.Equals(language.LanguageCulture, requestCulture.Culture.Name, StringComparison.OrdinalIgnoreCase));

        //check language availability
        if (requestLanguage is not { Published: true } ||
            !_aclService.Authorize(requestLanguage, store.Id))
            return await Task.FromResult<Language?>(null);

        return requestLanguage;
    }


    #endregion

    #region Properties

    public virtual async Task<IWorkContext> InitializeWorkContext(string? storeId = null)
    {
        var currentStore = await CurrentStore(storeId);
        var customer = await CurrentCustomer(currentStore);
        var vendor = await CurrentVendor(customer);
        var storeManager = await GetStoreManager(customer);
        var language = await WorkingLanguage(customer, currentStore);

        //the translations of the working language are read by GetResource, which cannot wait for a query,
        //so they are read here
        await _translationService.LoadLanguageResources(language.Id);

        return new CurrentWorkContext {
            CurrentCustomer = customer,
            CurrentVendor = vendor,
            StoreManager = storeManager,
            OriginalCustomerIfImpersonated = _originalCustomerIfImpersonated,
            WorkingLanguage = language,
            WorkingCurrency = await WorkingCurrency(customer, language, currentStore),
            TaxDisplayType = await TaxDisplayType(customer, currentStore)
        };
    }

    /// <summary>
    ///     Set the current customer by Middleware
    /// </summary>
    /// <returns></returns>
    protected async Task<Customer> CurrentCustomer(Store store)
    {
        var customer = await GetBackgroundTaskCustomer();
        if (customer != null) return customer;

        //resolved here, not injected: a scope without a request (background task) must not build them
        var resolvers = _serviceProvider.GetServices<IRequestCustomerResolver>().OrderBy(x => x.Order);
        foreach (var resolver in resolvers)
        {
            customer = await ResolveCustomer(resolver);
            if (customer == null) continue;

            //resolvers come from plugins too: a deleted or deactivated account never becomes the current customer
            if (!customer.IsSystemAccount && customer is not { Deleted: false, Active: true })
            {
                _logger.LogWarning("Request customer resolver {Resolver} returned an inactive or deleted customer {CustomerId}; the next resolver is asked",
                    resolver.GetType().FullName, customer.Id);
                continue;
            }

            //impersonation belongs to the signed-in admin only, never to a plugin's identity
            if (resolver is not CookieCustomerResolver) return customer;

            var impersonatedCustomer = await ImpersonatedCustomer(customer);
            if (impersonatedCustomer == null) return customer;

            _originalCustomerIfImpersonated = customer;
            return impersonatedCustomer;
        }

        //create guest if not exists
        return await CreateCustomerGuest(store);
    }

    private async Task<Customer?> ResolveCustomer(IRequestCustomerResolver resolver)
    {
        try
        {
            return await resolver.Resolve();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            //one failing resolver (a plugin's identity provider down) must not fail every request, admin login included
            _logger.LogError(ex, "Request customer resolver {Resolver} failed; the next resolver is asked",
                resolver.GetType().FullName);
            return null;
        }
    }

    private async Task<Customer?> GetBackgroundTaskCustomer()
    {
        if (_httpContextAccessor.HttpContext != null) return null;

        return await _customerService.GetCustomerBySystemName(SystemCustomerNames.BackgroundTask);
    }

    private async Task<Customer> CreateCustomerGuest(Store store)
    {
        //resolved here, not injected: it belongs to the request scope
        var persistence = _serviceProvider.GetService<IGuestCustomerPersistence>();

        //a browser returning the cookie of a guest that was never saved: save it now under that GUID
        var returningGuid = persistence != null ? await ReturningGuestGuid() : null;
        if (persistence != null && returningGuid.HasValue)
        {
            var promoted = await persistence.Promote(BuildGuest(store, returningGuid.Value));
            if (promoted != null) return promoted;
        }

        var customer = BuildGuest(store, Guid.NewGuid());
        if (persistence != null && IsSafeRequest())
            //saved on its first write, or by the next request that returns the cookie
            await persistence.SetTransient(customer);
        else
            customer = await _customerService.InsertGuestCustomer(customer);

        await _authenticationService.SetCustomerGuid(customer.CustomerGuid);
        return customer;
    }

    /// <summary>
    ///     The guest cookie's GUID when no customer has it; an existing customer (registered, administrator, system,
    ///     deleted) is never taken over
    /// </summary>
    private async Task<Guid?> ReturningGuestGuid()
    {
        var cookie = await _authenticationService.GetCustomerGuid();
        if (!GuestCustomerRules.TryParseCookie(cookie, out var customerGuid)) return null;

        return await _customerService.GetCustomerByGuid(customerGuid) == null ? customerGuid : null;
    }

    private bool IsSafeRequest()
    {
        var method = _httpContextAccessor.HttpContext?.Request.Method;
        return method != null && (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) ||
                                  HttpMethods.IsOptions(method));
    }

    private Customer BuildGuest(Store store, Guid customerGuid)
    {
        var userFields = new List<UserField>();

        if (!string.IsNullOrEmpty(store.DefaultCurrencyId))
            userFields.Add(new UserField {
                Key = SystemCustomerFieldNames.CurrencyId,
                Value = store.DefaultCurrencyId,
                StoreId = store.Id
            });

        if (!string.IsNullOrEmpty(store.DefaultLanguageId))
            userFields.Add(new UserField {
                Key = SystemCustomerFieldNames.LanguageId,
                Value = store.DefaultLanguageId,
                StoreId = store.Id
            });

        return new Customer {
            CustomerGuid = customerGuid,
            Active = true,
            StoreId = store.Id,
            LastActivityDateUtc = DateTime.UtcNow,
            LastIpAddress = _httpContextAccessor?.HttpContext?.Connection?.RemoteIpAddress?.ToString(),
            UserFields = userFields
        };
    }

    /// <summary>
    /// Get Impersonated customer
    /// </summary>
    protected async Task<Customer?> ImpersonatedCustomer(Customer customer)
    {
        var impersonatedCustomerId = customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.ImpersonatedCustomerId);
        if (string.IsNullOrEmpty(impersonatedCustomerId)) return null;
        var impersonatedCustomer = await _customerService.GetCustomerById(impersonatedCustomerId);
        if (impersonatedCustomer is not { Deleted: false, Active: true }) return null;
        return impersonatedCustomer;
    }


    /// <summary>
    ///     Set the current vendor (logged-in manager)
    /// </summary>
    protected async Task<Vendor?> CurrentVendor(Customer customer)
    {
        if (customer == null)
            return await Task.FromResult<Vendor?>(null);

        if (string.IsNullOrEmpty(customer.VendorId))
            return await Task.FromResult<Vendor?>(null);

        //try to get vendor
        var vendor = await _vendorService.GetVendorById(customer.VendorId);

        //check vendor availability
        if (vendor == null || vendor.Deleted || !vendor.Active)
            return await Task.FromResult<Vendor?>(null);

        //cache the found vendor
        return vendor;
    }

    /// <summary>
    ///    Get the store the customer manages (store manager)
    /// </summary>
    /// <remarks>
    ///    Read from StaffStoreId, the same field AuthorizeStoreAttribute admits the store panel by.
    ///    StoreId is only the store the customer registered in and is empty for accounts the admin creates.
    /// </remarks>
    /// <param name="customer"></param>
    /// <returns></returns>
    protected async Task<Store?> GetStoreManager(Customer customer)
    {
        if (customer == null)
            return await Task.FromResult<Store?>(null);

        if (string.IsNullOrEmpty(customer.StaffStoreId))
            return await Task.FromResult<Store?>(null);

        //try to get store
        var store = await _storeService.GetStoreById(customer.StaffStoreId);
        //check store availability
        if (store == null)  // || store.Deleted || !store.Published)
            return await Task.FromResult<Store?>(null);

        return store;
    }

    /// <summary>
    ///     Set current user working language by Middleware
    /// </summary>
    /// <param name="customer"></param>
    /// <returns></returns>
    protected async Task<Language> WorkingLanguage(Customer customer, Store store)
    {
        Language? language = null;

        var adminAreaUrl =
            _httpContextAccessor.HttpContext?.Request.Path.StartsWithSegments(new PathString("/Admin"));
        var allStoreLanguages = await _languageService.GetAllLanguages(adminAreaUrl ?? false);

        if (allStoreLanguages.Count == 1)
            return allStoreLanguages[0];

        if (_config.SeoFriendlyUrlsForLanguagesEnabled)
            language = await GetLanguageFromUrl(allStoreLanguages, store);

        //get current lang identifier
        var customerLanguageId =
            customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.LanguageId, store.Id);

        if (language == null && string.IsNullOrEmpty(customerLanguageId))
            language = await GetLanguageFromRequest(allStoreLanguages, store);

        //check customer language 
        var customerLanguage = (language ??
                                (!string.IsNullOrEmpty(customerLanguageId)
                                    ? allStoreLanguages.FirstOrDefault(lang => lang.Id == customerLanguageId)
                                    : allStoreLanguages.FirstOrDefault(lang =>
                                        //if the language for the current store not exist, then use the first
                                        lang.Id == store.DefaultLanguageId))) ??
                               allStoreLanguages.FirstOrDefault();

        return customerLanguage ?? throw new Exception("No language could be loaded");
    }


    /// <summary>
    ///     Set current user working currency by Middleware
    /// </summary>
    protected async Task<Currency> WorkingCurrency(Customer customer, Language language, Store store)
    {
        //return store currency when we're you are in admin panel
        var adminAreaUrl =
            _httpContextAccessor.HttpContext?.Request.Path.StartsWithSegments(new PathString("/Admin"));
        if (adminAreaUrl.HasValue && adminAreaUrl.Value)
        {
            var primaryStoreCurrency = await _currencyService.GetPrimaryStoreCurrency();
            if (primaryStoreCurrency != null)
            {
                return primaryStoreCurrency;
            }
        }

        var allStoreCurrencies = await _currencyService.GetAllCurrencies(storeId: store.Id);

        //no published currency is mapped to the store - fall back to the primary store currency
        //rather than failing every request for that store
        if (!allStoreCurrencies.Any())
            return await _currencyService.GetPrimaryStoreCurrency() ??
                   throw new Exception("No currency could be loaded");

        if (allStoreCurrencies.Count == 1)
            return allStoreCurrencies[0];

        var customerCurrencyId =
            customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.CurrencyId, store.Id);

        var customerCurrency = (allStoreCurrencies.FirstOrDefault(currency => currency.Id == customerCurrencyId) ??
                                (!string.IsNullOrEmpty(store.DefaultCurrencyId)
                                    ? allStoreCurrencies.FirstOrDefault(currency =>
                                        currency.Id == store.DefaultCurrencyId)
                                    : allStoreCurrencies.FirstOrDefault(currency =>
                                        currency.Id == language.DefaultCurrencyId))) ??
                               allStoreCurrencies.FirstOrDefault();


        return customerCurrency ?? throw new Exception("No currency could be loaded");
    }

    protected async Task<TaxDisplayType> TaxDisplayType(Customer customer, Store store)
    {
        TaxDisplayType taxDisplayType;

        if (_taxSettings.AllowCustomersToSelectTaxDisplayType && customer != null)
        {
            var taxDisplayTypeId =
                customer.GetUserFieldFromEntity<int>(SystemCustomerFieldNames.TaxDisplayTypeId, store.Id);
            taxDisplayType = (TaxDisplayType)taxDisplayTypeId;
        }
        else
        {
            //or get the default tax display type
            taxDisplayType = _taxSettings.TaxDisplayType;
        }

        return await Task.FromResult(taxDisplayType);
    }


    protected async Task<Store> CurrentStore(string? id = null)
    {
        var store = !string.IsNullOrEmpty(id)
            ? await _storeService.GetStoreById(id)
            : (await _storeService.GetAllStores()).FirstOrDefault();
        return store ?? throw new Exception("No store could be loaded");
    }

    private sealed class CurrentWorkContext : IWorkContext
    {
        public required Customer CurrentCustomer { get; init; }

        public Customer? OriginalCustomerIfImpersonated { get; init; }

        public Vendor? CurrentVendor { get; init; }

        public required Language WorkingLanguage { get; init; }

        public required Currency WorkingCurrency { get; init; }

        public Store? StoreManager { get; init; }

        public TaxDisplayType TaxDisplayType { get; init; }
    }

    #endregion
}