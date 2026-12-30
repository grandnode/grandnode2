using System.Reflection;
using Grand.Data;
using Grand.Domain.Common;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Plugins;
using Grand.Module.Installer.Controllers;
using Grand.Module.Installer.Interfaces;
using Grand.Module.Installer.Models;
using Grand.Module.Installer.Services;
using Grand.Module.Installer.Utilities;
using Grand.SharedKernel.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Modules.Tests.Installer;

[TestClass]
[DoNotParallelize]
public class InstallControllerTests
{
    private const string ConfiguredConnection = "mongodb://localhost:27017/configured";
    private const string PostedConnection = "mongodb://localhost:27017/posted";

    //the settings are process-wide, so every test starts from its own
    private static readonly FieldInfo InstanceField = typeof(DataSettingsManager)
        .GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!;

    private static readonly PropertyInfo StateStoreProperty = typeof(PluginManager)
        .GetProperty(nameof(PluginManager.StateStore), BindingFlags.Public | BindingFlags.Static)!;

    private readonly object? _previousSettings;
    private readonly object? _previousStateStore = StateStoreProperty.GetValue(null);
    private readonly Mock<IDatabaseContext> _databaseMock = new();
    private readonly CompletedResponse _response = new();
    private readonly Mock<IDatabaseFactoryContext> _databaseFactoryMock = new();
    private readonly Mock<IInstallationService> _installationServiceMock = new();
    private readonly Mock<IInstallationLocalizedService> _localizedServiceMock = new();
    private readonly Mock<IHostApplicationLifetime> _applicationLifetimeMock = new();
    private readonly Mock<IRepository<GrandNodeVersion>> _versionRepositoryMock = new();

    public InstallControllerTests()
    {
        _previousSettings = InstanceField.GetValue(null);
        InstanceField.SetValue(null, null);
        DataSettingsManager.Initialize(Path.Join(Path.GetTempPath(), $"{Guid.NewGuid()}.cfg"));

        //an installed database ends the post before anything is written
        _databaseMock.Setup(x => x.DatabaseExist()).ReturnsAsync(true);
        _databaseMock.Setup(x => x.GetTableNames()).ReturnsAsync([nameof(GrandNodeVersion)]);
        _databaseFactoryMock.Setup(x => x.GetDatabaseContext(It.IsAny<string>(), It.IsAny<DbProvider?>()))
            .Returns(_databaseMock.Object);

        var english = new InstallationLanguage { Code = "en", Name = "English", IsDefault = true };
        var polish = new InstallationLanguage { Code = "pl", Name = "Polski" };
        _localizedServiceMock.Setup(x => x.GetAvailableLanguages()).Returns([english, polish]);
        _localizedServiceMock.Setup(x => x.GetCurrentLanguage(It.IsAny<string>()))
            .Returns((string? code) => code == "pl" ? polish : english);
        _localizedServiceMock.Setup(x => x.GetResource(It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string? _, string name) => name);
        _localizedServiceMock.Setup(x => x.GetAvailableCollations()).Returns([
            new InstallationCollation { Name = "English", Value = "en" },
            new InstallationCollation { Name = "Polish", Value = "pl" }
        ]);
    }

    [TestCleanup]
    public void Cleanup()
    {
        InstanceField.SetValue(null, _previousSettings);
        StateStoreProperty.SetValue(null, _previousStateStore);
    }

