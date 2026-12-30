using Grand.Data;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using MongoDB.Driver;

namespace Grand.Web.Common.Infrastructure;

/// <summary>
///     Handles unhandled exceptions according to ASP.NET Core best practices.
///     For API requests (Bearer token) it writes an RFC 7807 ProblemDetails JSON response.
///     For regular web (Razor/MVC) requests it writes the static error page (wwwroot/errorpage.htm) with status 500,
///     or 503 with Retry-After when the database could not be reached.
/// </summary>
public class GrandExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GrandExceptionHandler> _logger;

    public GrandExceptionHandler(ILogger<GrandExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (httpContext.Response.HasStarted)
            return false;

        // Log the exception when the database is available
        if (DataSettingsManager.DatabaseIsInstalled())
            _logger.LogError(exception, "An unhandled exception has occurred");

        if (!ApplicationBuilderExtensions.IsApiRequest(httpContext.Request))
        {
            // Write the static error page directly (no MVC, no database) so it works while MongoDB is down
            // and the failure stays visible as a 5xx to metrics and load balancers.
            var unavailable = exception is MongoConnectionException or TimeoutException;
            httpContext.Response.StatusCode = unavailable
                ? StatusCodes.Status503ServiceUnavailable
                : StatusCodes.Status500InternalServerError;
            if (unavailable)
                httpContext.Response.Headers[HeaderNames.RetryAfter] = "30";
            httpContext.Response.Headers[HeaderNames.CacheControl] = "no-store";
            httpContext.Response.ContentType = "text/html; charset=utf-8";

            var errorPage = httpContext.RequestServices.GetService<IWebHostEnvironment>()?
                .WebRootFileProvider.GetFileInfo("errorpage.htm");
            if (errorPage is { Exists: true })
                await httpContext.Response.SendFileAsync(errorPage, cancellationToken);
            else
                await httpContext.Response.WriteAsync("An error occurred while processing your request.", cancellationToken);
            return true;
        }

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        var problemDetailsService = httpContext.RequestServices.GetService<IProblemDetailsService>();
        if (problemDetailsService != null)
        {
            await problemDetailsService.WriteAsync(new ProblemDetailsContext {
                HttpContext = httpContext,
                Exception = exception,
                ProblemDetails = new ProblemDetails {
                    Status = StatusCodes.Status500InternalServerError,
                    Title = "An error occurred while processing your request",
                    Instance = httpContext.Request.Path
                }
            });
        }
        else
        {
            httpContext.Response.ContentType = "application/problem+json";
            await httpContext.Response.WriteAsJsonAsync(new ProblemDetails {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An error occurred while processing your request",
                Instance = httpContext.Request.Path
            }, cancellationToken);
        }

        return true;
    }
}
