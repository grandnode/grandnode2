using Grand.Business.Core.Utilities.Catalog;
using Grand.Data;
using Grand.Data.LiteDb;
using Grand.Data.Tests;
using Grand.Domain.Catalog;
using Grand.Domain.Shipping;
using Grand.Module.Migration.Migrations._2._5;
using LiteDB;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Modules.Tests.Services.Migrations;

[TestClass]
public class MigrationInventoryLedgerTests
{
    private LiteDatabase _database;
    private InterceptedJournal _journal;
    private LiteDBRepository<Product> _products;
    private LiteDBRepository<Warehouse> _warehouses;

    public MigrationInventoryLedgerTests()
    {
        _database = new LiteDatabase(new MemoryStream());
        _products = new LiteDBRepository<Product>(_database, new AuditInfoProvider());
        _journal = new InterceptedJournal(_database, new AuditInfoProvider());
        _warehouses = new LiteDBRepository<Warehouse>(_database, new AuditInfoProvider());
    }

    [TestInitialize]
    public async Task Setup()
    {
        await _warehouses.InsertAsync(new Warehouse { Id = "w1", StoreId = "store1" });
    }

    [TestCleanup]
    public void Cleanup() => _database.Dispose();

    private async Task Migrate(IResourceLock? resourceLock = null)
    {
        await MigrationInventoryLedger.MarkLegacy(_journal);
        await MigrationInventoryLedger.OpenBalances(_products, _journal, _warehouses,
            resourceLock ?? Lock());
    }

    [TestMethod]
    public async Task Migration_MarksExistingRowsLegacy_AndWritesOpeningBalancePerBucket()
    {
        var product = new Product
            { ManageInventoryMethodId = ManageInventoryMethod.ManageStock, WarehouseId = "w1", StockQuantity = 7 };
        await _products.InsertAsync(product);
        //a shipment booked before the upgrade: it carries no movement type
        await _journal.InsertAsync(new InventoryJournal
            { ProductId = product.Id, ObjectType = "Shipment", PositionId = "item", OutQty = 3 });
        await _products.InsertAsync(new Product
            { ManageInventoryMethodId = ManageInventoryMethod.DontManageStock, StockQuantity = 5 });

        await Migrate();

        var entries = _journal.Table.ToList();
        Assert.AreEqual(InventoryMovementType.Legacy, entries.Single(x => x.ObjectType == "Shipment").MovementTypeId);
        var opening = entries.Single(x => x.MovementTypeId == InventoryMovementType.OpeningBalance);
        Assert.AreEqual(product.Id, opening.ProductId);
        Assert.AreEqual(7, opening.InQty);
        Assert.AreEqual("w1", opening.WarehouseId);
        Assert.AreEqual("store1", opening.StoreId);
        Assert.AreEqual(1, opening.StockRevision);
        Assert.AreEqual(1, _products.Table.First(x => x.Id == product.Id).StockRevision);
    }

    [TestMethod]
    public async Task Migration_MultiWarehouseWithStaleSum_RecomputesSum()
    {
        var product = new Product {
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock, UseMultipleWarehouses = true,
            StockQuantity = 99,
            ProductWarehouseInventory = {
                new ProductWarehouseInventory { WarehouseId = "w1", StockQuantity = 4 },
                new ProductWarehouseInventory { WarehouseId = "w2", StockQuantity = -1 }
            }
        };
        await _products.InsertAsync(product);

        await Migrate();

        Assert.AreEqual(3, _products.Table.First(x => x.Id == product.Id).StockQuantity);
        var openings = _journal.Table.ToList().OrderBy(x => x.WarehouseId).ToList();
        Assert.AreEqual(2, openings.Count);
        Assert.AreEqual(4, openings[0].InQty);
        Assert.AreEqual(1, openings[1].OutQty);
    }

    [TestMethod]
    public async Task Migration_MultiWarehouseWithoutRows_RecomputesSum()
    {
        await _products.InsertAsync(new Product {
            Id = "a", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, UseMultipleWarehouses = true,
            StockQuantity = 99
        });

        await Migrate();

        Assert.AreEqual(0, _products.Table.First(x => x.Id == "a").StockQuantity);
        Assert.AreEqual(0, _journal.Table.Count());
    }

