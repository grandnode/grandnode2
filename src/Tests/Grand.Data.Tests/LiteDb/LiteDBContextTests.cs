using Grand.Data.Inventory;
using Grand.Data.LiteDb;
using Grand.Domain.Catalog;
using LiteDB;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Data.Tests.LiteDb;

[TestClass]
public class LiteDBContextTests
{
    private LiteDatabase _database;
    private LiteDBRepository<SampleCollection> _repository;
    private LiteDBContext _context;

    public LiteDBContextTests()
    {
        _database = new LiteDatabase(new MemoryStream());
        _repository = new LiteDBRepository<SampleCollection>(_database, new AuditInfoProvider());
        _context = new LiteDBContext(_database);
    }

    [TestCleanup]
    public void Cleanup() => _database.Dispose();

    [TestMethod]
    public async Task CreateIndex_SameSpecTwice_DoesNotThrow()
    {
        var keys = OrderBuilder<SampleCollection>.Create().Ascending(x => x.Count);

        await _context.CreateIndex(_repository, keys, "Count", true);
        await _context.CreateIndex(_repository, keys, "Count", true);

        await _repository.InsertAsync(new SampleCollection { Count = 7 });
        Assert.ThrowsExactly<LiteException>(() =>
            _database.GetCollection<SampleCollection>().Insert(new SampleCollection { Id = "2", Count = 7 }));
    }

    [TestMethod]
    public async Task CreateIndex_UniqueOnDuplicates_Throws()
    {
        await _repository.InsertAsync(new SampleCollection { Count = 7 });
        await _repository.InsertAsync(new SampleCollection { Count = 7 });

        await Assert.ThrowsExactlyAsync<LiteException>(() =>
            _context.CreateIndex(_repository, OrderBuilder<SampleCollection>.Create().Ascending(x => x.Count), "Count",
                true));
    }

    [TestMethod]
    public async Task CreateIndex_CompositeUnique_RejectsOnlyTheWholeKey()
    {
        await _context.CreateIndex(_repository,
            OrderBuilder<SampleCollection>.Create().Ascending(x => x.Name).Ascending(x => x.Count),
            "Name_Count", true);

        await _repository.InsertAsync(new SampleCollection { Name = "A", Count = 1 });
        await _repository.InsertAsync(new SampleCollection { Name = "A", Count = 2 });
        await _repository.InsertAsync(new SampleCollection { Name = "B", Count = 1 });
        //a missing value is a part of the key like any other
        await _repository.InsertAsync(new SampleCollection { Name = null, Count = 1 });
        await _repository.InsertAsync(new SampleCollection { Name = null, Count = 2 });

        Assert.ThrowsExactly<LiteException>(() =>
            _database.GetCollection<SampleCollection>().Insert(new SampleCollection { Name = "A", Count = 1 }));
        Assert.ThrowsExactly<LiteException>(() =>
            _database.GetCollection<SampleCollection>().Insert(new SampleCollection { Name = null, Count = 1 }));
        Assert.AreEqual(5, _repository.Table.Count());
    }

    [TestMethod]
    public async Task CreateIndex_CompositeUniqueOnDuplicates_Throws()
    {
        await _repository.InsertAsync(new SampleCollection { Name = "A", Count = 7 });
        await _repository.InsertAsync(new SampleCollection { Name = "A", Count = 7 });

        await Assert.ThrowsExactlyAsync<LiteException>(() =>
            _context.CreateIndex(_repository,
                OrderBuilder<SampleCollection>.Create().Ascending(x => x.Name).Ascending(x => x.Count),
                "Name_Count", true));
    }

    [TestMethod]
    public async Task CreateIndex_CompositeUnique_LeavesEachFieldNonUnique()
    {
        await _context.CreateIndex(_repository,
            OrderBuilder<SampleCollection>.Create().Ascending(x => x.Name).Ascending(x => x.Count),
            "Name_Count", true);
        //the same field indexed on its own afterwards, as the single-field lookups do
        await _context.CreateIndex(_repository, OrderBuilder<SampleCollection>.Create().Ascending(x => x.Count),
            "Count");

        await _repository.InsertAsync(new SampleCollection { Name = "A", Count = 1 });
        await _repository.InsertAsync(new SampleCollection { Name = "B", Count = 1 });

        Assert.AreEqual(2, _repository.Table.Count(x => x.Count == 1));
    }

