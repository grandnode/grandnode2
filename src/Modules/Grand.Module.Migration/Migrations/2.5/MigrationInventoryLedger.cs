using Grand.Business.Core.Utilities.Catalog;
using Grand.Data;
using Grand.Data.Inventory;
using Grand.Domain.Admin;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Permissions;
using Grand.Domain.Shipping;
using Grand.Infrastructure.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Module.Migration.Migrations._2._5;

public class MigrationInventoryLedger : IMigration
{
    private const int PageSize = 500;
    private const int LockAttempts = 4;

    public int Priority => 0;
    public DbVersion Version => new(2, 5);
    public Guid Identity => new("c4b7e2a9-5d31-4f86-a0e3-7b9d2c6f4e18");
    public string Name => "Inventory journal: indexes, legacy marking, opening balances, permission, admin menu";

    public async Task<bool> UpgradeProcess(IServiceProvider serviceProvider)
    {
        var journalRepository = serviceProvider.GetRequiredService<IRepository<InventoryJournal>>();
        var documentRepository = serviceProvider.GetRequiredService<IRepository<InventoryDocument>>();
        var productRepository = serviceProvider.GetRequiredService<IRepository<Product>>();
        var warehouseRepository = serviceProvider.GetRequiredService<IRepository<Warehouse>>();
        var resourceLock = serviceProvider.GetRequiredService<IResourceLock>();
        var databaseContext = serviceProvider.GetRequiredService<IDatabaseContext>();
        var logService = serviceProvider.GetRequiredService<ILogger<MigrationInventoryLedger>>();
        var success = true;

        try
        {
            await InventoryIndexes.Create(databaseContext, journalRepository, documentRepository);
        }
        catch (Exception ex)
        {
            logService.LogError(ex, "UpgradeProcess - InventoryLedger indexes (2.5)");
            success = false;
        }

        try
        {
            //the old rows first, so their type is never read as an opening balance
            await MarkLegacy(journalRepository);
            await OpenBalances(productRepository, journalRepository, warehouseRepository, resourceLock);
            //the shipments an instance still on the previous version booked meanwhile
            await MarkLegacy(journalRepository);
        }
        catch (Exception ex)
        {
            logService.LogError(ex, "UpgradeProcess - InventoryLedger opening balances (2.5)");
            success = false;
        }

        try
        {
            await AddPermission(serviceProvider);
        }
        catch (Exception ex)
        {
            logService.LogError(ex, "UpgradeProcess - InventoryLedger permission (2.5)");
            success = false;
        }

        try
        {
            await AddSiteMap(serviceProvider);
        }
        catch (Exception ex)
        {
            logService.LogError(ex, "UpgradeProcess - InventoryLedger admin menu (2.5)");
            success = false;
        }

        return success;
    }

    /// <summary>
    ///     The shipment entries written before every change was journaled: they stay visible and count for reversing
    ///     their shipment, never for the stock. Such a row has no movement type yet, which a not-equal filter matches
    ///     on MongoDB and LiteDB alike
    /// </summary>
    public static Task MarkLegacy(IRepository<InventoryJournal> journalRepository)
    {
        return journalRepository.UpdateManyAsync(x => x.ObjectType == nameof(Shipment) &&
                                                      x.MovementTypeId != InventoryMovementType.Shipment &&
                                                      x.MovementTypeId != InventoryMovementType.ShipmentReversal,
            UpdateBuilder<InventoryJournal>.Create().Set(x => x.MovementTypeId, InventoryMovementType.Legacy));
    }

    /// <summary>
    ///     One opening balance per stock bucket of every product that tracks stock, with the stock stored now. Each
    ///     product is read and written under its stock lock, as another instance may be selling it. A bucket that has an
    ///     opening balance already, or whose entries explain all its stock, is left alone, and one with a part of its
    ///     history gets the rest, so running again writes only what an interrupted run left out
    /// </summary>
    public static async Task OpenBalances(IRepository<Product> productRepository,
        IRepository<InventoryJournal> journalRepository, IRepository<Warehouse> warehouseRepository,
        IResourceLock resourceLock)
    {
        var stores = (await warehouseRepository.ToListAsync(warehouseRepository.Table))
            .ToDictionary(x => x.Id, x => x.StoreId ?? "");
        var idsQuery = productRepository.Table.Where(x =>
                x.ManageInventoryMethodId == ManageInventoryMethod.ManageStock ||
                x.ManageInventoryMethodId == ManageInventoryMethod.ManageStockByAttributes)
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        foreach (var productIds in (await productRepository.ToListAsync(idsQuery)).Chunk(PageSize))
        {
            //read a page at a time: LiteDB reads the whole journal for every such query
            var entries = (await Entries(journalRepository, productIds.ToList())).ToLookup(x => x.ProductId);
            foreach (var productId in productIds)
            {
                await using var _ = await AcquireStockLock(resourceLock, productId);
                await OpenProduct(productRepository, journalRepository, stores, productId,
                    entries[productId].ToList());
            }
        }
    }

