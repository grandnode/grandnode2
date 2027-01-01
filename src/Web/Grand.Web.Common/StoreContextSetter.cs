using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Domain.Common;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Web.Common.Extensions;
using Microsoft.AspNetCore.Http;

namespace Grand.Web.Common;

public class StoreContextSetter : IStoreContextSetter
{
    private readonly IStoreService _storeService;
    private readonly ISettingService _settingService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public StoreContextSetter(IStoreService storeService, ISettingService settingService, IHttpContextAccessor httpContextAccessor)
    {
        _storeService = storeService;
        _settingService = settingService;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task<IStoreContext> InitializeStoreContext(string? storeId = null)
    {
        var store = await CurrentStore(storeId);

        //the settings injected for this store are resolved by the container, which cannot wait for a query,
        //so they are read here; the work context setter is the first to resolve them
        await _settingService.LoadStoreSettings(store.Id);

        var storeContext = new CurrentStoreContext {
            CurrentStore = store,
            CurrentHost = CurrentHost(store)
        };

        return storeContext;
    }
    protected async Task<Store> CurrentStore(string? id = null)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        // Attempt to load store by provided id
        if (!string.IsNullOrEmpty(id))
        {
            var storeById = await _storeService.GetStoreById(id);
            if (storeById != null)
                return storeById;
        }

        var storeOfHost = await StoreOfHost(httpContext?.Request.Host.Host);

        // Attempt to load store by cookie value, when the store serving the host lets the visitor select a store
        var storeCookie = httpContext?.GetStoreCookie();
        if (!string.IsNullOrEmpty(storeCookie) && storeCookie != storeOfHost.Id &&
            (await _settingService.LoadSetting<CommonSettings>(storeOfHost.Id)).AllowToSelectStore)
        {
            var storeByCookie = await _storeService.GetStoreById(storeCookie);
            if (storeByCookie != null)
                return storeByCookie;
        }

        return storeOfHost;
    }

    /// <summary>
    ///     The store serving the host of the request, or the first available store when no store lists it
    /// </summary>
    private async Task<Store> StoreOfHost(string? host)
    {
        if (!string.IsNullOrEmpty(host))
        {
            var storeByHost = await _storeService.GetStoreByHost(host);
            if (storeByHost != null)
                return storeByHost;
        }

        return (await _storeService.GetAllStores()).FirstOrDefault() ??
               throw new Exception("No store could be loaded");
    }

    /// <summary>
    ///     Gets the current domain host
    /// </summary>
    protected DomainHost CurrentHost(Store store)
    {
        //try to determine the current HOST header
        var host = _httpContextAccessor.HttpContext?.Request.GetTypedHeaders().Host.ToString();
        return store.HostValue(host) ?? new DomainHost {
            Id = int.MinValue.ToString(),
            Url = store.Url,
            HostName = "temporary-store"
        };
    }
    private sealed class CurrentStoreContext : IStoreContext
    {
        public required Store CurrentStore { get; init; }

        public required DomainHost CurrentHost { get; init; }
    }
}


