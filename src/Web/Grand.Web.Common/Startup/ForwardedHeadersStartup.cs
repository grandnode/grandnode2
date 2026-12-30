using Grand.Data;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Web.Common.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Web.Common.Startup;

public class ForwardedHeadersStartup : IStartupApplication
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
        //check whether database is installed
        if (!DataSettingsManager.DatabaseIsInstalled())
            return;

        var securityConfig = application.Services.GetRequiredService<SecurityConfig>();
        if (securityConfig.ForceUseHTTPS)
            application.Use((context, next) =>
            {
                context.Request.Scheme = "https";
                return next(context);
            });
        if (!securityConfig.UseForwardedHeaders)
            return;

        //the framework trusts loopback only: the headers of a proxy on another host are ignored unless it is listed
        if (securityConfig.ForwardedHeadersKnownProxies is not { Length: > 0 } &&
            securityConfig.ForwardedHeadersKnownNetworks is not { Length: > 0 })
            application.Services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(ForwardedHeadersStartup))
                .LogWarning(
                    "Security:UseForwardedHeaders is on, but neither ForwardedHeadersKnownProxies nor ForwardedHeadersKnownNetworks is set: " +
                    "forwarded headers are applied only from a proxy on the same host");
        application.UseGrandForwardedHeaders();
    }

    /// <summary>
    ///     Gets order of this startup configuration implementation
    /// </summary>
    public int Priority => -20;

    public bool BeforeConfigure => true;
}