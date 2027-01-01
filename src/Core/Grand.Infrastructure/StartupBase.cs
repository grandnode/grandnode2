using Grand.Data;
using Grand.Data.LiteDb;
using Grand.Data.Mongo;
using Grand.Mapping;
using Grand.Mediator;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Extensions;
using Grand.Infrastructure.Mapper;
using Grand.Infrastructure.Modules;
using Grand.Infrastructure.Plugins;
using Grand.Infrastructure.Roslyn;
using Grand.Infrastructure.Security;
using Grand.Infrastructure.TypeConverters;
using Grand.Infrastructure.TypeSearch;
using Grand.Infrastructure.Validators;
using Grand.SharedKernel;
using Grand.SharedKernel.Extensions;
using LiteDB;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding.Binders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.FeatureManagement;
using MongoDB.Driver;

namespace Grand.Infrastructure;

/// <summary>
///     Represents startup
/// </summary>
public static class StartupBase
{
    #region Utilities

    /// <summary>
    ///     Init Database
    /// </summary>
    private static void InitDatabase(IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration[SettingsConstants.ConnectionStrings];
        var providerString = configuration[SettingsConstants.ConnectionStringsProvider];
        var providerInt = 0;
        if (!string.IsNullOrEmpty(providerString))
        {
            _ = int.TryParse(providerString, out providerInt);
        }

        if (!string.IsNullOrEmpty(connectionString))
            DataSettingsManager.Instance.LoadDataSettings(new DataSettings {
                ConnectionString = connectionString,
                DbProvider = (DbProvider)providerInt,
            });
    }

    /// <summary>
    ///     The store of the installed plugins, on the database the repositories use. The connection string is read
    ///     on every call: the installation of the application sets it while the application runs.
    /// </summary>
    private static IPluginStateStore CreatePluginStateStore(IConfiguration configuration)
    {
        var dbConfig = new DatabaseConfig();
        configuration.GetSection("Database").Bind(dbConfig);

        static string? ConnectionString() => DataSettingsManager.Instance.LoadSettings().ConnectionString;

        return dbConfig.UseLiteDb
            ? new LiteDBPluginStateStore(ConnectionString)
            : new MongoPluginStateStore(ConnectionString);
    }

    /// <summary>
    ///     Register and init AutoMapper
    /// </summary>
    /// <param name="typeSearcher">Type finder</param>
    private static void InitAutoMapper(ITypeSearcher typeSearcher)
    {
        //find mapper configurations provided by other assemblies
        var mapperConfigurations = typeSearcher.ClassesOfType<IAutoMapperProfile>();

        //create and sort instances of mapper configurations
        var instances = mapperConfigurations
            .Where(PluginExtensions.OnlyInstalledPlugins)
            .Select(mapperConfiguration => Activator.CreateInstance(mapperConfiguration))
            .OfType<IAutoMapperProfile>()
            .OrderBy(mapperConfiguration => mapperConfiguration.Order);

        //create AutoMapper configuration
        var config = new MapperConfiguration(cfg =>
        {
            foreach (var instance in instances) cfg.AddProfile((Grand.Mapping.Profile)instance);
        });

        //register automapper
        AutoMapperConfig.Init(config);
    }

    /// <summary>
    ///     Register type Converters
    /// </summary>
    /// <param name="typeSearcher"></param>
    private static void RegisterTypeConverter(ITypeSearcher typeSearcher)
    {
        //find converters provided by other assemblies
        var converters = typeSearcher.ClassesOfType<ITypeConverter>();

        //create and sort instances of typeConverter 
        var instances = converters
            .Select(converter => Activator.CreateInstance(converter))
            .OfType<ITypeConverter>()
            .OrderBy(converter => converter.Order);

        foreach (var item in instances)
            item.Register();
    }

