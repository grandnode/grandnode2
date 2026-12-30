using Grand.Data;
using Grand.Data.Tests.LiteDb;
using Grand.Domain.Configuration;
using Grand.Domain.Messages;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Module.Installer.Services.MessageTemplates;
using Grand.Module.Migration.Migrations._2._5;
using Grand.Modules.Tests.Installer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Text.RegularExpressions;

namespace Grand.Modules.Tests.Services.Migrations;

[TestClass]
public class MigrationContractWithdrawalTemplatesTests
{
    private static readonly string[] Names =
        ["ContractWithdrawalLink.CustomerNotification", "ContractWithdrawal.CustomerNotification"];

    private readonly Mock<ICacheBase> _cache;
    private readonly LiteDBRepositoryMock<EmailAccount> _emailAccounts;
    private readonly MigrationContractWithdrawalTemplates _migration;
    private readonly IServiceProvider _serviceProvider;
    private readonly LiteDBRepositoryMock<MessageTemplate> _templates;

    public MigrationContractWithdrawalTemplatesTests()
    {
        _templates = new LiteDBRepositoryMock<MessageTemplate>();
        _emailAccounts = new LiteDBRepositoryMock<EmailAccount>();
        _cache = new Mock<ICacheBase>();

        var services = new ServiceCollection();
        services.AddSingleton<IRepository<MessageTemplate>>(_templates);
        services.AddSingleton<IRepository<EmailAccount>>(_emailAccounts);
        services.AddSingleton<IRepository<Setting>>(new LiteDBRepositoryMock<Setting>());
        services.AddSingleton(_cache.Object);
        services.AddSingleton<ILogger<MigrationContractWithdrawalTemplates>>(
            NullLogger<MigrationContractWithdrawalTemplates>.Instance);
        _serviceProvider = services.BuildServiceProvider();
        _migration = new MigrationContractWithdrawalTemplates();
    }

    [TestMethod]
    public async Task Upgrade_InsertsMissing_LeavesExisting()
    {
        var account = new EmailAccount { Email = "first@example.com" };
        _emailAccounts.Insert(account);
        //the operator's own acknowledgement exists already
        _templates.Insert(new MessageTemplate { Name = Names[1], Subject = "Our subject", EmailAccountId = "own" });

        Assert.IsTrue(await _migration.UpgradeProcess(_serviceProvider));

        var link = _templates.Table.Single(x => x.Name == Names[0]);
        Assert.IsTrue(link.IsActive);
        Assert.AreEqual(account.Id, link.EmailAccountId);
        Assert.AreEqual("Our subject", _templates.Table.Single(x => x.Name == Names[1]).Subject);
        _cache.Verify(x => x.RemoveByPrefix(CacheKey.MESSAGETEMPLATES_PATTERN_KEY, It.IsAny<bool>()), Times.Once);

        //a second run adds nothing
        Assert.IsTrue(await _migration.UpgradeProcess(_serviceProvider));

        Assert.AreEqual(2, _templates.Table.Count());
    }

    [TestMethod]
    public async Task Upgrade_RepositoryFails_ReturnsFalseWithoutThrowing()
    {
        var failing = new Mock<IRepository<MessageTemplate>>();
        failing.SetupGet(x => x.Table).Throws(new InvalidOperationException("db"));
        var services = new ServiceCollection();
        services.AddSingleton(failing.Object);
        services.AddSingleton<IRepository<EmailAccount>>(_emailAccounts);
        services.AddSingleton<IRepository<Setting>>(new LiteDBRepositoryMock<Setting>());
        services.AddSingleton<ILogger<MigrationContractWithdrawalTemplates>>(
            NullLogger<MigrationContractWithdrawalTemplates>.Instance);

        Assert.IsFalse(await _migration.UpgradeProcess(services.BuildServiceProvider()));
    }

    [TestMethod]
    public void Templates_EqualInstallerSeed()
    {
        var seeded = MessageTemplateSeed.Build("ea");
        var migrated = MigrationContractWithdrawalTemplates.Templates("ea");

        CollectionAssert.AreEqual(Names, migrated.Select(x => x.Name).ToArray());
        foreach (var template in migrated)
        {
            var seed = seeded.Single(x => x.Name == template.Name);
            Assert.AreEqual(seed.Subject, template.Subject);
            CollectionAssert.AreEqual(MessageTemplateSeedTests.Tokens(seed.Body).ToList(),
                MessageTemplateSeedTests.Tokens(template.Body).ToList());
            Assert.AreEqual(Normalize(seed.Body), Normalize(template.Body));
        }
    }

    private static string Normalize(string body)
    {
        return Regex.Replace(body, @"\s+", " ");
    }
}