    [TestMethod]
    public async Task Migration_Combinations_OneOpeningBalancePerCombination()
    {
        var product = new Product {
            ManageInventoryMethodId = ManageInventoryMethod.ManageStockByAttributes,
            ProductAttributeCombinations = {
                new ProductAttributeCombination { StockQuantity = 2 },
                new ProductAttributeCombination { StockQuantity = 5 }
            }
        };
        await _products.InsertAsync(product);

        await Migrate();

        CollectionAssert.AreEquivalent(product.ProductAttributeCombinations.Select(x => x.Id).ToArray(),
            _journal.Table.ToList().Select(x => x.CombinationId).ToArray());
        Assert.AreEqual(7, _products.Table.First(x => x.Id == product.Id).StockQuantity);
    }

    [TestMethod]
    public async Task Migration_RunTwice_WritesOpeningBalanceOnce()
    {
        await _products.InsertAsync(new Product
            { ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 7 });

        await Migrate();
        await Migrate();

        Assert.AreEqual(1, _journal.Table.Count());
    }

    [TestMethod]
    public async Task Migration_AnotherProductOfThePageSoldMeanwhile_KeepsItsStock()
    {
        await _products.InsertAsync(new Product
            { Id = "a", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 7 });
        await _products.InsertAsync(new Product
            { Id = "b", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 7 });
        //b is shipped and reserved on another instance while a is opened
        _journal.BeforeInsert = entry => entry.ProductId == "a"
            ? _products.UpdateOneAsync(x => x.Id == "b", UpdateBuilder<Product>.Create()
                .Set(x => x.StockQuantity, 5).Set(x => x.ReservedQuantity, 1))
            : Task.CompletedTask;

        await Migrate();

        var sold = _products.Table.First(x => x.Id == "b");
        Assert.AreEqual(5, sold.StockQuantity);
        Assert.AreEqual(1, sold.ReservedQuantity);
        Assert.AreEqual(5, _journal.Table.Single(x => x.ProductId == "b").InQty);
    }

    [TestMethod]
    public async Task Migration_ReservedByAWriterTakingNoLock_KeepsTheReservation()
    {
        await _products.InsertAsync(new Product {
            Id = "a", ManageInventoryMethodId = ManageInventoryMethod.ManageStockByAttributes, StockQuantity = 7,
            ProductAttributeCombinations = { new ProductAttributeCombination { Id = "c", StockQuantity = 7 } }
        });
        //an instance still on the previous version reserves without the product's lock
        _journal.BeforeInsert = _ => _products.UpdateOneAsync(x => x.Id == "a", UpdateBuilder<Product>.Create()
            .Set(x => x.ReservedQuantity, 2)
            .Set(x => x.ProductAttributeCombinations, new List<ProductAttributeCombination>
                { new() { Id = "c", StockQuantity = 7, ReservedQuantity = 2 } }));

        await Migrate();

        var product = _products.Table.First(x => x.Id == "a");
        Assert.AreEqual(2, product.ReservedQuantity);
        Assert.AreEqual(2, product.ProductAttributeCombinations.Single().ReservedQuantity);
        Assert.AreEqual(1, product.StockRevision);
    }

    [TestMethod]
    [DataRow("w1", DisplayName = "No bucket opened")]
    [DataRow("w2", DisplayName = "One bucket opened")]
    public async Task Migration_InterruptedInsideAProduct_NextRunOpensTheRest(string failingWarehouseId)
    {
        await InsertStaleTwoWarehouseProduct();
        _journal.BeforeInsert = entry => entry.WarehouseId == failingWarehouseId
            ? throw new InvalidOperationException()
            : Task.CompletedTask;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => Migrate());
        _journal.BeforeInsert = null;

        await Migrate();