    /// <summary>
    ///     Register type ValidatorConsumer
    /// </summary>
    /// <param name="services">Service collection</param>
    /// <param name="typeSearcher">TypeSearcher</param>
    private static void RegisterValidatorConsumer(IServiceCollection services, ITypeSearcher typeSearcher)
    {
        services.Scan(scan => scan.FromAssemblies(typeSearcher.GetAssemblies())
            .AddClasses(classes => classes.AssignableTo(typeof(IValidatorConsumer<>)))
            .AsImplementedInterfaces().WithScopedLifetime());
    }


    private static T StartupConfig<T>(this IServiceCollection services, IConfiguration configuration)
        where T : class, new()
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var config = new T();
        configuration.Bind(config);
        services.AddSingleton(config);
        return config;
    }

    /// <summary>
    ///     Register HttpContextAccessor
    /// </summary>
    /// <param name="services">Collection of service descriptors</param>
    private static void AddHttpContextAccessor(this IServiceCollection services)
    {
        services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();        
    }

    /// <summary>
    ///     Register extensions plugins/scripts
    /// </summary>
    /// <param name="mvcCoreBuilder"></param>
    /// <param name="configuration"></param>
    private static void RegisterExtensions(IMvcCoreBuilder mvcCoreBuilder, IConfiguration configuration, IWebHostEnvironment hostEnvironment)
    {
        using var startupLogging = BuildStartupLogging(mvcCoreBuilder.Services, configuration);
        var loggerFactory = startupLogging.GetRequiredService<ILoggerFactory>();

        //Load Modules
        ModuleLoader.LoadModules(mvcCoreBuilder, configuration, hostEnvironment, loggerFactory);

        //Load plugins        
        PluginManager.Load(mvcCoreBuilder, configuration, hostEnvironment, loggerFactory);

        //Load CTX scripts
        RoslynCompiler.Load(mvcCoreBuilder.PartManager, configuration, hostEnvironment);
    }

    /// <summary>
    ///     Builds the container that serves logging while modules and plugins are loaded, before the application's
    ///     own exists: every provider configured so far (console, event log, OpenTelemetry). The caller disposes it.
    /// </summary>
    internal static ServiceProvider BuildStartupLogging(IServiceCollection services, IConfiguration configuration)
    {
        IServiceCollection startupServices = new ServiceCollection();
        foreach (var descriptor in services)
            startupServices.Add(descriptor);
        //the host registers its configuration with a factory, so that the container disposes it; an instance is
        //left alone, and the application's configuration must outlive this container
        startupServices.AddSingleton(configuration);
        return startupServices.BuildServiceProvider();
    }

    /// <summary>
    ///     Adds the mediator and every request/notification handler found in the loaded assemblies
    /// </summary>
    /// <param name="services">Collection of service descriptors</param>
    /// <param name="typeSearcher"></param>
    private static void AddMediator(this IServiceCollection services, ITypeSearcher typeSearcher)
    {
        services.AddGrandMediator(typeSearcher.GetAssemblies());
    }
   
    /// <summary>
    ///     Register application
    /// </summary>
    /// <param name="services">Collection of service descriptors</param>
    /// <param name="configuration">Configuration</param>
    /// <param name="typeSearcher">Type searcher</param>
    private static IMvcCoreBuilder RegisterApplication(IServiceCollection services, IConfiguration configuration, IWebHostEnvironment hostingEnvironment, ITypeSearcher typeSearcher)
    {
        //add accessor to HttpContext
        services.AddHttpContextAccessor();

        RegisterConfigurations(services, configuration);
       
        var settingsPath = Path.Combine(hostingEnvironment.ContentRootPath, CommonPath.AppData, configuration["Directory"] ?? "", CommonPath.SettingsFile);
        DataSettingsManager.Initialize(settingsPath);
        
        var pluginPaths= Path.Combine(hostingEnvironment.ContentRootPath, CommonPath.AppData, configuration["Directory"] ?? "", CommonPath.InstalledPluginsFile);
        PluginPaths.Initialize(pluginPaths);

        InitDatabase(services, configuration);

        PluginManager.StateStore = CreatePluginStateStore(configuration);

        //resolved by SanitizeHtmlAttribute/NoHtmlAttribute via ValidationContext.GetService - no filter needed,
        //ASP.NET Core's built-in model validation already invokes DataAnnotations attributes on every bind
        services.AddSingleton<IHtmlSanitizationService, HtmlSanitizationService>();
        services.AddTransient<ValidationFilter>();
        var mvcCoreBuilder = services.AddMvcCore(options =>
        {
            options.Filters.AddService<ValidationFilter>();
            //validation rules live in FluentValidation validators - a non-nullable reference property
            //must not become an implicit [Required] just because its project has nullable enabled
            options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
            var frontConfig = new FrontendAPIConfig();
            configuration.GetSection("FrontendAPI").Bind(frontConfig);
            if (frontConfig.JsonContentType)
            {
                options.UseJsonBodyModelBinderProviderInsteadOf<DictionaryModelBinderProvider>();
                options.UseJsonBodyModelBinderProviderInsteadOf<ComplexObjectModelBinderProvider>();
            }
        });

        return mvcCoreBuilder;
    }

    private static void RegisterConfigurations(IServiceCollection services, IConfiguration configuration)
    {
        var appConfiguration = configuration["Azure:AppConfiguration"];
        if (!string.IsNullOrEmpty(appConfiguration))
            ((ConfigurationManager)configuration).AddAzureAppConfiguration(options =>
            {
                options.Connect(appConfiguration);
                var keyPrefix = configuration["Azure:AppKeyPrefix"];
                if (!string.IsNullOrEmpty(keyPrefix))
                {
                    options.Select($"{keyPrefix}:*");
                    options.TrimKeyPrefix($"{keyPrefix}:");
                }
            });

        services.StartupConfig<AppConfig>(configuration.GetSection("Application"));
        services.StartupConfig<CustomerConfig>(configuration.GetSection("Customer"));
        services.StartupConfig<PerformanceConfig>(configuration.GetSection("Performance"));
        services.StartupConfig<SecurityConfig>(configuration.GetSection("Security"));
        services.StartupConfig<ExtensionsConfig>(configuration.GetSection("Extensions"));
        services.StartupConfig<CacheConfig>(configuration.GetSection("Cache"));
        services.StartupConfig<AccessControlConfig>(configuration.GetSection("AccessControl"));
        services.StartupConfig<UrlRewriteConfig>(configuration.GetSection("UrlRewrite"));
        services.StartupConfig<RedisConfig>(configuration.GetSection("Redis"));
        services.StartupConfig<BackendAPIConfig>(configuration.GetSection("BackendAPI"));
        services.StartupConfig<FrontendAPIConfig>(configuration.GetSection("FrontendAPI"));
        services.StartupConfig<OidcResourceServerConfig>(configuration.GetSection("OidcResourceServer"));
        services.StartupConfig<OidcLoginConfig>(configuration.GetSection("OidcLogin"));
        services.StartupConfig<ScimConfig>(configuration.GetSection("Scim"));
        services.StartupConfig<AuditConfig>(configuration.GetSection("Audit"));
        services.StartupConfig<QueuedEmailConfig>(configuration.GetSection("QueuedEmail"));
        services.StartupConfig<DataRetentionConfig>(configuration.GetSection("DataRetention"));
        services.StartupConfig<DatabaseConfig>(configuration.GetSection("Database"));
        services.StartupConfig<AmazonConfig>(configuration.GetSection("Amazon"));
        services.StartupConfig<AzureConfig>(configuration.GetSection("Azure"));
    }

    #endregion

    #region Methods

    /// <summary>
    ///     Add and configure services
    /// </summary>
    /// <param name="services">Collection of service descriptors</param>
    /// <param name="configuration">Configuration root of the application</param>
    public static void ConfigureServices(IServiceCollection services, IConfiguration configuration,
        IWebHostEnvironment hostingEnvironment)
    {
        services.AddFeatureManagement();

        //find startup configurations provided by other assemblies
        var typeSearcher = new TypeSearcher();
        services.AddSingleton<ITypeSearcher>(typeSearcher);

        //register application
        var mvcBuilder = RegisterApplication(services, configuration, hostingEnvironment, typeSearcher);

        //register extensions
        RegisterExtensions(mvcBuilder, configuration, hostingEnvironment);

        //instantiate once - the same instances serve both configuration passes
        var startupInstances = typeSearcher.ClassesOfType<IStartupApplication>()
            .Where(PluginExtensions.OnlyInstalledPlugins)
            .Select(startup => Activator.CreateInstance(startup))
            .OfType<IStartupApplication>()
            .OrderBy(startup => startup.Priority)
            .ToList();

        //configure services
        foreach (var instance in startupInstances.Where(startup => startup.BeforeConfigure))
            instance.ConfigureServices(services, configuration);

        //register mapper configurations
        InitAutoMapper(typeSearcher);

        //Register custom type converters
        RegisterTypeConverter(typeSearcher);

        //Register type validator consumer
        RegisterValidatorConsumer(services, typeSearcher);

        //add mediator
        AddMediator(services, typeSearcher);

        //configure services
        foreach (var instance in startupInstances.Where(startup => !startup.BeforeConfigure))
            instance.ConfigureServices(services, configuration);

        //Execute startup interface
        ExecuteStartupBase(typeSearcher);
    }

    /// <summary>
    ///     Configure HTTP request pipeline
    /// </summary>
    /// <param name="application">Builder for configuring an application's request pipeline</param>
    /// <param name="webHostEnvironment">WebHostEnvironment</param>
    public static void ConfigureRequestPipeline(WebApplication application,
        IWebHostEnvironment webHostEnvironment)
    {
        //from now on the plugin states go through the application's own database instance - LiteDB locks its file,
        //a MongoDB client owns a connection pool - resolved when first used, so nothing is opened here. Neither is
        //registered before the application is installed
        var isService = application.Services.GetService<IServiceProviderIsService>();
        if (PluginManager.StateStore is LiteDBPluginStateStore liteDbStateStore &&
            isService?.IsService(typeof(LiteDatabase)) == true)
            liteDbStateStore.UseShared(application.Services.GetRequiredService<LiteDatabase>);
        if (PluginManager.StateStore is MongoPluginStateStore mongoStateStore &&
            isService?.IsService(typeof(IMongoClient)) == true)
            mongoStateStore.UseShared(application.Services.GetRequiredService<IMongoClient>);

        //the logger used while loading belongs to a container that is gone
        PluginManager.UseLogger(application.Services.GetRequiredService<ILoggerFactory>());
        PluginManager.SaveLoadResults();

        //find startup configurations provided by other assemblies
        var typeSearcher = new TypeSearcher();
        var startupConfigurations = typeSearcher.ClassesOfType<IStartupApplication>();

        //create and sort instances of startup configurations
        var instances = startupConfigurations
            .Where(PluginExtensions.OnlyInstalledPlugins)
            .Select(startup => Activator.CreateInstance(startup))
            .OfType<IStartupApplication>()
            .OrderBy(startup => startup.Priority);

        //configure request pipeline
        foreach (var instance in instances)
            instance.Configure(application, webHostEnvironment);
    }

    private static void ExecuteStartupBase(ITypeSearcher typeSearcher)
    {
        var startupBaseConfigurations = typeSearcher.ClassesOfType<IStartupBase>();

        //create and sort instances of startup configurations
        var instances = startupBaseConfigurations
            .Select(startup => Activator.CreateInstance(startup))
            .OfType<IStartupBase>()
            .OrderBy(startup => startup.Priority);

        //execute
        foreach (var instance in instances)
            instance.Execute();
    }

    #endregion
}