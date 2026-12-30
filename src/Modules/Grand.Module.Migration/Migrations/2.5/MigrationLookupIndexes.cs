using Grand.Data;
using Grand.Data.LiteDb;
using Grand.Domain.Common;
using Grand.Domain.Media;
using Grand.Domain.Messages;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Infrastructure.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Module.Migration.Migrations._2._5;

public class MigrationLookupIndexes : IMigration
{
    public int Priority => 1;
    public DbVersion Version => new(2, 5);
    public Guid Identity => new("b82668f1-9e54-4f29-9b51-c6cc51fea497");
    public string Name => "Indexes of unsent e-mails, order guid, search keyword, gift voucher code and download guid 2.5";

    public async Task<bool> UpgradeProcess(IServiceProvider serviceProvider)
    {
        var databaseContext = serviceProvider.GetRequiredService<IDatabaseContext>();
        var logService = serviceProvider.GetRequiredService<ILogger<MigrationLookupIndexes>>();

        //as in a new installation: LiteDB reads the whole collection anyway, and it rejects a search keyword longer
        //than its index key
        if (databaseContext is LiteDBContext)
            return true;

        try
        {
            await LookupIndexes.Create(databaseContext,
                serviceProvider.GetRequiredService<IRepository<QueuedEmail>>(),
                serviceProvider.GetRequiredService<IRepository<Order>>(),
                serviceProvider.GetRequiredService<IRepository<PaymentTransaction>>(),
                serviceProvider.GetRequiredService<IRepository<SearchTerm>>(),
                serviceProvider.GetRequiredService<IRepository<GiftVoucher>>(),
                serviceProvider.GetRequiredService<IRepository<Download>>());
        }
        catch (Exception ex)
        {
            logService.LogError(ex, "UpgradeProcess - LookupIndexes (2.5)");
            return false;
        }

        return true;
    }
}