    /// <summary>
    ///     The entries of the products that count for their stock. A shipment row of the previous version is none of
    ///     them, marked as legacy or not yet: without a movement type it would be read as an opening balance
    /// </summary>
    private static Task<IList<InventoryJournal>> Entries(IRepository<InventoryJournal> journalRepository,
        List<string> productIds)
    {
        var query = journalRepository.Table.Where(x => productIds.Contains(x.ProductId) &&
                                                       x.MovementTypeId != InventoryMovementType.Legacy &&
                                                       (x.ObjectType != nameof(Shipment) ||
                                                        x.MovementTypeId == InventoryMovementType.Shipment ||
                                                        x.MovementTypeId == InventoryMovementType.ShipmentReversal));
        return journalRepository.ToListAsync(query);
    }

    /// <summary>
    ///     An instance that died holding the key keeps it until its lease ends, which is longer than one wait for it
    /// </summary>
    private static async Task<IAsyncDisposable> AcquireStockLock(IResourceLock resourceLock, string productId)
    {
        for (var attempt = 1;; attempt++)
            try
            {
                return await resourceLock.Acquire([ProductStockLock.Key(productId)]);
            }
            catch (ResourceLockTimeoutException) when (attempt < LockAttempts)
            {
                //tried again until the lease of a dead holder has ended
            }
    }

    private static async Task OpenProduct(IRepository<Product> productRepository,
        IRepository<InventoryJournal> journalRepository, Dictionary<string, string> stores, string productId,
        IList<InventoryJournal> entries)
    {
        var product = await productRepository.GetByIdAsync(productId);
        //deleted, or no longer tracking stock, since the page was read
        if (product?.ManageInventoryMethodId is not (ManageInventoryMethod.ManageStock
            or ManageInventoryMethod.ManageStockByAttributes))
            return;

        //entries written since the page was read; the filter runs in the database, on an index
        var lastRevision = entries.Select(x => x.StockRevision).DefaultIfEmpty().Max();
        if (await journalRepository.GetOneAsync(x => x.ProductId == productId && x.StockRevision > lastRevision) != null)
        {
            entries = await Entries(journalRepository, [productId]);
            lastRevision = entries.Select(x => x.StockRevision).DefaultIfEmpty().Max();
        }

        var opened = entries.Where(x => x.MovementTypeId == InventoryMovementType.OpeningBalance).Select(Bucket)
            .ToHashSet();
        //entries whose product write was lost: the stock ledger applies them to the stock before its next change
        var pending = entries.Where(x => x.StockRevision > product.StockRevision && !IsBalance(x)).ToHashSet();
        var journaled = entries.Where(x => !pending.Contains(x)).GroupBy(Bucket)
            .ToDictionary(x => x.Key, x => x.Sum(entry => entry.InQty - entry.OutQty));
        var withHistory = entries.Select(Bucket).ToHashSet();

        var revision = Math.Max(product.StockRevision, lastRevision);
        foreach (var (combinationId, attributes, warehouseId, stored) in Buckets(product))
        {
            var bucket = (combinationId, warehouseId);
            //what the entries do not explain, so that the journal adds up to the stock
            var stock = stored - journaled.GetValueOrDefault(bucket);
            if (opened.Contains(bucket) || (stock == 0 && withHistory.Contains(bucket)))
                continue;

            await journalRepository.InsertAsync(new InventoryJournal {
                ProductId = product.Id,
                CombinationId = combinationId,
                Attributes = attributes,
                WarehouseId = warehouseId,
                StoreId = stores.GetValueOrDefault(warehouseId) ?? "",
                InQty = Math.Max(0, stock),
                OutQty = Math.Max(0, -stock),
                MovementTypeId = InventoryMovementType.OpeningBalance,
                CreateDateUtc = DateTime.UtcNow,
                ObjectType = nameof(Product),
                ObjectId = product.Id,
                StockRevision = ++revision
            });
        }

        //the ledger finds a pending entry by its revision, newer than the product's: the product keeps its own until then
        if (pending.Count > 0)
            revision = product.StockRevision;

        var wrongSum = Sum(product);
        if (!wrongSum && revision == product.StockRevision)
            return;

        var update = UpdateBuilder<Product>.Create().Set(x => x.StockRevision, revision);
        //an instance still on the previous version takes no lock: the stock is written only when its sums are wrong
        if (wrongSum)
            update.Set(x => x.StockQuantity, product.StockQuantity)
                .Set(x => x.ReservedQuantity, product.ReservedQuantity)
                .Set(x => x.ProductAttributeCombinations, product.ProductAttributeCombinations);
        await productRepository.UpdateOneAsync(x => x.Id == productId, update);
    }

