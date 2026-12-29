using Grand.Data;
using Grand.Data.LiteDb;
using Grand.Data.Tests;
using Grand.Domain.Audit;
using Grand.Domain.Common;
using Grand.Domain.Stores;
using Grand.Module.Installer.Services;
using Grand.SharedKernel;
using LiteDB;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Modules.Tests.Installer;

[TestClass]
public class UnfinishedInstallationTests
{
    private readonly LiteDatabase _database = new(new MemoryStream());
    private readonly LiteDBContext _dbContext;

    public UnfinishedInstallationTests()
    {
        _dbContext = new LiteDBContext(_database);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _database.Dispose();
    }

    private LiteDBRepository<T> Repository<T>() where T : Grand.Domain.BaseEntity
    {
        return new LiteDBRepository<T>(_database, new AuditInfoProvider());
    }

    private Task Start()
    {
        return UnfinishedInstallation.Start(_dbContext, Repository<InstallationMark>());
    }

    [TestMethod]
    public async Task IsLeftIn_FromTheStartToTheFinish()
    {
        Assert.IsFalse(await UnfinishedInstallation.IsLeftIn(_dbContext));

        await Start();
        Assert.IsTrue(await UnfinishedInstallation.IsLeftIn(_dbContext));

        await UnfinishedInstallation.Finish(_dbContext);
        Assert.IsFalse(await UnfinishedInstallation.IsLeftIn(_dbContext));
    }

    [TestMethod]
    public async Task Start_AfterAnUnfinishedInstallation_RemovesOnlyItsTables()
    {
        await Start();
        await Repository<Store>().InsertAsync(new Store { Name = "Half" });
        await Repository<AuditEntry>().InsertAsync(new AuditEntry());
        _database.GetCollection("PluginState").Insert(new BsonDocument { ["_id"] = "plugin" });

        await Start();

        CollectionAssert.AreEquivalent(new[] { nameof(InstallationMark), "PluginState" },
            (await _dbContext.GetTableNames()).ToArray());
    }

    //an installed store without its version, or a shop of another application in the same database
    [TestMethod]
    public async Task Start_WhenTheTablesAreNotOfAnUnfinishedInstallation_LeavesThem()
    {
        await Repository<Store>().InsertAsync(new Store { Name = "Mine" });

        await Assert.ThrowsExactlyAsync<GrandException>(Start);

        Assert.AreEqual("Mine", Repository<Store>().Table.Single().Name);
        Assert.IsFalse(await UnfinishedInstallation.IsLeftIn(_dbContext));
    }

    [TestMethod]
    public async Task Start_AfterAFinishedInstallation_LeavesTheStore()
    {
        await Start();
        await Repository<Store>().InsertAsync(new Store { Name = "Mine" });
        await UnfinishedInstallation.Finish(_dbContext);
        await Repository<GrandNodeVersion>().InsertAsync(new GrandNodeVersion());

        await Assert.ThrowsExactlyAsync<GrandException>(Start);

        Assert.AreEqual("Mine", Repository<Store>().Table.Single().Name);
    }
}
