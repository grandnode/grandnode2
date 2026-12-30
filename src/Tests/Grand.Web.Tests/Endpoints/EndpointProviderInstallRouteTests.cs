using System.Reflection;
using Grand.Data;
using Grand.Infrastructure.Configuration;
using Grand.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Tests.Endpoints;

[TestClass]
[DoNotParallelize]
public class EndpointProviderInstallRouteTests
{
    //the settings are process-wide, so every test starts from its own
    private static readonly FieldInfo InstanceField = typeof(DataSettingsManager)
        .GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly object? _previousSettings = InstanceField.GetValue(null);

    [TestInitialize]
    public void Init()
    {
        InstanceField.SetValue(null, null);
        DataSettingsManager.Initialize(Path.Join(Path.GetTempPath(), $"{Guid.NewGuid()}.cfg"));
    }

    [TestCleanup]
    public void Cleanup()
    {
        InstanceField.SetValue(null, _previousSettings);
    }

    private static List<string?> InstallRoutes()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddControllersWithViews();
        builder.Services.AddSingleton(new AppConfig());
        IEndpointRouteBuilder application = builder.Build();

        new EndpointProvider().RegisterEndpoint(application);

        return application.DataSources.SelectMany(x => x.Endpoints).OfType<RouteEndpoint>()
            .Where(x => x.Metadata.GetMetadata<IRouteNameMetadata>()?.RouteName?.StartsWith("Install") == true)
            .Select(x => x.RoutePattern.RawText).ToList();
    }

    [TestMethod]
    public void RegisterEndpoint_WhenConnectionNotConfigured_HasNoRestartRoute()
    {
        CollectionAssert.AreEquivalent(new[] { "install", "installchangelanguage" }, InstallRoutes());
    }

    //ContextMiddleware looks for a store unless the pattern starts with "install", and before the installation there is none
    [TestMethod]
    public void RegisterEndpoint_WhenConnectionConfigured_HasARestartRouteThatNeedsNoStore()
    {
        DataSettingsManager.Instance.LoadDataSettings(new DataSettings
            { ConnectionString = "mongodb://localhost:27017/configured", DbProvider = DbProvider.MongoDB });

        CollectionAssert.AreEquivalent(new[] { "install", "installchangelanguage", "installrestart" }, InstallRoutes());
    }
}