    private static (string CombinationId, string WarehouseId) Bucket(InventoryJournal entry)
    {
        return (entry.CombinationId ?? "", entry.WarehouseId ?? "");
    }

    /// <summary>
    ///     Records a balance and moves no stock, so there is nothing to apply when its product write was lost
    /// </summary>
    private static bool IsBalance(InventoryJournal entry)
    {
        return entry.MovementTypeId is InventoryMovementType.OpeningBalance or InventoryMovementType.ClosingBalance;
    }

    /// <summary>
    ///     With multiple warehouses a product's or combination's stock is the sum of its rows, and a product stocked by
    ///     attributes holds the sum of its combinations - as the stock ledger keeps them
    /// </summary>
    /// <returns>Whether a stored sum was wrong</returns>
    private static bool Sum(Product product)
    {
        var before = Sums(product);
        if (product.ManageInventoryMethodId == ManageInventoryMethod.ManageStock && product.UseMultipleWarehouses)
        {
            product.StockQuantity = product.ProductWarehouseInventory.Sum(x => x.StockQuantity);
            product.ReservedQuantity = product.ProductWarehouseInventory.Sum(x => x.ReservedQuantity);
        }

        if (product.ManageInventoryMethodId == ManageInventoryMethod.ManageStockByAttributes)
        {
            if (product.UseMultipleWarehouses)
                foreach (var combination in product.ProductAttributeCombinations)
                {
                    combination.StockQuantity = combination.WarehouseInventory.Sum(x => x.StockQuantity);
                    combination.ReservedQuantity = combination.WarehouseInventory.Sum(x => x.ReservedQuantity);
                }

            product.StockQuantity = product.ProductAttributeCombinations.Sum(x => x.StockQuantity);
            product.ReservedQuantity = product.ProductAttributeCombinations.Sum(x => x.ReservedQuantity);
        }

        return !before.SequenceEqual(Sums(product));
    }

    private static List<(int Stock, int Reserved)> Sums(Product product)
    {
        return [
            (product.StockQuantity, product.ReservedQuantity),
            .. product.ProductAttributeCombinations.Select(x => (x.StockQuantity, x.ReservedQuantity))
        ];
    }

    private static IEnumerable<(string CombinationId, IList<CustomAttribute> Attributes, string WarehouseId, int Stock)>
        Buckets(Product product)
    {
        var warehouseId = product.WarehouseId ?? "";
        if (product.ManageInventoryMethodId == ManageInventoryMethod.ManageStock)
        {
            if (!product.UseMultipleWarehouses)
                yield return ("", [], warehouseId, product.StockQuantity);
            else
                foreach (var row in product.ProductWarehouseInventory)
                    yield return ("", [], row.WarehouseId ?? "", row.StockQuantity);
            yield break;
        }

        foreach (var combination in product.ProductAttributeCombinations)
            if (!product.UseMultipleWarehouses)
                yield return (combination.Id, combination.Attributes, warehouseId, combination.StockQuantity);
            else
                foreach (var row in combination.WarehouseInventory)
                    yield return (combination.Id, combination.Attributes, row.WarehouseId ?? "", row.StockQuantity);
    }

    private static async Task AddPermission(IServiceProvider serviceProvider)
    {
        var permissionRepository = serviceProvider.GetRequiredService<IRepository<Permission>>();
        var groupRepository = serviceProvider.GetRequiredService<IRepository<CustomerGroup>>();

        if (await permissionRepository.AnyAsync(
                permissionRepository.Table.Where(x => x.SystemName == PermissionSystemName.InventoryDocuments)))
            return;

        var permission = new Permission {
            Name = StandardPermission.ManageInventoryDocuments.Name,
            SystemName = StandardPermission.ManageInventoryDocuments.SystemName,
            Area = StandardPermission.ManageInventoryDocuments.Area,
            Category = StandardPermission.ManageInventoryDocuments.Category,
            Actions = StandardPermission.ManageInventoryDocuments.Actions.ToList()
        };
        foreach (var systemName in new[] { SystemCustomerGroupNames.Administrators, SystemCustomerGroupNames.StoreManager })
        {
            var group = await groupRepository.FirstOrDefaultAsync(
                groupRepository.Table.Where(x => x.SystemName == systemName));
            if (group != null)
                permission.CustomerGroups.Add(group.Id);
        }

        await permissionRepository.InsertAsync(permission);
    }

    private static async Task AddSiteMap(IServiceProvider serviceProvider)
    {
        await InventoryMenu.Add(serviceProvider.GetRequiredService<IRepository<AdminSiteMap>>(),
            ("Inventory documents", "Admin.Inventory.Documents", "InventoryDocument", "List", 0),
            ("Stock at date", "Admin.Inventory.StockAtDate", "InventoryReport", "StockAtDate", 1));
    }
}
