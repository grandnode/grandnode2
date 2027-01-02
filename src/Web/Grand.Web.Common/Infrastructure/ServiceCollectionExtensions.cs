using Azure.Identity;
using FluentValidation;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Data;
using Grand.Domain.Configuration;
using Grand.Infrastructure.Security;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Plugins;
using Grand.Infrastructure.TypeSearch;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Security.Authentication;
using Grand.Web.Common.Security.Oidc;
using Grand.Web.Common.View;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.WebEncoders;
using Grand.Web.Common.Infrastructure.HealthChecks;
using StackExchange.Redis;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace Grand.Web.Common.Infrastructure;

/// <summary>
///     Represents extensions of IServiceCollection
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Adds services required for anti-forgery support
    /// </summary>
    /// <param name="services">Collection of service descriptors</param>
    /// <param name="config">Security config</param>
    public static void AddAntiForgery(this IServiceCollection services, SecurityConfig config)
    {
        //override cookie name
        services.AddAntiforgery(options =>
        {
            options.Cookie = new CookieBuilder {
                Name = $"{config.CookiePrefix}Antiforgery"
            };
            options.HeaderName = "X-CSRF-TOKEN";
            if (DataSettingsManager.DatabaseIsInstalled())
                //whether to allow the use of anti-forgery cookies from SSL protected page on the other store pages which are not
                options.Cookie.SecurePolicy = config.CookieSecurePolicyAlways
                    ? CookieSecurePolicy.Always
                    : CookieSecurePolicy.SameAsRequest;
        });
    }

    /// <summary>
    ///     Adds services required for application session state
    /// </summary>
    /// <param name="services">Collection of service descriptors</param>
    /// <param name="config">Security config</param>
    public static void AddHttpSession(this IServiceCollection services, SecurityConfig config)
    {
        services.AddSession(options =>
        {
            options.Cookie = new CookieBuilder {
                Name = $"{config.CookiePrefix}Session",
                HttpOnly = true
            };
            if (DataSettingsManager.DatabaseIsInstalled())
                options.Cookie.SecurePolicy = config.CookieSecurePolicyAlways
                    ? CookieSecurePolicy.Always
                    : CookieSecurePolicy.SameAsRequest;
        });
    }

    /// <summary>
    ///     Adds services required for themes support
    /// </summary>
    /// <param name="services">Collection of service descriptors</param>
    public static void AddThemes(this IServiceCollection services)
    {
        if (!DataSettingsManager.DatabaseIsInstalled())
            return;

        //themes support
        services.Configure<RazorViewEngineOptions>(options =>
        {
            options.ViewLocationExpanders.Add(new ViewLocationExpander());
        });
    }

    /// <summary>
    ///     Adds data protection services
    /// </summary>
    public static void AddGrandDataProtection(this IServiceCollection services, IConfiguration configuration)
    {
        var redisConfig = new RedisConfig();
        configuration.GetSection("Redis").Bind(redisConfig);

        var azureConfig = new AzureConfig();
        configuration.GetSection("Azure").Bind(azureConfig);

        if (redisConfig.PersistKeysToRedis)
        {
            //AbortOnConnectFail=false lets the multiplexer keep retrying in the background
            //instead of crashing the instance when Redis is temporarily unavailable at startup
            var options = ConfigurationOptions.Parse(redisConfig.PersistKeysToRedisUrl ??
                throw new InvalidOperationException("Redis:PersistKeysToRedisUrl is not set"));
            options.AbortOnConnectFail = false;
            services.AddDataProtection(opt => opt.ApplicationDiscriminator = "grandnode")
                .PersistKeysToStackExchangeRedis(ConnectionMultiplexer.Connect(options));
        }
        else if (azureConfig.PersistKeysToAzureKeyVault || azureConfig.PersistKeysToAzureBlobStorage)
        {
            if (azureConfig.PersistKeysToAzureKeyVault)
                services.AddDataProtection()
                    // This blob must already exist before the application is run
                    .PersistKeysToAzureBlobStorage(azureConfig.PersistKeysAzureBlobStorageConnectionString,
                        azureConfig.DataProtectionContainerName, azureConfig.DataProtectionBlobName)
                    .ProtectKeysWithAzureKeyVault(new Uri(azureConfig.KeyIdentifier ??
                            throw new InvalidOperationException("Azure:KeyIdentifier is not set")),
                        new DefaultAzureCredential());
            else
                services.AddDataProtection()
                    .PersistKeysToAzureBlobStorage(azureConfig.PersistKeysAzureBlobStorageConnectionString,
                        azureConfig.DataProtectionContainerName, azureConfig.DataProtectionBlobName);
        }
        else
        {
            var securityConfig = new SecurityConfig();
            configuration.GetSection("Security").Bind(securityConfig);
            var defaultKeyPath = Path.Combine(AppContext.BaseDirectory, "App_Data", "DataProtectionKeys");
            var keyPersistenceLocation = string.IsNullOrEmpty(securityConfig.KeyPersistenceLocation)
                ? defaultKeyPath
                : securityConfig.KeyPersistenceLocation;
            var dataProtectionKeysFolder = new DirectoryInfo(keyPersistenceLocation);
            //configure the data protection system to persist keys to the specified directory
            services.AddDataProtection().PersistKeysToFileSystem(dataProtectionKeysFolder);
        }
    }

    /// <summary>
    ///     Adds authentication service
    /// </summary>
    /// <param name="services">Collection of service descriptors</param>
    /// <param name="configuration">Configuration</param>
    public static void AddGrandAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var securityConfig = new SecurityConfig();
        configuration.GetSection("Security").Bind(securityConfig);

        //set default authentication schemes
        var authenticationBuilder = services.AddAuthentication(options =>
        {
            options.DefaultScheme = GrandCookieAuthenticationDefaults.AuthenticationScheme;
            options.DefaultSignInScheme = GrandCookieAuthenticationDefaults.ExternalAuthenticationScheme;
        });

        //add main cookie authentication
        authenticationBuilder.AddCookie(GrandCookieAuthenticationDefaults.AuthenticationScheme, options =>
        {
            options.Cookie.Name =
                securityConfig.CookiePrefix + GrandCookieAuthenticationDefaults.AuthenticationScheme;
            options.Cookie.HttpOnly = true;
            options.LoginPath = GrandCookieAuthenticationDefaults.LoginPath;
            options.AccessDeniedPath = GrandCookieAuthenticationDefaults.AccessDeniedPath;

            options.Cookie.SecurePolicy = securityConfig.CookieSecurePolicyAlways
                ? CookieSecurePolicy.Always
                : CookieSecurePolicy.SameAsRequest;
            options.Cookie.SameSite = securityConfig.CookieSameSite;
        });

        //add external authentication
        authenticationBuilder.AddCookie(GrandCookieAuthenticationDefaults.ExternalAuthenticationScheme, options =>
        {
            options.Cookie.Name = securityConfig.CookiePrefix +
                                  GrandCookieAuthenticationDefaults.ExternalAuthenticationScheme;
            options.Cookie.HttpOnly = true;
            options.LoginPath = GrandCookieAuthenticationDefaults.LoginPath;
            options.AccessDeniedPath = GrandCookieAuthenticationDefaults.AccessDeniedPath;
            options.Cookie.SecurePolicy = securityConfig.CookieSecurePolicyAlways
                ? CookieSecurePolicy.Always
                : CookieSecurePolicy.SameAsRequest;
            options.Cookie.SameSite = securityConfig.CookieSameSiteExternalAuth;
        });

        //OAuth 2.1 resource server: access tokens of an external OpenID Connect provider on protected resources
        var oidcConfig = new OidcResourceServerConfig();
        configuration.GetSection("OidcResourceServer").Bind(oidcConfig);
        authenticationBuilder.AddOidcResourceServer(oidcConfig);

        //register external authentication plugins now
        var typeSearcher = new TypeSearcher();
        var externalAuthConfigurations = typeSearcher.ClassesOfType<IAuthenticationBuilder>();
        var externalAuthInstances = externalAuthConfigurations
            .Where(PluginExtensions.OnlyInstalledPlugins)
            .Select(x => Activator.CreateInstance(x))
            .OfType<IAuthenticationBuilder>()
            .OrderBy(x => x.Priority);

        //add new Authentication
        foreach (var instance in externalAuthInstances)
            instance?.AddAuthentication(authenticationBuilder, configuration);
    }

    /// <summary>
    ///     Add and configure MVC for the application
    /// </summary>
    /// <param name="services">Collection of service descriptors</param>
    /// <param name="configuration">Configuration</param>
    /// <returns>A builder for configuring MVC services</returns>
    public static IMvcBuilder AddGrandMvc(this IServiceCollection services, IConfiguration configuration)
    {
        //add basic MVC feature
        var mvcBuilder = services.AddControllersWithViews().AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.PropertyNamingPolicy = null;
            options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
        });

        mvcBuilder.AddMvcOptions(options =>
        {
            options.Conventions.Add(new SharedViewFolderControllerNameConvention());
            //records staff writes of panel, API and SCIM requests in the audit trail
            options.Filters.Add<AuditScopeFilter>();
        });

        //add view localization
        mvcBuilder.AddViewLocalization();

        if (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Development")
            mvcBuilder.AddRazorRuntimeCompilation();

        var securityConfig = new SecurityConfig();
        configuration.GetSection("Security").Bind(securityConfig);

        if (securityConfig.UseHsts)
            services.AddHsts(options =>
            {
                options.Preload = true;
                options.IncludeSubDomains = true;
            });

        if (securityConfig.UseHttpsRedirection)
            services.AddHttpsRedirection(options =>
            {
                options.RedirectStatusCode = securityConfig.HttpsRedirectionRedirect;
                options.HttpsPort = securityConfig.HttpsRedirectionHttpsPort;
            });

        var appConfig = new AppConfig();
        configuration.GetSection("Application").Bind(appConfig);

        //use session-based temp data provider
        if (appConfig.UseSessionStateTempDataProvider) mvcBuilder.AddSessionStateTempDataProvider();

        //the cookie-based temp data provider follows the same Secure rule as the session cookie
        services.Configure<CookieTempDataProviderOptions>(options =>
            options.Cookie.SecurePolicy = securityConfig.CookieSecurePolicyAlways
                ? CookieSecurePolicy.Always
                : CookieSecurePolicy.SameAsRequest);

        //Add fluentValidation
        var typeSearcher = new TypeSearcher();
        var assemblies = typeSearcher.GetAssemblies();
        services.AddValidatorsFromAssemblies(assemblies);

        //register controllers as services, it'll allow to override them
        mvcBuilder.AddControllersAsServices();

        return mvcBuilder;
    }

    public static void AddSettings(this IServiceCollection services)
    {
        var typeSearcher = new TypeSearcher();
        var settings = typeSearcher.ClassesOfType<ISettings>();
        var instances = settings.Select(x => Activator.CreateInstance(x)).OfType<ISettings>();
        foreach (var item in instances)
            services.AddScoped(item.GetType(), x =>
            {
                var type = item.GetType();
                var storeId = "";
                var settingService = x.GetRequiredService<ISettingService>();
                var contextAccessor = x.GetRequiredService<IContextAccessor>();
                //settings are also resolved outside a request, where no store context is set
                if (contextAccessor.CurrentStoreContext is { } storeContext)
                    storeId = storeContext.CurrentStore.Id;

                return settingService.LoadSetting(type, storeId);
            });
    }

    public static void AddGrandHealthChecks(this IServiceCollection services)
    {
        var hcBuilder = services.AddHealthChecks();
        //every check registered here must carry a "live" or "ready" tag - /health/live and
        //  /health/ready each filter by tag, so an untagged check would silently run on neither
        //liveness: process can respond to a request - never touches an external dependency
        hcBuilder.AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"]);
        //readiness: application finished starting and is configured. Intentionally does not probe
        //MongoDB or Redis - readiness here covers only the application process itself. Dependency
        //probing (DB/Redis ping) is a deliberate future extension, not an oversight.
        hcBuilder.AddCheck<StartupHealthCheck>("startup", tags: ["ready"]);
    }

    /// <summary>
    ///     Adds services for WebEncoderOptions
    /// </summary>
    /// <param name="services">Collection of service descriptors</param>
    public static void AddWebEncoder(this IServiceCollection services)
    {
        if (!DataSettingsManager.DatabaseIsInstalled())
            return;

        services.Configure<WebEncoderOptions>(options =>
        {
            options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All);
        });
    }

}