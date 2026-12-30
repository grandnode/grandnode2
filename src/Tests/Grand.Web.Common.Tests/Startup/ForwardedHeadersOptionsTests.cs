using Grand.Infrastructure.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Net;
using ApplicationBuilderExtensions = Grand.Web.Common.Infrastructure.ApplicationBuilderExtensions;

namespace Grand.Web.Common.Tests.Startup;

[TestClass]
public class ForwardedHeadersOptionsTests
{
    private static async Task<HttpContext> Forward(SecurityConfig securityConfig, string proxyAddress)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(proxyAddress);
        context.Request.Scheme = "http";
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.7";
        context.Request.Headers["X-Forwarded-Proto"] = "https";

        var middleware = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance,
            Options.Create(ApplicationBuilderExtensions.GrandForwardedHeadersOptions(securityConfig)));
        await middleware.Invoke(context);

        return context;
    }

    [TestMethod]
    public void Options_BoundFromTheSecuritySection()
    {
        var securityConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> {
                ["Security:ForwardedHeadersKnownProxies:0"] = "10.0.0.5",
                ["Security:ForwardedHeadersKnownNetworks:0"] = "172.16.0.0/12",
                ["Security:ForwardedHeadersForwardLimit"] = "2"
            }).Build().GetSection("Security").Get<SecurityConfig>()!;

        var options = ApplicationBuilderExtensions.GrandForwardedHeadersOptions(securityConfig);

        Assert.Contains(IPAddress.Parse("10.0.0.5"), options.KnownProxies);
        Assert.Contains(System.Net.IPNetwork.Parse("172.16.0.0/12"), options.KnownIPNetworks);
        Assert.AreEqual(2, options.ForwardLimit);
    }

    [TestMethod]
    public void Options_NothingConfigured_ForwardLimitOne()
    {
        var options = ApplicationBuilderExtensions.GrandForwardedHeadersOptions(new SecurityConfig());

        Assert.AreEqual(1, options.ForwardLimit);
        Assert.AreEqual(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, options.ForwardedHeaders);
    }

    [TestMethod]
    public async Task ListedProxy_ForwardedValuesApplied()
    {
        var context = await Forward(new SecurityConfig { ForwardedHeadersKnownProxies = ["10.0.0.5"] }, "10.0.0.5");

        Assert.AreEqual(IPAddress.Parse("203.0.113.7"), context.Connection.RemoteIpAddress);
        Assert.AreEqual("https", context.Request.Scheme);
    }

    [TestMethod]
    public async Task ProxyInListedNetwork_ForwardedValuesApplied()
    {
        var context = await Forward(new SecurityConfig { ForwardedHeadersKnownNetworks = ["10.0.0.0/8"] }, "10.1.2.3");

        Assert.AreEqual(IPAddress.Parse("203.0.113.7"), context.Connection.RemoteIpAddress);
        Assert.AreEqual("https", context.Request.Scheme);
    }

    [TestMethod]
    public async Task UnlistedProxy_ForwardedValuesIgnored()
    {
        var context = await Forward(new SecurityConfig { ForwardedHeadersKnownProxies = ["10.0.0.5"] }, "10.0.0.6");

        Assert.AreEqual(IPAddress.Parse("10.0.0.6"), context.Connection.RemoteIpAddress);
        Assert.AreEqual("http", context.Request.Scheme);
    }

    [TestMethod]
    public void InvalidProxyAddress_Throws()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            ApplicationBuilderExtensions.GrandForwardedHeadersOptions(
                new SecurityConfig { ForwardedHeadersKnownProxies = ["proxy.local"] }));
    }
}
