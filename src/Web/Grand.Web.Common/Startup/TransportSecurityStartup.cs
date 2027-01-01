using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Grand.Web.Common.Startup;

public class TransportSecurityStartup : IStartupApplication
{
    /// <summary>
    ///     Add and configure any of the middleware
    /// </summary>
    /// <param name="services">Collection of service descriptors</param>
    /// <param name="configuration">Configuration root of the application</param>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    /// <summary>
    ///     Configure the using of added middleware
    /// </summary>
    /// <param name="application">Builder for configuring an application's request pipeline</param>
    /// <param name="webHostEnvironment">WebHostEnvironment</param>
    public void Configure(WebApplication application, IWebHostEnvironment webHostEnvironment)
    {
        //every cookie written over HTTPS is marked Secure; over plain HTTP nothing is added, so such a site works
        application.UseCookiePolicy(new CookiePolicyOptions { Secure = CookieSecurePolicy.SameAsRequest });

        if (webHostEnvironment.IsDevelopment())
            return;

        var securityConfig = application.Services.GetRequiredService<SecurityConfig>();
        var settingsOff = new List<string>();
        if (!securityConfig.CookieSecurePolicyAlways)
            settingsOff.Add("Security:CookieSecurePolicyAlways");
        //the default security headers send Strict-Transport-Security as well
        if (!securityConfig.UseHsts && !securityConfig.UseDefaultSecurityHeaders)
            settingsOff.Add("Security:UseHsts");
        if (!securityConfig.UseDefaultSecurityHeaders)
            settingsOff.Add("Security:UseDefaultSecurityHeaders");

        if (settingsOff.Count > 0)
            application.Services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(TransportSecurityStartup))
                .LogWarning(
                    "HTTPS protection is not fully on, these settings are off: {Settings}. " +
                    "Turn them on for a site served over HTTPS (behind a TLS proxy set up Security:UseForwardedHeaders first). " +
                    "A site served over plain HTTP has to keep them off",
                    string.Join(", ", settingsOff));
    }

    /// <summary>
    ///     Gets order of this startup configuration implementation
    /// </summary>
    public int Priority => -19;

    public bool BeforeConfigure => true;
}
