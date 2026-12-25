using Grand.Data;
using Grand.Data.LiteDb;
using Grand.Data.Tests;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Domain.Shipping;
using Grand.Module.Installer.Services;
using Grand.SharedKernel;
using LiteDB;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Modules.Tests.Installer;

/// <summary>
///     A new LiteDB installation gets the unique indexes too: the order, shipment and return numbers are the highest
///     one plus one, so only the index stops two concurrent requests from saving the same number.
/// </summary>
[TestClass]
public class UniqueIndexesTests
{
    private readonly LiteDatabase _database;
    private readonly ServiceProvider _serviceProvider;

    public UniqueIndexesTests()
    {
        _database = new LiteDatabase(new MemoryStream());
        var services = new ServiceCollection();
        services.AddSingleton(_database);
        services.AddSingleton<IAuditInfoProvider, AuditInfoProvider>();
        services.AddSingleton(typeof(IRepository<>), typeof(LiteDBRepository<>));
        _serviceProvider = services.BuildServiceProvider();
    }

    [TestInitialize]
    public Task Init() => UniqueIndexes.Create(new LiteDBContext(_database), _serviceProvider);

    [TestCleanup]
    public void Cleanup()
    {
        _serviceProvider.Dispose();
        _database.Dispose();
    }

    [TestMethod]
    public async Task OrderNumber_RejectsADuplicate()
    {
        var repository = _serviceProvider.GetRequiredService<IRepository<Order>>();
        await repository.InsertAsync(new Order { OrderNumber = 1 });

        await Assert.ThrowsExactlyAsync<DuplicateKeyGrandException>(() =>
            repository.InsertAsync(new Order { OrderNumber = 1 }));
    }

    [TestMethod]
    public async Task ShipmentNumber_RejectsADuplicate()
    {
        var repository = _serviceProvider.GetRequiredService<IRepository<Shipment>>();
        await repository.InsertAsync(new Shipment { ShipmentNumber = 1 });

        await Assert.ThrowsExactlyAsync<DuplicateKeyGrandException>(() =>
            repository.InsertAsync(new Shipment { ShipmentNumber = 1 }));
    }

    [TestMethod]
    public async Task ReturnNumber_RejectsADuplicate()
    {
        var repository = _serviceProvider.GetRequiredService<IRepository<MerchandiseReturn>>();
        await repository.InsertAsync(new MerchandiseReturn { ReturnNumber = 1 });

        await Assert.ThrowsExactlyAsync<DuplicateKeyGrandException>(() =>
            repository.InsertAsync(new MerchandiseReturn { ReturnNumber = 1 }));
    }

    [TestMethod]
    public async Task CustomerGuid_RejectsADuplicate()
    {
        var repository = _serviceProvider.GetRequiredService<IRepository<Customer>>();
        var guid = Guid.NewGuid();
        await repository.InsertAsync(new Customer { CustomerGuid = guid });

        await Assert.ThrowsExactlyAsync<DuplicateKeyGrandException>(() =>
            repository.InsertAsync(new Customer { CustomerGuid = guid }));
    }

    [TestMethod]
    public async Task CompoundKey_RejectsOnlyTheSamePair()
    {
        var repository = _serviceProvider.GetRequiredService<IRepository<CustomerProduct>>();
        await repository.InsertAsync(new CustomerProduct { CustomerId = "c1", ProductId = "p1" });
        await repository.InsertAsync(new CustomerProduct { CustomerId = "c1", ProductId = "p2" });

        await Assert.ThrowsExactlyAsync<DuplicateKeyGrandException>(() =>
            repository.InsertAsync(new CustomerProduct { CustomerId = "c1", ProductId = "p1" }));
    }
}
