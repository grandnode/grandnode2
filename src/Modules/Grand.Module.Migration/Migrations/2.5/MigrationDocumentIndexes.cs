using Grand.Data;
using Grand.Domain.Documents;
using Grand.Infrastructure.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Module.Migration.Migrations._2._5;

public class MigrationDocumentIndexes : IMigration
{
    private const string CustomerIndexName = "CustomerId_DisplayOrder";
    private const string ReferenceIndexName = "ReferenceId_ObjectId";

    public int Priority => 1;
    public DbVersion Version => new(2, 5);
    public Guid Identity => new("92c14339-fc93-4b3c-bf13-1052ef55cf9c");
    public string Name => "Indexes on Document customer and reference 2.5";

    public async Task<bool> UpgradeProcess(IServiceProvider serviceProvider)
    {
        var repository = serviceProvider.GetRequiredService<IRepository<Document>>();
        var databaseContext = serviceProvider.GetRequiredService<IDatabaseContext>();
        var logService = serviceProvider.GetRequiredService<ILogger<MigrationDocumentIndexes>>();

        try
        {
            //the customer's documents in their display order - the storefront list and the admin customer tab
            await databaseContext.CreateIndex(repository,
                OrderBuilder<Document>.Create().Ascending(x => x.CustomerId).Ascending(x => x.DisplayOrder),
                CustomerIndexName);
            //the documents tab of an order, product, shipment, merchandise return, brand, category, collection
            //and vendor - each a scan of the whole documents collection without it
            await databaseContext.CreateIndex(repository,
                OrderBuilder<Document>.Create().Ascending(x => x.ReferenceId).Ascending(x => x.ObjectId),
                ReferenceIndexName);
        }
        catch (Exception ex)
        {
            logService.LogError(ex, "UpgradeProcess - DocumentIndexes (2.5)");
            return false;
        }

        return true;
    }
}
