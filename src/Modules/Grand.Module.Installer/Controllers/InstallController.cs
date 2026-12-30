using Grand.Data;
using Grand.Domain.Common;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Plugins;
using Grand.Module.Installer.Interfaces;
using Grand.Module.Installer.Models;
using Grand.Module.Installer.Services;
using Grand.SharedKernel.Extensions;
using Grand.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using System.Security.Cryptography;
using System.Text;

namespace Grand.Module.Installer.Controllers;

public class InstallController : Controller
{

    #region Fields

    private readonly ICacheBase _cacheBase;
    private readonly IHostApplicationLifetime _applicationLifetime;
    private readonly DatabaseConfig _dbConfig;
    private readonly IConfiguration _configuration;
    private readonly ILogger<InstallController> _logger;

    /// <summary>
    ///     Cookie name to language for the installation page
    /// </summary>
    private const string LANGUAGE_COOKIE_NAME = ".Grand.installation.lang";

    /// <summary>
    ///     One installation at a time: another one would remove the tables of the one that runs
    /// </summary>
    private static readonly SemaphoreSlim InstallationLock = new(1, 1);

    #endregion

    #region Ctor

    public InstallController(
        ICacheBase cacheBase,
        IHostApplicationLifetime applicationLifetime,
        DatabaseConfig dbConfig,
        IConfiguration configuration,
        ILogger<InstallController> logger)
    {
        _cacheBase = cacheBase;
        _applicationLifetime = applicationLifetime;
        _dbConfig = dbConfig;
        _configuration = configuration;
        _logger = logger;
    }

    #endregion

    #region Methods

    /// <summary>
    ///     The connection string comes from the configuration (an environment variable for example), so the form
    ///     asks for nothing about the database
    /// </summary>
    private bool ConnectionConfigured => !string.IsNullOrEmpty(_configuration[SettingsConstants.ConnectionStrings]);

    /// <summary>
    ///     A server open to the internet before the installation can ask for a code only its owner knows, so nobody
    ///     else takes the store over. Empty asks for nothing
    /// </summary>
    private bool SetupCodeRequired => !string.IsNullOrEmpty(_configuration[SettingsConstants.InstallerSetupCode]);

    /// <summary>
    ///     Stops the application after the installation. Only for a server where something starts it again
    /// </summary>
    private bool RestartAfterInstall =>
        bool.TryParse(_configuration[SettingsConstants.InstallerRestartAfterInstall], out var restart) && restart;

