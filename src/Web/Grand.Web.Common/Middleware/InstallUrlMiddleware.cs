using Grand.Data;
using Grand.Domain.Common;
using Grand.Infrastructure;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection;

namespace Grand.Web.Common.Middleware;

public class InstallUrlMiddleware
{
    #region Fields

    private readonly RequestDelegate _next;
    private readonly ICacheBase _cacheBase;
    private readonly ApplicationPartManager _applicationPartManager;
    private const string InstallUrl = "/install";

    /// <summary>
    ///     The module that serves the installation page
    /// </summary>
    public const string InstallerModule = "Grand.Module.Installer";

    #endregion

    #region Ctor

    public InstallUrlMiddleware(RequestDelegate next, ICacheBase cacheBase,
        ApplicationPartManager applicationPartManager)
    {
        _next = next;
        _cacheBase = cacheBase;
        _applicationPartManager = applicationPartManager;
    }

    #endregion

    #region Methods

    /// <summary>
    ///     Invoke middleware actions
    /// </summary>
    /// <param name="context">HTTP context</param>
    /// <returns>Task</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        var databaseIsInstalled = DataSettingsManager.DatabaseIsInstalled();
        var version = await GetDatabaseVersion(context, databaseIsInstalled);

        if (version == null)
        {
            //nothing would answer the installation page: its 404 is re-executed as /page-not-found, which
            //redirects to the installation page again, without end
            if (!InstallerIsLoaded())
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync(
                    $"The store is not installed, and the module {InstallerModule} that installs it is not loaded.\n\n" +
                    "Running from the source code? Stop the application, build the whole solution and start it again:\n\n" +
                    "    dotnet build GrandNode.slnx\n\n" +
                    "Building only Grand.Web does not build the modules and plugins. " +
                    "If the module is built, the application log says why it was not loaded.");
                return;
            }

            if (!IsInstallUrl(context.Request))
            {
                //redirect
                context.Response.Redirect(InstallUrl);
                return;
            }
        }
        else
        {
            if (!string.Equals(version.DataBaseVersion, GrandVersion.SupportedDBVersion))
            {
                await context.Response.WriteAsync("The database version is not supported in this software version. " +
                                                  $"Supported version: {GrandVersion.SupportedDBVersion} , your version: {version.DataBaseVersion}");
                return;
            }
            if (IsInstallUrl(context.Request))
            {
                //redirect
                context.Response.Redirect("/");
                return;
            }
        }

        //call the next middleware in the request pipeline
        await _next(context);
    }
    private Task<GrandNodeVersion?> GetDatabaseVersion(HttpContext context, bool databaseIsInstalled)
    {
        return _cacheBase.GetAsync<GrandNodeVersion?>(CacheKey.GRAND_NODE_VERSION, async () =>
        {
            if (databaseIsInstalled)
            {
                var repository = context.RequestServices.GetRequiredService<IRepository<GrandNodeVersion>>();
                return await repository.FirstOrDefaultAsync(repository.Table);
            }

            return null;

        }, int.MaxValue);
    }

    private bool InstallerIsLoaded()
    {
        return _applicationPartManager.ApplicationParts.Any(x => x.Name == InstallerModule);
    }

    private static bool IsInstallUrl(HttpRequest request)
    {
        return request.GetEncodedPathAndQuery().StartsWith(InstallUrl, StringComparison.OrdinalIgnoreCase);
    }

    #endregion
}
