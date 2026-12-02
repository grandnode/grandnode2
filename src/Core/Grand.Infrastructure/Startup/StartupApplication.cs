using Grand.Data;
using Grand.Data.Audit;
using Grand.Data.LiteDb;
using Grand.Data.Mongo;
using Grand.Domain;
using Grand.Infrastructure.Audit;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.TypeSearch;
using LiteDB;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using MongoConnectionString = MongoDB.Driver.Core.Configuration.ConnectionString;

namespace Grand.Infrastructure.Startup;

public class StartupApplication : IStartupApplication
{
    public int Priority => 0;

    public bool BeforeConfigure => false;


    public void Configure(WebApplication application, IWebHostEnvironment webHostEnvironment)
    {
    }

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        RegisterDataLayer(services, configuration);
    }

    private void RegisterDataLayer(IServiceCollection serviceCollection, IConfiguration configuration)
    {
        serviceCollection.AddSingleton<IAuditInfoProvider, AuditInfoProvider>();

        var dbConfig = new DatabaseConfig();
        configuration.GetSection("Database").Bind(dbConfig);

        var dataProviderSettings = DataSettingsManager.Instance.LoadSettings();
        if (string.IsNullOrEmpty(dataProviderSettings.ConnectionString))
        {
            serviceCollection.AddTransient(_ => dataProviderSettings);

            if (dbConfig.UseLiteDb)
                serviceCollection.AddSingleton(_ => new LiteDatabase(dbConfig.LiteDbConnectionString));
        }

        if (dataProviderSettings.IsValid())
        {
            if (dataProviderSettings.DbProvider != DbProvider.LiteDB)
            {
                var connectionString = dataProviderSettings.ConnectionString;
                var mongoUrl = new MongoUrl(connectionString);
                var databaseName = mongoUrl.DatabaseName;
                var clientSettings = CreateMongoClientSettings(connectionString!);
                var tracingConfig = new MongoDbTracingConfig();
                configuration.GetSection(MongoDbTracingConfig.SectionName).Bind(tracingConfig);
                tracingConfig.ApplyTo(clientSettings);
                //the driver expects a single client per connection string - it owns the connection
                //pool and the cluster monitoring, and is thread-safe
                serviceCollection.AddSingleton<IMongoClient>(_ => new MongoClient(clientSettings));
                serviceCollection.AddScoped(sp => sp.GetRequiredService<IMongoClient>().GetDatabase(databaseName));
            }
            else
            {
                //one shared instance: LiteDB locks the file, so a second one in the process cannot open it
                serviceCollection.AddSingleton(_ => new LiteDatabase(dataProviderSettings.ConnectionString)
                    { UtcDate = true });
            }
        }

        if (!dbConfig.UseLiteDb)
        {
            //database context
            serviceCollection.AddScoped<IDatabaseContext, MongoDBContext>();
            //store files context - grid fs
            serviceCollection.AddScoped<IStoreFilesContext, MongoStoreFilesContext>();
            //Mongo Repository - reports staff writes to the audit tracker
            serviceCollection.AddScoped(typeof(IRepository<>), typeof(AuditingMongoRepository<>));
            serviceCollection.AddScoped<IAuditEntryWriter>(sp =>
                new MongoAuditEntryWriter(sp.GetRequiredService<IMongoDatabase>));
            serviceCollection.AddScoped<IAuditRecordReader>(sp =>
                new MongoAuditRecordReader(sp.GetRequiredService<IMongoDatabase>));
            serviceCollection.AddScoped<IResourceLock>(sp =>
                new MongoResourceLock(sp.GetRequiredService<IMongoDatabase>));
        }
        else
        {
            //the mappers are not safe to build concurrently - startup is still single-threaded here; a plugin
            //loaded later to be installed builds its own (PluginManager.LoadForInstall)
            LiteDBMapperWarmup.Warm(new TypeSearcher().ClassesOfType(typeof(BaseEntity)));
            //database context
            serviceCollection.AddScoped<IDatabaseContext, LiteDBContext>();
            //store files context - grid fs
            serviceCollection.AddScoped<IStoreFilesContext, LiteDBStoreFilesContext>();
            //LiteDB Repository - reports staff writes to the audit tracker
            serviceCollection.AddScoped(typeof(IRepository<>), typeof(AuditingLiteDBRepository<>));
            serviceCollection.AddScoped<IAuditEntryWriter>(sp =>
                new LiteDBAuditEntryWriter(sp.GetRequiredService<LiteDatabase>));
            serviceCollection.AddScoped<IAuditRecordReader>(sp =>
                new LiteDBAuditRecordReader(sp.GetRequiredService<LiteDatabase>));
            serviceCollection.AddScoped<IResourceLock>(sp =>
                new LiteDBResourceLock(sp.GetRequiredService<LiteDatabase>));
        }

        serviceCollection.AddScoped<IAuditTracker, AuditTracker>();
    }

    /// <summary>
    ///     Server selection timeout used when the connection string does not set serverSelectionTimeoutMS
    /// </summary>
    internal static readonly TimeSpan DefaultServerSelectionTimeout = TimeSpan.FromSeconds(5);

    internal static MongoClientSettings CreateMongoClientSettings(string connectionString)
    {
        var clientSettings = MongoClientSettings.FromConnectionString(connectionString);
        //the driver waits 30 s for a server by default, so with MongoDB down every request hangs that long
        //before it fails - fail faster unless the connection string sets its own value
        if (!new MongoConnectionString(connectionString).ServerSelectionTimeout.HasValue)
            clientSettings.ServerSelectionTimeout = DefaultServerSelectionTimeout;
        return clientSettings;
    }
}