    private bool IsSetupCodeValid(string? setupCode)
    {
        if (!SetupCodeRequired) return true;
        if (string.IsNullOrWhiteSpace(setupCode)) return false;

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(setupCode.Trim()),
            Encoding.UTF8.GetBytes(_configuration[SettingsConstants.InstallerSetupCode]!.Trim()));
    }

    /// <summary>
    ///     A configured connection string is there before the installation, so then the database has to tell, by the
    ///     version InstallUrlMiddleware looks for
    /// </summary>
    private async Task<bool> IsInstalled()
    {
        if (!DataSettingsManager.DatabaseIsInstalled()) return false;
        if (!ConnectionConfigured) return true;

        var repository = HttpContext.RequestServices.GetRequiredService<IRepository<GrandNodeVersion>>();
        var query = repository.Table;
        return await repository.FirstOrDefaultAsync(query) != null;
    }

    protected virtual string? GetLanguage()
    {
        HttpContext.Request.Cookies.TryGetValue(LANGUAGE_COOKIE_NAME, out var language);

        if (!string.IsNullOrEmpty(language)) return language;
        //find by current browser culture
        if (!HttpContext.Request.Headers.TryGetValue("Accept-Language", out var userLanguages)) return language;
        var userLanguage = userLanguages.FirstOrDefault()?.Split(',')[0];
        return !string.IsNullOrEmpty(userLanguage) ? userLanguage : language;
    }

    private InstallModel PrepareModel(InstallModel? model)
    {
        var installationLocalizedService = HttpContext.RequestServices.GetRequiredService<IInstallationLocalizedService>();

        model ??= new InstallModel {
            AdminEmail = "admin@yourstore.com",
            InstallSampleData = false,
            AdminPassword = "",
            ConfirmPassword = ""
        };

        model.SkipConnection = ConnectionConfigured;
        model.SetupCodeRequired = SetupCodeRequired;

        model.AvailableProviders = Enum.GetValues(typeof(DbProvider)).Cast<DbProvider>().Select(v => new SelectListItem {
            Text = v.ToString(),
            Value = ((int)v).ToString()
        }).ToList();

        model.SelectedLanguage = GetLanguage();

        foreach (var lang in installationLocalizedService.GetAvailableLanguages())
        {
            var selected = false;
            if (installationLocalizedService.GetCurrentLanguage(model.SelectedLanguage).Code == lang.Code)
            {
                selected = true;
                model.SelectedLanguage = lang.Code;
            }

            model.AvailableLanguages.Add(new SelectListItem {
                Value = Url.RouteUrl("InstallChangeLanguage", new { language = lang.Code }),
                Text = lang.Name,
                Selected = selected
            });
        }

        //prepare collation list
        foreach (var col in installationLocalizedService.GetAvailableCollations())
            model.AvailableCollation.Add(new SelectListItem {
                Value = col.Value,
                Text = col.Name,
                Selected = installationLocalizedService.GetCurrentLanguage().Code == col.Value
            });

        //the short form has no collation list: sort by the rules of the language it is shown in
        if (model.SkipConnection)
            model.Collation ??= model.AvailableCollation.FirstOrDefault(x => x.Value == model.SelectedLanguage)?.Value;

        return model;
    }

    private InstallModel InstalledModel()
    {
        return new InstallModel {
            Installed = true,
            Restarting = RestartAfterInstall,
            SelectedLanguage = GetLanguage(),
            AdminEmail = "",
            AdminPassword = "",
            ConfirmPassword = ""
        };
    }

    public virtual async Task<IActionResult> Index()
    {        
        var installed = await _cacheBase.GetAsync("Installed", async () => await Task.FromResult(false));
        return View(installed ? InstalledModel() : PrepareModel(null));
    }

    private string? BuildConnectionString(IInstallationLocalizedService locService, InstallModel model)
    {
        var connectionString = "";

        if (model.ConnectionInfo && model.DataProvider != DbProvider.LiteDB)
        {
            if (string.IsNullOrEmpty(model.DatabaseConnectionString))
                ModelState.AddModelError("", locService.GetResource(model.SelectedLanguage, "ConnectionStringRequired"));
            else
                connectionString = model.DatabaseConnectionString;
        }
        else
        {
            if (model.DataProvider != DbProvider.LiteDB)
            {
                if (string.IsNullOrEmpty(model.MongoDBDatabaseName))
                    ModelState.AddModelError("",
                        locService.GetResource(model.SelectedLanguage, "DatabaseNameRequired"));
                if (string.IsNullOrEmpty(model.MongoDBServerName) ||
                    !MongoServerAddress.TryParse(model.MongoDBServerName.Trim(), out var serverAddress))
                {
                    ModelState.AddModelError("",
                        locService.GetResource(model.SelectedLanguage, "MongoDBServerNameRequired"));
                    return connectionString;
                }

                var builder = new MongoUrlBuilder {
                    Server = serverAddress,
                    Username = model.MongoDBUsername,
                    Password = model.MongoDBPassword,
                    DatabaseName = model.MongoDBDatabaseName
                };
                connectionString = builder.ToString();
            }
            else
            {
                if (!_dbConfig.UseLiteDb)
                    ModelState.AddModelError("", locService.GetResource(model.SelectedLanguage, "InfoLiteDb"));

                if (string.IsNullOrEmpty(_dbConfig.LiteDbConnectionString))
                    ModelState.AddModelError("",
                        locService.GetResource(model.SelectedLanguage, "InfoLiteDbConnectionString"));

                connectionString = _dbConfig.LiteDbConnectionString;
            }
        }

        return connectionString;
    }

    protected async Task CheckConnectionString(IInstallationLocalizedService locService, string connectionString,
        InstallModel model)
    {
        switch (_dbConfig.UseLiteDb)
        {
            case false when model.DataProvider == DbProvider.LiteDB:
                ModelState.AddModelError("", locService.GetResource(model.SelectedLanguage, "UseLiteDbEnable"));
                break;
            case true when model.DataProvider != DbProvider.LiteDB:
                ModelState.AddModelError("", locService.GetResource(model.SelectedLanguage, "UseLiteDbDisable"));
                break;
        }

        if (ModelState.IsValid && !string.IsNullOrEmpty(connectionString))
            try
            {
                if (model.DataProvider != DbProvider.LiteDB)
                {
                    var mdb = HttpContext.RequestServices.GetRequiredService<IDatabaseFactoryContext>().GetDatabaseContext(connectionString, DbProvider.MongoDB);
                    if (await mdb.DatabaseExist() && !await UnfinishedInstallation.IsLeftIn(mdb))
                        ModelState.AddModelError("",
                            locService.GetResource(model.SelectedLanguage, "AlreadyInstalled"));
                }
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", ex.InnerException != null ? ex.InnerException.Message : ex.Message);
            }
        else if (string.IsNullOrEmpty(connectionString))
            ModelState.AddModelError("", locService.GetResource(model.SelectedLanguage, "ConnectionStringRequired"));
    }
    
    [HttpPost]
    public virtual async Task<IActionResult> Index(InstallModel model)
    {
        var installed = await _cacheBase.GetAsync("Installed", async () => await Task.FromResult(false));
        if (installed)
            return View(InstalledModel());

        var locService = HttpContext.RequestServices.GetRequiredService<IInstallationLocalizedService>();

        //before anything else: without the code the form must not even connect to a posted server
        if (!IsSetupCodeValid(model.SetupCode))
        {
            ModelState.AddModelError("", locService.GetResource(GetLanguage(), "SetupCodeWrong"));
            return View(PrepareModel(model));
        }

        if (!await InstallationLock.WaitAsync(0))
        {
            ModelState.AddModelError("", locService.GetResource(GetLanguage(), "InstallationRunning"));
            return View(PrepareModel(model));
        }

        try
        {
            return await Install(model, locService);
        }
        finally
        {
            InstallationLock.Release();
        }
    }

    private async Task<IActionResult> Install(InstallModel model, IInstallationLocalizedService locService)
    {
        if (model.DatabaseConnectionString != null)
            model.DatabaseConnectionString = model.DatabaseConnectionString.Trim();

        //the provider belongs to the configured connection, the form does not ask for it
        if (ConnectionConfigured)
            model.DataProvider = DataSettingsManager.Instance.LoadSettings().DbProvider;

        var connectionString = ConnectionConfigured ?
            _configuration[SettingsConstants.ConnectionStrings]:
            BuildConnectionString(locService, model);            

        await CheckConnectionString(locService, connectionString!, model);

        if (!ModelState.IsValid) return View(PrepareModel(model));
        try
        {
            //save settings
            var settings = new DataSettings {
                ConnectionString = connectionString,
                DbProvider = model.DataProvider
            };
            if (!ConnectionConfigured)
            {
                await DataSettingsManager.Instance.SaveSettings(settings);
                DataSettingsManager.Instance.LoadSettings(true);
            }

            var installationService = HttpContext.RequestServices.GetRequiredService<IInstallationService>();
            await installationService.InstallData(
                HttpContext.Request.Scheme, HttpContext.Request.Host,
                model.AdminEmail, model.AdminPassword, model.Collation,
                model.InstallSampleData, model.CompanyName, model.CompanyAddress, model.CompanyPhoneNumber,
                model.CompanyEmail);

            _logger.LogInformation("Database has been installed");

            //reset cache
            DataSettingsManager.Instance.ResetCache();

            await PluginManager.ClearPlugins();

            var pluginsInfo = PluginManager.ReferencedPlugins?.ToList() ?? [];

            foreach (var pluginInfo in pluginsInfo)
                try
                {
                    var plugin = pluginInfo.Instance<IPlugin>(HttpContext.RequestServices.CreateScope().ServiceProvider) ??
                                 throw new GrandException($"Plugin {pluginInfo.SystemName} could not be created");
                    await plugin.Install();
                    _logger.LogInformation($"Plugin {pluginInfo.FriendlyName} has been installed");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error during installing plugin " + pluginInfo.SystemName,
                        ex.Message + " " + ex.InnerException?.Message);
                }

            await _cacheBase.SetAsync("Installed", async () => await Task.FromResult(true));

            //the application reads the installed database when it starts; the page has to reach the browser first
            if (RestartAfterInstall)
                HttpContext.Response.OnCompleted(() =>
                {
                    _applicationLifetime.StopApplication();
                    return Task.CompletedTask;
                });

            return View(InstalledModel());
        }
        catch (Exception exception)
        {
            //reset cache
            DataSettingsManager.Instance.ResetCache();
            await _cacheBase.Clear();

            System.IO.File.Delete(Path.Combine(AppContext.BaseDirectory, CommonPath.AppData, CommonPath.SettingsFile));

            ModelState.AddModelError("",
                string.Format(locService.GetResource(model.SelectedLanguage!, "SetupFailed"),
                    exception.Message + " " + exception.InnerException?.Message));
            _logger.LogError(exception, exception.InnerException?.Message);
        }

        return View(PrepareModel(model));
    }

    public virtual async Task<IActionResult> ChangeLanguage(string language)
    {
        if (await IsInstalled())
            return RedirectToRoute("HomePage");

        var cookieOptions = new CookieOptions {
            Expires = DateTime.Now.AddHours(24),
            HttpOnly = true
        };

        HttpContext.Response.Cookies.Delete(LANGUAGE_COOKIE_NAME);
        HttpContext.Response.Cookies.Append(LANGUAGE_COOKIE_NAME, language, cookieOptions);

        //Reload the page
        return RedirectToAction("Index", "Install");
    }

    public virtual async Task<IActionResult> RestartInstall()
    {
        if (await IsInstalled())
            return RedirectToRoute("HomePage");

        //a visitor without the code must not stop the installation of the owner
        if (SetupCodeRequired)
            return RedirectToAction("Index", "Install");

        //stop application
        _applicationLifetime.StopApplication();

        //Redirect to home page
        return RedirectToRoute("HomePage");
    }

    #endregion
}