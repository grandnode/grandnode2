using Grand.Data;
using Grand.Domain.Catalog;
using Grand.Infrastructure.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Module.Migration.Migrations._2._5;

public class MigrationProductPriceHistoryIndex : IMigration
{
    private const string IndexName = "ProductId_CreatedOnUtc";

    public int Priority => 1;
    public DbVersion Version => new(2, 5);
    public Guid Identity => new("ffa22927-a48d-4b52-9fa6-7bdefae399de");
    public string Name => "Index on ProductPriceHistory product + change date 2.5";

    public async Task<bool> UpgradeProcess(IServiceProvider serviceProvider)
    {
        var repository = serviceProvider.GetRequiredService<IRepository<ProductPriceHistory>>();
        var databaseContext = serviceProvider.GetRequiredService<IDatabaseContext>();
        var logService = serviceProvider.GetRequiredService<ILogger<MigrationProductPriceHistoryIndex>>();

        try
        {
            //the changes of the products on a page, read for the lowest price of the last 30 days, and the pruning of
            //a product's changes older than that
            await databaseContext.CreateIndex(repository,
                OrderBuilder<ProductPriceHistory>.Create().Ascending(x => x.ProductId).Ascending(x => x.CreatedOnUtc),
                IndexName);
        }
        catch (Exception ex)
        {
            logService.LogError(ex, "UpgradeProcess - ProductPriceHistoryIndex (2.5)");
            return false;
        }

        return true;
    }
}
