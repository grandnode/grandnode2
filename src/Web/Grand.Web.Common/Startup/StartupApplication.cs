using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Interfaces.System.Admin;
using Grand.Business.Storage.Services;
using Grand.Data;
using Grand.Infrastructure;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Message;
using Grand.Infrastructure.Caching.Redis;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Validators;
using Grand.SharedKernel.Captcha;
using Grand.SharedKernel.Extensions;
using Grand.Web.Common.Audit;
using Grand.Web.Common.Helpers;
using Grand.Web.Common.Infrastructure;
using Grand.Web.Common.Localization;
using Grand.Web.Common.Menu;
using Grand.Web.Common.Middleware;
using Grand.Web.Common.Page;
using Grand.Web.Common.RequestCustomerResolvers;
using Grand.Web.Common.Routing;
using Grand.Web.Common.Security.Authentication;
using Grand.Web.Common.Security.Authorization;
using Grand.Web.Common.Security.Captcha;
using Grand.Web.Common.TagHelpers;
using Grand.Web.Common.Themes;
using Grand.Web.Common.Validators;
using Grand.Web.Common.View;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using StackExchange.Redis;

namespace Grand.Web.Common.Startup;

/// <summary>
///     Startup application
/// </summary>
public class StartupApplication : IStartupApplication
{
    /// <summary>
    ///     Register services and interfaces
    /// </summary>
    /// <param name="services">Service Collection</param>
    /// <param name="configuration">Config</param>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        RegisterCache(services, configuration);

        RegisterContextService(services);

        RegisterFramework(services);

