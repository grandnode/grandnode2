using Grand.Infrastructure.Tests.Plugins.Fixtures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Infrastructure.Tests.Startup;

[TestClass]
public class StartupLoggingTests
{
    [TestMethod]
    public void BuildStartupLogging_LogsToTheLoggingProvidersOfTheServices()
    {
        var logs = new CapturingLoggerProvider();
        var services = new ServiceCollection().AddLogging(x => x.AddProvider(logs));

        using var provider = StartupBase.BuildStartupLogging(services, new ConfigurationBuilder().Build());
        provider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup").LogWarning("loading");

        Assert.IsTrue(logs.Entries.Any(x => x.Category == "Startup" && x.Message == "loading"));
    }

    [TestMethod]
    public void BuildStartupLogging_Disposed_DisposesItsProvidersButNotTheConfiguration()
    {
        var source = new DisposableSource();
        var configuration = new ConfigurationManager();
        ((IConfigurationBuilder)configuration).Add(source);
        var services = new ServiceCollection();
        //as the host registers it, so that the application's container disposes it
        services.AddSingleton<IConfiguration>(_ => configuration);
        services.AddLogging();
        services.AddSingleton<ILoggerProvider>(sp =>
        {
            //a provider that reads the configuration, as the OpenTelemetry one does
            _ = sp.GetRequiredService<IConfiguration>();
            return new DisposableLoggerProvider();
        });

        var provider = StartupBase.BuildStartupLogging(services, configuration);
        var loggerProvider = (DisposableLoggerProvider)provider.GetServices<ILoggerProvider>().Single();
        provider.Dispose();

        Assert.IsTrue(loggerProvider.Disposed);
        Assert.IsFalse(source.Provider.Disposed);
        //the application's own registrations are left as they were
        Assert.AreEqual(1, services.Count(x => x.ServiceType == typeof(IConfiguration)));
    }

    private sealed class DisposableLoggerProvider : ILoggerProvider
    {
        public bool Disposed { get; private set; }

        public ILogger CreateLogger(string categoryName) => Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        public void Dispose() => Disposed = true;
    }

    private sealed class DisposableSource : IConfigurationSource
    {
        public DisposableProvider Provider { get; } = new();

        public IConfigurationProvider Build(IConfigurationBuilder builder) => Provider;
    }

    private sealed class DisposableProvider : ConfigurationProvider, IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
