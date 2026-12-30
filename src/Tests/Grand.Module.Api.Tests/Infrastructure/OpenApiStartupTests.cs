using Grand.Module.Api.Attributes;
using Grand.Module.Api.Infrastructure;
using Grand.SharedKernel.Extensions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Module.Api.Tests.Infrastructure;

[TestClass]
public class OpenApiStartupTests
{
    [TestMethod]
    public void ConfigureServices_InDevelopment_AddsTheDocumentOfEveryEnabledApi()
    {
        var services = ServicesIn("Development");

        new OpenApiStartup().ConfigureServices(services, Configuration(backendEnabled: true, frontendEnabled: false));

        Assert.IsTrue(HasDocument(services, ApiConstants.ApiGroupNameV1));
        Assert.IsFalse(HasDocument(services, ApiConstants.ApiGroupNameV2));
        Assert.IsTrue(services.Any(descriptor => descriptor.ServiceType == typeof(ModelValidationAttribute)));
    }

    [TestMethod]
    public void ConfigureServices_OutsideDevelopment_AddsNoDocument()
    {
        var services = ServicesIn("Production");

        new OpenApiStartup().ConfigureServices(services, Configuration(backendEnabled: true, frontendEnabled: true));

        Assert.IsFalse(HasDocument(services, ApiConstants.ApiGroupNameV1));
        Assert.IsFalse(HasDocument(services, ApiConstants.ApiGroupNameV2));
        Assert.IsTrue(services.Any(descriptor => descriptor.ServiceType == typeof(ModelValidationAttribute)));
    }

    [TestMethod]
    public void ConfigureServices_WithDisabledApis_AddsNoDocument()
    {
        var services = ServicesIn("Development");

        new OpenApiStartup().ConfigureServices(services, Configuration(backendEnabled: false, frontendEnabled: false));

        Assert.IsFalse(HasDocument(services, ApiConstants.ApiGroupNameV1));
        Assert.IsFalse(HasDocument(services, ApiConstants.ApiGroupNameV2));
        Assert.IsFalse(services.Any(descriptor => descriptor.ServiceType == typeof(ModelValidationAttribute)));
    }

    private static ServiceCollection ServicesIn(string environmentName)
    {
        var environment = new Mock<IWebHostEnvironment>();
        environment.Setup(x => x.EnvironmentName).Returns(environmentName);
        var services = new ServiceCollection();
        services.AddSingleton(environment.Object);
        return services;
    }

    private static IConfiguration Configuration(bool backendEnabled, bool frontendEnabled)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> {
                ["BackendAPI:Enabled"] = backendEnabled.ToString(),
                ["FrontendAPI:Enabled"] = frontendEnabled.ToString()
            })
            .Build();
    }

    //every OpenAPI document registers its services keyed by the document name
    private static bool HasDocument(IServiceCollection services, string documentName)
    {
        return services.Any(descriptor => descriptor.IsKeyedService && Equals(descriptor.ServiceKey, documentName));
    }
}