    private InstallController CreateController(string? configuredConnection, DbProvider configuredProvider = DbProvider.MongoDB,
        string? language = null, string? setupCode = null, string? restartAfterInstall = null)
    {
        //what StartupBase does with the configured connection
        if (configuredConnection != null)
            DataSettingsManager.Instance.LoadDataSettings(new DataSettings
                { ConnectionString = configuredConnection, DbProvider = configuredProvider });

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            [SettingsConstants.ConnectionStrings] = configuredConnection,
            [SettingsConstants.InstallerSetupCode] = setupCode,
            [SettingsConstants.InstallerRestartAfterInstall] = restartAfterInstall
        }).Build();

        var httpContext = new DefaultHttpContext {
            RequestServices = new ServiceCollection()
                .AddSingleton(_localizedServiceMock.Object)
                .AddSingleton(_databaseFactoryMock.Object)
                .AddSingleton(_installationServiceMock.Object)
                .AddSingleton(_versionRepositoryMock.Object)
                .BuildServiceProvider()
        };
        httpContext.Features.Set<IHttpResponseFeature>(_response);
        if (language != null)
            httpContext.Request.Headers.AcceptLanguage = language;

        return new InstallController(new Mock<ICacheBase>().Object, _applicationLifetimeMock.Object,
            new DatabaseConfig(), configuration, NullLogger<InstallController>.Instance) {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            Url = new Mock<IUrlHelper>().Object,
            TempData = new Mock<ITempDataDictionary>().Object
        };
    }

    private static InstallModel PostedModel(DbProvider provider = DbProvider.MongoDB)
    {
        return new InstallModel {
            AdminEmail = "admin@example.com",
            AdminPassword = "password",
            ConfirmPassword = "password",
            DataProvider = provider,
            ConnectionInfo = true,
            DatabaseConnectionString = PostedConnection
        };
    }

    private static InstallModel Model(IActionResult result)
    {
        return (InstallModel)((ViewResult)result).Model!;
    }

    private static List<string> Errors(InstallController controller)
    {
        return controller.ModelState.Values.SelectMany(x => x.Errors).Select(x => x.ErrorMessage).ToList();
    }

    [TestMethod]
    public async Task Index_WhenConnectionNotConfigured_AsksForTheConnection()
    {
        var model = Model(await CreateController(null).Index());

        Assert.IsFalse(model.SkipConnection);
        Assert.IsNull(model.Collation);
        Assert.AreEqual("en", model.AvailableCollation.Single(x => x.Selected).Value);
        Assert.HasCount(4, model.AvailableProviders);
    }

    [TestMethod]
    [DataRow("en", "en")]
    [DataRow("pl", "pl")]
    [DataRow("de", "en")]
    public async Task Index_WhenConnectionConfigured_SkipsTheConnectionAndTakesTheCollationOfTheLanguage(string language,
        string collation)
    {
        var model = Model(await CreateController(ConfiguredConnection, language: language).Index());

        Assert.IsTrue(model.SkipConnection);
        Assert.AreEqual(collation, model.Collation);
    }

    [TestMethod]
    public async Task IndexPost_WhenConnectionNotConfigured_UsesThePostedConnectionAndProvider()
    {
        var controller = CreateController(null);

        var model = Model(await controller.Index(PostedModel(DbProvider.CosmosDB)));

        Assert.AreEqual(DbProvider.CosmosDB, model.DataProvider);
        _databaseFactoryMock.Verify(x => x.GetDatabaseContext(PostedConnection, DbProvider.MongoDB), Times.Once);
        CollectionAssert.AreEqual(new[] { "AlreadyInstalled" }, Errors(controller));
    }

    [TestMethod]
    public async Task IndexPost_WhenConnectionNotConfigured_RefusesLiteDbThatIsOff()
    {
        var controller = CreateController(null);

        await controller.Index(PostedModel(DbProvider.LiteDB));

        CollectionAssert.Contains(Errors(controller), "UseLiteDbEnable");
    }

    [TestMethod]
    public async Task IndexPost_WhenConnectionConfigured_IgnoresThePostedConnectionAndProvider()
    {
        var controller = CreateController(ConfiguredConnection, DbProvider.DocumentDB);

        var model = Model(await controller.Index(PostedModel(DbProvider.LiteDB)));

        Assert.AreEqual(DbProvider.DocumentDB, model.DataProvider);
        _databaseFactoryMock.Verify(x => x.GetDatabaseContext(ConfiguredConnection, DbProvider.MongoDB), Times.Once);
        CollectionAssert.AreEqual(new[] { "AlreadyInstalled" }, Errors(controller));
    }

    [TestMethod]
    public async Task IndexPost_WhenConnectionConfigured_KeepsAPostedCollation()
    {
        var posted = PostedModel();
        posted.Collation = "pl";

        var model = Model(await CreateController(ConfiguredConnection).Index(posted));

        Assert.AreEqual("pl", model.Collation);
    }

    //the version the installation writes to the database
    private void DatabaseHoldsAnInstallation()
    {
        _versionRepositoryMock.Setup(x => x.FirstOrDefaultAsync(It.IsAny<IQueryable<GrandNodeVersion>>(),
            It.IsAny<CancellationToken>())).ReturnsAsync(new GrandNodeVersion());
    }

    private static string LanguageCookie(InstallController controller)
    {
        return controller.Response.Headers.SetCookie.ToString();
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(ConfiguredConnection)]
    public async Task ChangeLanguage_WhenNotInstalled_KeepsTheLanguageAndReturnsToTheForm(string? configuredConnection)
    {
        var controller = CreateController(configuredConnection);

        var result = await controller.ChangeLanguage("pl");

        Assert.AreEqual("Index", ((RedirectToActionResult)result).ActionName);
        Assert.Contains(".Grand.installation.lang=pl", LanguageCookie(controller));
    }

    [TestMethod]
    public async Task ChangeLanguage_WhenInstalled_GoesToTheHomePage()
    {
        DatabaseHoldsAnInstallation();
        var controller = CreateController(ConfiguredConnection);

        var result = await controller.ChangeLanguage("pl");

        Assert.AreEqual("HomePage", ((RedirectToRouteResult)result).RouteName);
        Assert.AreEqual("", LanguageCookie(controller));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(ConfiguredConnection)]
    public async Task RestartInstall_WhenNotInstalled_StopsTheApplication(string? configuredConnection)
    {
        await CreateController(configuredConnection).RestartInstall();

        _applicationLifetimeMock.Verify(x => x.StopApplication(), Times.Once);
    }

    [TestMethod]
    public async Task RestartInstall_WhenInstalled_LeavesTheApplicationRunning()
    {
        DatabaseHoldsAnInstallation();

        await CreateController(ConfiguredConnection).RestartInstall();

        _applicationLifetimeMock.Verify(x => x.StopApplication(), Times.Never);
    }

    [TestMethod]
    [DataRow(null, false)]
    [DataRow("", false)]
    [DataRow("k7Qp-42", true)]
    public async Task Index_AsksForTheSetupCodeOnlyWhenItIsConfigured(string? setupCode, bool required)
    {
        var model = Model(await CreateController(null, setupCode: setupCode).Index());

        Assert.AreEqual(required, model.SetupCodeRequired);
        Assert.IsNull(model.SetupCode);
    }

    //the connection is not tried either: without the code nobody may use the form to reach other servers
    [TestMethod]
    [DataRow(null, null)]
    [DataRow(null, "K7QP-42")]
    [DataRow(ConfiguredConnection, null)]
    [DataRow(ConfiguredConnection, "wrong")]
    public async Task IndexPost_WhenTheSetupCodeIsWrong_StopsBeforeTheDatabase(string? configuredConnection, string? posted)
    {
        var controller = CreateController(configuredConnection, setupCode: "k7Qp-42");
        var model = PostedModel();
        model.SetupCode = posted;

        Assert.IsTrue(Model(await controller.Index(model)).SetupCodeRequired);

        CollectionAssert.AreEqual(new[] { "SetupCodeWrong" }, Errors(controller));
        _databaseFactoryMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow("k7Qp-42")]
    [DataRow(" k7Qp-42 ")]
    public async Task IndexPost_WhenTheSetupCodeIsRight_GoesOnToTheDatabase(string posted)
    {
        var controller = CreateController(ConfiguredConnection, setupCode: "k7Qp-42\n");
        var model = PostedModel();
        model.SetupCode = posted;

        await controller.Index(model);

        CollectionAssert.AreEqual(new[] { "AlreadyInstalled" }, Errors(controller));
    }

    [TestMethod]
    public async Task RestartInstall_WhenTheSetupCodeIsConfigured_LeavesTheApplicationRunning()
    {
        var result = await CreateController(ConfiguredConnection, setupCode: "k7Qp-42").RestartInstall();

        Assert.AreEqual("Index", (result as RedirectToActionResult)?.ActionName);
        _applicationLifetimeMock.Verify(x => x.StopApplication(), Times.Never);
    }

    private void DatabaseIsEmpty()
    {
        _databaseMock.Setup(x => x.DatabaseExist()).ReturnsAsync(false);
        StateStoreProperty.SetValue(null, new Mock<IPluginStateStore>().Object);
        PluginPaths.Initialize(Path.Join(Path.GetTempPath(), $"{Guid.NewGuid()}.cfg"));
    }

    //the page has to reach the browser first
    [TestMethod]
    public async Task IndexPost_WhenRestartIsConfigured_StopsTheApplicationOnceThePageIsSent()
    {
        DatabaseIsEmpty();

        var model = Model(await CreateController(ConfiguredConnection, restartAfterInstall: "true").Index(PostedModel()));

        Assert.IsTrue(model.Installed);
        Assert.IsTrue(model.Restarting);
        _applicationLifetimeMock.Verify(x => x.StopApplication(), Times.Never);

        await _response.Complete();
        _applicationLifetimeMock.Verify(x => x.StopApplication(), Times.Once);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("false")]
    public async Task IndexPost_WhenRestartIsNotConfigured_LeavesTheApplicationRunning(string? restartAfterInstall)
    {
        DatabaseIsEmpty();
        var controller = CreateController(ConfiguredConnection, restartAfterInstall: restartAfterInstall);

        var model = Model(await controller.Index(PostedModel()));
        await _response.Complete();

        Assert.IsTrue(model.Installed);
        Assert.IsFalse(model.Restarting);
        _applicationLifetimeMock.Verify(x => x.StopApplication(), Times.Never);
    }

    [TestMethod]
    public async Task IndexPost_WhenTheInstallationFails_LeavesTheApplicationRunning()
    {
        DatabaseIsEmpty();
        _installationServiceMock.SetReturnsDefault(Task.FromException(new InvalidOperationException("failed")));
        var controller = CreateController(ConfiguredConnection, restartAfterInstall: "true");

        var model = Model(await controller.Index(PostedModel()));
        await _response.Complete();

        Assert.IsFalse(model.Installed);
        CollectionAssert.AreEqual(new[] { "SetupFailed" }, Errors(controller));
        _applicationLifetimeMock.Verify(x => x.StopApplication(), Times.Never);
    }

    [TestMethod]
    public async Task IndexPost_AfterAnUnfinishedInstallation_InstallsAgain()
    {
        DatabaseIsEmpty();
        _databaseMock.Setup(x => x.DatabaseExist()).ReturnsAsync(true);
        _databaseMock.Setup(x => x.GetTableNames()).ReturnsAsync([nameof(GrandNodeVersion), nameof(InstallationMark)]);

        var model = Model(await CreateController(ConfiguredConnection).Index(PostedModel()));

        Assert.IsTrue(model.Installed);
    }

    //a proxy may give up on the first request, and its visitor sends the form again
    [TestMethod]
    public async Task IndexPost_WhileAnInstallationRuns_DoesNotStartAnother()
    {
        DatabaseIsEmpty();
        var installation = new TaskCompletionSource();
        _installationServiceMock.SetReturnsDefault<Task>(installation.Task);
        var first = CreateController(ConfiguredConnection).Index(PostedModel());
        var controller = CreateController(ConfiguredConnection);

        var second = controller.Index(PostedModel());
        installation.SetResult();

        Assert.IsFalse(Model(await second).Installed);
        CollectionAssert.AreEqual(new[] { "InstallationRunning" }, Errors(controller));
        Assert.IsTrue(Model(await first).Installed);
        Assert.HasCount(1, _installationServiceMock.Invocations);

        //the next one is free to start
        Assert.IsTrue(Model(await CreateController(ConfiguredConnection).Index(PostedModel())).Installed);
    }

    //the default response feature drops the callbacks
    private sealed class CompletedResponse : HttpResponseFeature
    {
        private readonly List<Func<Task>> _callbacks = [];

        public override void OnCompleted(Func<object, Task> callback, object state)
        {
            _callbacks.Add(() => callback(state));
        }

        public async Task Complete()
        {
            foreach (var callback in _callbacks)
                await callback();
        }
    }
}