        AssertTwoWarehouseProductOpened();
    }

    //w2 is added with 5 pieces after the first run, or was left out by it with 7 and then sold 2
    [TestMethod]
    [DataRow(5, 0, 1, DisplayName = "Added later: its history is complete")]
    [DataRow(0, 2, 2, DisplayName = "Left out by the first run")]
    public async Task Migration_RunAgain_OpensOnlyABucketWithoutItsWholeHistory(int inQty, int outQty, int openings)
    {
        await _products.InsertAsync(new Product {
            Id = "a", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, UseMultipleWarehouses = true,
            StockQuantity = 9, StockRevision = 2,
            ProductWarehouseInventory = {
                new ProductWarehouseInventory { WarehouseId = "w1", StockQuantity = 4 },
                new ProductWarehouseInventory { WarehouseId = "w2", StockQuantity = 5 }
            }
        });
        await _journal.InsertAsync(new InventoryJournal {
            ProductId = "a", WarehouseId = "w1", InQty = 4, StockRevision = 1,
            MovementTypeId = InventoryMovementType.OpeningBalance
        });
        await _journal.InsertAsync(new InventoryJournal {
            ProductId = "a", WarehouseId = "w2", InQty = inQty, OutQty = outQty, StockRevision = 2,
            MovementTypeId = InventoryMovementType.ManualEdit
        });

        await Migrate();

        Assert.AreEqual(openings, _journal.Table.ToList().Count(x =>
            x.MovementTypeId == InventoryMovementType.OpeningBalance));
        Assert.AreEqual(5, _journal.Table.Where(x => x.WarehouseId == "w2").Sum(x => x.InQty - x.OutQty));
    }

    [TestMethod]
    public async Task Migration_ShipmentWhoseProductWriteWasLost_StaysPendingForTheLedger()
    {
        await _products.InsertAsync(new Product {
            Id = "a", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, UseMultipleWarehouses = true,
            StockQuantity = 13,
            ProductWarehouseInventory = {
                new ProductWarehouseInventory { WarehouseId = "w1", StockQuantity = 10 },
                new ProductWarehouseInventory { WarehouseId = "w2", StockQuantity = 3 }
            }
        });
        await _journal.InsertAsync(new InventoryJournal {
            ProductId = "a", WarehouseId = "w1", InQty = 10, StockRevision = 1,
            MovementTypeId = InventoryMovementType.OpeningBalance
        });
        foreach (var (warehouseId, revision) in new[] { ("w1", 2), ("w2", 3) })
            await _journal.InsertAsync(new InventoryJournal {
                ProductId = "a", WarehouseId = warehouseId, OutQty = 2, StockRevision = revision,
                ObjectType = "Shipment", MovementTypeId = InventoryMovementType.Shipment
            });

        await Migrate();
        await Migrate();

        //the ledger applies the entries newer than the product: 10 - 2 and 3 - 2
        Assert.IsLessThan(2, _products.Table.First(x => x.Id == "a").StockRevision);
        var opening = _journal.Table.Single(x =>
            x.WarehouseId == "w2" && x.MovementTypeId == InventoryMovementType.OpeningBalance);
        Assert.AreEqual(3, opening.InQty);
        Assert.AreEqual(4, opening.StockRevision);
        Assert.AreEqual(8, _journal.Table.Where(x => x.WarehouseId == "w1").Sum(x => x.InQty - x.OutQty));
        Assert.AreEqual(1, _journal.Table.Where(x => x.WarehouseId == "w2").Sum(x => x.InQty - x.OutQty));
    }

    [TestMethod]
    public async Task Migration_ShippedByThePreviousVersionMeanwhile_StillOpensTheProduct()
    {
        await _products.InsertAsync(new Product
            { Id = "a", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 5 });
        //written after the old rows were marked: no movement type, read as 0
        await _journal.InsertAsync(new InventoryJournal
            { ProductId = "a", WarehouseId = "", OutQty = 2, ObjectType = "Shipment" });

        await MigrationInventoryLedger.OpenBalances(_products, _journal, _warehouses, Lock());

        Assert.AreEqual(5, _journal.Table.Single(x => x.ObjectType == nameof(Product)).InQty);
    }

    [TestMethod]
    public async Task Migration_ProductChangedAfterThePageWasRead_CountsTheNewEntry()
    {
        foreach (var id in new[] { "a", "b" })
            await _products.InsertAsync(new Product
                { Id = id, ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 7 });
        //b is shipped by the ledger of another instance while a is opened
        _journal.BeforeInsert = async entry =>
        {
            if (entry.ProductId != "a")
                return;
            _journal.BeforeInsert = null;
            await _journal.InsertAsync(new InventoryJournal {
                ProductId = "b", WarehouseId = "", OutQty = 2, StockRevision = 1, ObjectType = "Shipment",
                MovementTypeId = InventoryMovementType.Shipment
            });
            await _products.UpdateOneAsync(x => x.Id == "b", UpdateBuilder<Product>.Create()
                .Set(x => x.StockQuantity, 5).Set(x => x.StockRevision, 1));
        };

        await Migrate();

        Assert.AreEqual(5, _journal.Table.Where(x => x.ProductId == "b").Sum(x => x.InQty - x.OutQty));
        Assert.AreEqual(2, _products.Table.First(x => x.Id == "b").StockRevision);
    }

    [TestMethod]
    public async Task Migration_InterruptedBeforeTheProductWrite_NextRunWritesTheProduct()
    {
        await InsertStaleTwoWarehouseProduct();
        await Migrate();
        await _products.UpdateOneAsync(x => x.Id == "a", UpdateBuilder<Product>.Create()
            .Set(x => x.StockQuantity, 99).Set(x => x.StockRevision, 0));

        await Migrate();

        AssertTwoWarehouseProductOpened();
    }

    [TestMethod]
    public async Task Migration_OpensAProduct_UnderItsStockLock()
    {
        await _products.InsertAsync(new Product
            { Id = "a", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 7 });
        var held = false;
        _journal.BeforeInsert = async _ =>
        {
            await Assert.ThrowsExactlyAsync<ResourceLockTimeoutException>(() =>
                Lock().Acquire([ProductStockLock.Key("a")]));
            held = true;
        };

        await Migrate();

        Assert.IsTrue(held);
        //and lets go of it
        await using var _ = await Lock().Acquire([ProductStockLock.Key("a")]);
    }

    [TestMethod]
    public async Task Migration_LockLeftByADeadInstance_WaitsForItsLeaseToEnd()
    {
        await _products.InsertAsync(new Product
            { Id = "a", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 7 });
        var resourceLock = new Mock<IResourceLock>();
        resourceLock.SetupSequence(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ResourceLockTimeoutException("a"))
            .ThrowsAsync(new ResourceLockTimeoutException("a"))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());

        await Migrate(resourceLock.Object);

        Assert.AreEqual(1, _journal.Table.Count());
    }

    private LiteDBResourceLock Lock() => new(() => _database, wait: TimeSpan.FromMilliseconds(100));

    private Task InsertStaleTwoWarehouseProduct()
    {
        return _products.InsertAsync(new Product {
            Id = "a", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, UseMultipleWarehouses = true,
            StockQuantity = 99,
            ProductWarehouseInventory = {
                new ProductWarehouseInventory { WarehouseId = "w1", StockQuantity = 4 },
                new ProductWarehouseInventory { WarehouseId = "w2", StockQuantity = 3 }
            }
        });
    }

    private void AssertTwoWarehouseProductOpened()
    {
        var openings = _journal.Table.ToList().OrderBy(x => x.StockRevision).ToList();
        CollectionAssert.AreEqual(new[] { "w1", "w2" }, openings.Select(x => x.WarehouseId).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, openings.Select(x => x.StockRevision).ToArray());
        CollectionAssert.AreEqual(new[] { 4, 3 }, openings.Select(x => x.InQty).ToArray());
        var product = _products.Table.First(x => x.Id == "a");
        Assert.AreEqual(7, product.StockQuantity);
        Assert.AreEqual(2, product.StockRevision);
    }

    /// <summary>
    ///     Lets a test act, or fail, right before an entry is written
    /// </summary>
    private sealed class InterceptedJournal(LiteDatabase database, IAuditInfoProvider auditInfoProvider)
        : LiteDBRepository<InventoryJournal>(database, auditInfoProvider)
    {
        public Func<InventoryJournal, Task>? BeforeInsert { get; set; }

        public override async Task<InventoryJournal> InsertAsync(InventoryJournal entity)
        {
            if (BeforeInsert != null)
                await BeforeInsert(entity);
            return await base.InsertAsync(entity);
        }
    }
}