        RegisterMediaFileStore(services, configuration);
    }

    public void Configure(WebApplication application, IWebHostEnvironment webHostEnvironment)
    {
    }

    public int Priority => 0;
    public bool BeforeConfigure => false;

    private static void RegisterCache(IServiceCollection serviceCollection, IConfiguration configuration)
    {
        var config = new RedisConfig();
        configuration.GetSection("Redis").Bind(config);

        if (config.RedisPubSubEnabled)
        {
            //AbortOnConnectFail=false lets the multiplexer keep retrying in the background
            //instead of crashing the instance when Redis is temporarily unavailable at startup
            var options = ConfigurationOptions.Parse(config.RedisPubSubConnectionString ??
                throw new InvalidOperationException("Redis:RedisPubSubConnectionString is not set"));
            options.AbortOnConnectFail = false;
            var redis = ConnectionMultiplexer.Connect(options);
            serviceCollection.AddSingleton<IConnectionMultiplexer>(redis);
            //single instance exposed both as the message bus and as a hosted service that
            //owns the subscription lifecycle (start/stop) instead of the constructor
            serviceCollection.AddSingleton<RedisMessageBus>();
            serviceCollection.AddSingleton<IMessageBus>(sp => sp.GetRequiredService<RedisMessageBus>());
            serviceCollection.AddHostedService(sp => sp.GetRequiredService<RedisMessageBus>());
            serviceCollection.AddSingleton<ICacheBase>(sp =>
                ActivatorUtilities.CreateInstance<RedisMessageCacheManager>(sp, CreateMemoryCache(sp)));
            return;
        }

        serviceCollection.AddSingleton<ICacheBase>(sp =>
            ActivatorUtilities.CreateInstance<MemoryCacheBase>(sp, CreateMemoryCache(sp)));
    }

    private static IMemoryCache CreateMemoryCache(IServiceProvider serviceProvider)
    {
        return MemoryCacheBase.CreateMemoryCache(serviceProvider.GetRequiredService<CacheConfig>());
    }

    private static void RegisterContextService(IServiceCollection serviceCollection)
    {
        //work context
        serviceCollection.AddSingleton<IContextAccessor, ContextAccessor>();
        serviceCollection.AddScoped<IWorkContextSetter, WorkContextSetter>();
        serviceCollection.AddRequestCustomerResolvers();
        serviceCollection.AddScoped<IStoreContextSetter, StoreContextSetter>();
        //a schedule task's claimed run, for the background loop and "Run now" in the admin panel
        serviceCollection.AddSingleton<ScheduleTaskRunner>();
        serviceCollection.AddScoped<IAdminStoreService, AdminStoreService>();
        //View factory
        serviceCollection.AddScoped<IViewFactory, ViewFactory>();

        //Default view area
        serviceCollection.AddScoped<IAreaViewFactory, DefaultAreaViewFactory>();

        //Theme context factory
        serviceCollection.AddScoped<IThemeContextFactory, ThemeContextFactory>();

        //Default theme context
        serviceCollection.AddScoped<IThemeContext, ThemeContext>();

        //Default theme view
        serviceCollection.AddScoped<IThemeView, DefaultThemeView>();
        
        //Admin site map service
        serviceCollection.AddScoped<IAdminSiteMapService, AdminSiteMapService>();        
    }


    private static void RegisterFramework(IServiceCollection serviceCollection)
    {
        serviceCollection.AddScoped<IPageHeadBuilder, PageHeadBuilder>();

        serviceCollection.AddScoped<SlugRouteTransformer>();

        serviceCollection.AddScoped<IResourceManager, ResourceManager>();

        serviceCollection.AddScoped<IValidatorFactory, ValidatorFactory>();

        serviceCollection.AddScoped<IRequestTranslationService, RequestTranslationService>();
        serviceCollection.AddScoped<IRequestPermissionService, RequestPermissionService>();
        serviceCollection.AddScoped<IStoreAccessService, StoreAccessService>();
        serviceCollection.AddScoped<IAuditEventRecorder, AuditEventRecorder>();
        serviceCollection.AddScoped<IGrandAuthenticationService, CookieAuthenticationService>();
        serviceCollection.AddScoped<IExternalSignInService, ExternalSignInService>();
        serviceCollection.AddScoped<ICookieOptionsFactory, CookieOptionsFactory>();
        serviceCollection.AddScoped<IApiAuthenticationService, ApiAuthenticationService>();
        serviceCollection.AddScoped<IEnumTranslationService, EnumTranslationService>();
        serviceCollection.AddScoped<IMimeMappingService, MimeMappingService>(_ =>
        {
            var provider = new FileExtensionContentTypeProvider();
            return new MimeMappingService(provider);
        });
        if (DataSettingsManager.DatabaseIsInstalled())
        {
            serviceCollection.AddScoped<LocService>();
        }
        else
        {
            serviceCollection.AddScoped<LocService>(sp =>
                new LocService(sp.GetRequiredService<IStringLocalizerFactory>()));
        }

        //powered by
        serviceCollection.AddSingleton<IPoweredByMiddlewareOptions, PoweredByMiddlewareOptions>();

        //bound every outbound call: the 100 s framework default holds a request far too long;
        //a client registration can still set its own timeout, which runs after these defaults
        serviceCollection.ConfigureHttpClientDefaults(builder =>
            builder.ConfigureHttpClient(client => client.Timeout = TimeSpan.FromSeconds(30)));

        //request reCAPTCHA service
        serviceCollection.AddHttpClient<IGoogleReCaptchaValidator, GoogleReCaptchaValidator>(client =>
            client.Timeout = TimeSpan.FromSeconds(10));
    }

    private static void RegisterMediaFileStore(IServiceCollection serviceCollection, IConfiguration configuration)
    {
        //the media folders sit under the web root, which only the web host knows
        serviceCollection.AddScoped<IMediaFileStore>(serviceProvider =>
        {
            var webHostEnvironment = serviceProvider.GetRequiredService<IWebHostEnvironment>();
            var appConfig = serviceProvider.GetRequiredService<AppConfig>();
            var fileStore = MediaFileStoreFactory.Create(webHostEnvironment.WebRootPath,
                appConfig.GetMediaRootPath(webHostEnvironment.ContentRootPath),
                configuration[CommonPath.DirectoryParam]);
            return new DefaultMediaFileStore(fileStore);
        });
    }
}