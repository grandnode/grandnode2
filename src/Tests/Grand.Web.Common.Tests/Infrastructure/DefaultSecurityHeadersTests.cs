using Grand.Web.Common.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Common.Tests.Infrastructure;

[TestClass]
public class DefaultSecurityHeadersTests
{
    private static async Task<HttpResponseMessage> Get()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        app.UseDefaultSecurityHeaders();
        app.Run(context =>
        {
            context.Response.ContentType = "text/html";
            return context.Response.WriteAsync("<html></html>");
        });
        await app.StartAsync();

        return await app.GetTestClient().GetAsync("https://store.example.com/");
    }

    private static async Task<string[]> ContentSecurityPolicy()
    {
        var response = await Get();

        return response.Headers.GetValues("Content-Security-Policy").Single()
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    [TestMethod]
    public async Task OverHttps_SendsStrictTransportSecurity()
    {
        var response = await Get();

        Assert.AreEqual("max-age=31536000; includeSubDomains",
            response.Headers.GetValues("Strict-Transport-Security").Single());
    }

    [TestMethod]
    public async Task BaseAddressAndPluginContent_OnlyFromTheStoreItself()
    {
        var directives = await ContentSecurityPolicy();

        Assert.Contains("base-uri 'self'", directives);
        Assert.Contains("object-src 'self'", directives);
    }

    [TestMethod]
    public async Task ScriptsAndFormPosts_StayOpenForStorefrontAndPaymentProviders()
    {
        var directives = await ContentSecurityPolicy();

        //Vue compiles templates at runtime, views carry inline scripts, widgets load scripts from other hosts
        Assert.Contains("script-src * 'unsafe-inline' 'unsafe-eval'", directives);
        //payment providers are reached by posting a form or redirecting to their host
        Assert.IsFalse(directives.Any(x => x.StartsWith("form-action")));
    }
}