    [TestMethod]
    public async Task CreateIndex_UniqueWithFieldGivenByName_ThrowsAndLeavesNoUniqueIndex()
    {
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            _context.CreateIndex(_repository,
                OrderBuilder<SampleCollection>.Create().Ascending(x => x.Count).Ascending("Category.Name"),
                "Count_CategoryName", true));

        await _repository.InsertAsync(new SampleCollection { Count = 1 });
        await _repository.InsertAsync(new SampleCollection { Count = 1 });
        Assert.AreEqual(2, _repository.Table.Count(x => x.Count == 1));
    }

    [TestMethod]
    public async Task CreateIndex_NonUniqueWithFieldGivenByName_IndexesTheOtherFields()
    {
        await _context.CreateIndex(_repository,
            OrderBuilder<SampleCollection>.Create().Ascending(x => x.Count).Ascending("Category.Name"),
            "Count_CategoryName");

        await _repository.InsertAsync(new SampleCollection { Count = 1 });
        await _repository.InsertAsync(new SampleCollection { Count = 1 });
        Assert.IsTrue(_database.GetCollection("$indexes").Find("$.collection = 'SampleCollection'")
            .Any(x => x["name"] == "Count" && !x["unique"].AsBoolean));
    }

    [TestMethod]
    public async Task InventoryIndexes_AllowManyNumbersPerProductAndYear()
    {
        var journal = new LiteDBRepository<InventoryJournal>(_database, new AuditInfoProvider());
        var documents = new LiteDBRepository<InventoryDocument>(_database, new AuditInfoProvider());
        var batches = new LiteDBRepository<ProductBatch>(_database, new AuditInfoProvider());
        var serialNumbers = new LiteDBRepository<ProductSerialNumber>(_database, new AuditInfoProvider());
        await InventoryIndexes.Create(_context, journal, documents);
        await InventoryIndexes.CreateUnitIndexes(_context, batches, serialNumbers, journal);

        await documents.InsertAsync(new InventoryDocument
            { DocumentTypeId = InventoryDocumentType.Receipt, Year = 2026, Sequence = 1 });
        await documents.InsertAsync(new InventoryDocument
            { DocumentTypeId = InventoryDocumentType.Receipt, Year = 2026, Sequence = 2 });
        await batches.InsertAsync(new ProductBatch { ProductId = "p1", WarehouseId = "w1", NumberKey = "LOT1" });
        await batches.InsertAsync(new ProductBatch { ProductId = "p1", WarehouseId = "w1", NumberKey = "LOT2" });
        await serialNumbers.InsertAsync(new ProductSerialNumber { ProductId = "p1", NumberKey = "SN1" });
        await serialNumbers.InsertAsync(new ProductSerialNumber { ProductId = "p1", NumberKey = "SN2" });

        Assert.ThrowsExactly<LiteException>(() => _database.GetCollection<InventoryDocument>().Insert(
            new InventoryDocument { DocumentTypeId = InventoryDocumentType.Receipt, Year = 2026, Sequence = 2 }));
        Assert.ThrowsExactly<LiteException>(() => _database.GetCollection<ProductBatch>().Insert(
            new ProductBatch { ProductId = "p1", WarehouseId = "w1", NumberKey = "LOT2" }));
        Assert.ThrowsExactly<LiteException>(() => _database.GetCollection<ProductSerialNumber>().Insert(
            new ProductSerialNumber { ProductId = "p1", NumberKey = "SN2" }));
    }

    [TestMethod]
    public async Task DeleteIndex_NoSuchIndex_DoesNotThrow()
    {
        await _repository.InsertAsync(new SampleCollection { Count = 1 });

        await _context.DeleteIndex(_repository, "Count");
    }

    [TestMethod]
    public async Task TextIndex_NotSupported_SearchKeepsTheTable()
    {
        await _repository.InsertAsync(new SampleCollection { Name = "Smartphone" });

        await _context.CreateTextIndex(_repository, ["Name"], "Name_Text");

        Assert.AreEqual(1, _context.TextSearch(_repository, "phone").Count());
    }

    [TestMethod]
    public async Task GetTableNames_ListsTheCollections()
    {
        Assert.IsEmpty(await _context.GetTableNames());

        await _repository.InsertAsync(new SampleCollection { Count = 1 });

        CollectionAssert.AreEqual(new[] { nameof(SampleCollection) }, (await _context.GetTableNames()).ToArray());
    }
}
