using Grand.Infrastructure.Configuration;
using Grand.Web.Common.Startup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Common.Tests.Startup;

[TestClass]
public class TransportSecurityStartupTests
{
    private sealed class ListLoggerProvider : ILoggerProvider, ILogger
    {
        public List<string> Warnings { get; } = [];
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning) Warnings.Add(formatter(state, exception));
        }

        public void Dispose()
        {
        }
    }

    private static WebApplication Build(SecurityConfig securityConfig, ListLoggerProvider logs, string environment)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);
        builder.Services.AddSingleton(securityConfig);
        var app = builder.Build();

        var webHostEnvironment = new Mock<IWebHostEnvironment>();
        webHostEnvironment.Setup(x => x.EnvironmentName).Returns(environment);
        new TransportSecurityStartup().Configure(app, webHostEnvironment.Object);

        return app;
    }

    private static async Task<string> SetCookie(string url)
    {
        await using var app = Build(new SecurityConfig(), new ListLoggerProvider(), Environments.Production);
        app.Run(context =>
        {
            context.Response.Cookies.Append("name", "value",
                new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax });
            return Task.CompletedTask;
        });
        await app.StartAsync();

        var response = await app.GetTestClient().GetAsync(url);

        return response.Headers.GetValues("Set-Cookie").Single().ToLowerInvariant();
    }

    [TestMethod]
    public async Task CookieWrittenOverHttps_IsMarkedSecure()
    {
        var cookie = await SetCookie("https://store.example.com/");

        Assert.Contains("; secure", cookie);
        Assert.Contains("; samesite=lax", cookie);
        Assert.Contains("; httponly", cookie);
    }

    [TestMethod]
    public async Task CookieWrittenOverHttp_IsNotMarkedSecure()
    {
        var cookie = await SetCookie("http://store.example.com/");

        Assert.DoesNotContain("; secure", cookie);
    }

    [TestMethod]
    public async Task DefaultSettings_OutsideDevelopment_Warns()
    {
        var logs = new ListLoggerProvider();

        await using var app = Build(new SecurityConfig(), logs, Environments.Production);

        var warning = Assert.ContainsSingle(logs.Warnings);
        Assert.Contains("Security:CookieSecurePolicyAlways", warning);
        Assert.Contains("Security:UseHsts", warning);
        Assert.Contains("Security:UseDefaultSecurityHeaders", warning);
    }

    [TestMethod]
    public async Task DefaultSettings_InDevelopment_DoesNotWarn()
    {
        var logs = new ListLoggerProvider();

        await using var app = Build(new SecurityConfig(), logs, Environments.Development);

        Assert.IsEmpty(logs.Warnings);
    }

    [TestMethod]
    public async Task SecureCookiesAndHeadersOn_DoesNotWarn()
    {
        var logs = new ListLoggerProvider();
        //the default security headers send Strict-Transport-Security, so UseHsts is not needed with them
        var securityConfig = new SecurityConfig
            { CookieSecurePolicyAlways = true, UseDefaultSecurityHeaders = true };

        await using var app = Build(securityConfig, logs, Environments.Production);

        Assert.IsEmpty(logs.Warnings);
    }

    [TestMethod]
    public async Task OnlyHeadersOff_WarnsAboutTheHeadersOnly()
    {
        var logs = new ListLoggerProvider();
        var securityConfig = new SecurityConfig { CookieSecurePolicyAlways = true, UseHsts = true };

        await using var app = Build(securityConfig, logs, Environments.Production);

        var warning = Assert.ContainsSingle(logs.Warnings);
        Assert.Contains("Security:UseDefaultSecurityHeaders", warning);
        Assert.DoesNotContain("Security:CookieSecurePolicyAlways", warning);
        Assert.DoesNotContain("Security:UseHsts", warning);
    }
}
