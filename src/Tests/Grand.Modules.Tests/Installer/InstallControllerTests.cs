using System.Reflection;
using Grand.Data;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Configuration;
using Grand.Module.Installer.Controllers;
using Grand.Module.Installer.Interfaces;
using Grand.Module.Installer.Models;
using Grand.Module.Installer.Utilities;
using Grand.SharedKernel.Extensions;
using Microsoft.AspNetCore.Http;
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

    private readonly object? _previousSettings;
    private readonly Mock<IDatabaseFactoryContext> _databaseFactoryMock = new();
    private readonly Mock<IInstallationService> _installationServiceMock = new();
    private readonly Mock<IInstallationLocalizedService> _localizedServiceMock = new();

    public InstallControllerTests()
    {
        _previousSettings = InstanceField.GetValue(null);
        InstanceField.SetValue(null, null);
        DataSettingsManager.Initialize(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.cfg"));

        //an installed database ends the post before anything is written
        var databaseMock = new Mock<IDatabaseContext>();
        databaseMock.Setup(x => x.DatabaseExist()).ReturnsAsync(true);
        _databaseFactoryMock.Setup(x => x.GetDatabaseContext(It.IsAny<string>(), It.IsAny<DbProvider?>()))
            .Returns(databaseMock.Object);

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
    }

    private InstallController CreateController(string? configuredConnection, DbProvider configuredProvider = DbProvider.MongoDB,
        string? language = null)
    {
        //what StartupBase does with the configured connection
        if (configuredConnection != null)
            DataSettingsManager.Instance.LoadDataSettings(new DataSettings
                { ConnectionString = configuredConnection, DbProvider = configuredProvider });

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            [SettingsConstants.ConnectionStrings] = configuredConnection
        }).Build();

        var httpContext = new DefaultHttpContext {
            RequestServices = new ServiceCollection()
                .AddSingleton(_localizedServiceMock.Object)
                .AddSingleton(_databaseFactoryMock.Object)
                .AddSingleton(_installationServiceMock.Object)
                .BuildServiceProvider()
        };
        if (language != null)
            httpContext.Request.Headers.AcceptLanguage = language;

        return new InstallController(new Mock<ICacheBase>().Object, new Mock<IHostApplicationLifetime>().Object,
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
}
