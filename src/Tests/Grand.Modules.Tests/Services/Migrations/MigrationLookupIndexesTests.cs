using Grand.Data;
using Grand.Data.LiteDb;
using Grand.Data.Tests;
using Grand.Domain;
using Grand.Domain.Common;
using Grand.Domain.Media;
using Grand.Domain.Messages;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Module.Migration.Migrations._2._5;
using LiteDB;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Modules.Tests.Services.Migrations;

[TestClass]
public class MigrationLookupIndexesTests
{
    private readonly LiteDatabase _database = new(new MemoryStream());
    private readonly Mock<IDatabaseContext> _context = new();

    [TestCleanup]
    public void Cleanup() => _database.Dispose();

    [TestMethod]
    public async Task UpgradeProcess_CreatesNonUniqueIndexes()
    {
        await using var serviceProvider = Services(_context.Object);

        Assert.IsTrue(await new MigrationLookupIndexes().UpgradeProcess(serviceProvider));

        VerifyCreated<QueuedEmail>("SentOnUtc_1_PriorityId_-1_CreatedOnUtc_1");
        VerifyCreated<Order>("OrderGuid_1");
        VerifyCreated<PaymentTransaction>("OrderGuid_1");
        VerifyCreated<SearchTerm>("Keyword_1_StoreId_1");
        VerifyCreated<GiftVoucher>("Code_1");
        VerifyCreated<Download>("DownloadGuid_1");
        _context.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task UpgradeProcess_IndexFails_ReturnsFalse()
    {
        _context.Setup(x => x.CreateIndex(It.IsAny<IRepository<Order>>(), It.IsAny<OrderBuilder<Order>>(),
            "OrderGuid_1", false)).ThrowsAsync(new InvalidOperationException());
        await using var serviceProvider = Services(_context.Object);

        Assert.IsFalse(await new MigrationLookupIndexes().UpgradeProcess(serviceProvider));
    }

    [TestMethod]
    public async Task UpgradeProcess_LiteDb_StillSavesAKeywordLongerThanItsIndexKey()
    {
        await using var serviceProvider = Services(new LiteDBContext(_database));
        var repository = serviceProvider.GetRequiredService<IRepository<SearchTerm>>();
        await repository.InsertAsync(new SearchTerm { Keyword = new string('a', 2000) });

        Assert.IsTrue(await new MigrationLookupIndexes().UpgradeProcess(serviceProvider));

        await repository.InsertAsync(new SearchTerm { Keyword = new string('b', 2000) });
        Assert.AreEqual(2, repository.Table.Count());
    }

    private ServiceProvider Services(IDatabaseContext context)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_database);
        services.AddSingleton<IAuditInfoProvider, AuditInfoProvider>();
        services.AddSingleton(typeof(IRepository<>), typeof(LiteDBRepository<>));
        services.AddSingleton(context);
        services.AddSingleton<ILogger<MigrationLookupIndexes>>(NullLogger<MigrationLookupIndexes>.Instance);
        return services.BuildServiceProvider();
    }

    private void VerifyCreated<T>(string indexName) where T : BaseEntity
    {
        _context.Verify(x => x.CreateIndex(It.IsAny<IRepository<T>>(), It.IsAny<OrderBuilder<T>>(), indexName, false),
            Times.Once);
    }
}
