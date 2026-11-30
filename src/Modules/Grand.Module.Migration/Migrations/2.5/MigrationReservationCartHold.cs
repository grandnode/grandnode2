using Grand.Data;
using Grand.Infrastructure.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Module.Migration.Migrations._2._5;

public class MigrationReservationCartHold : IMigration
{
    //the collection of the entity removed in 2.5; a slot in a cart is held on the slot itself now
    private const string CustomerReservationsHelperTable = "CustomerReservationsHelper";

    public int Priority => 1;
    public DbVersion Version => new(2, 5);
    public Guid Identity => new("8f3d2a61-4c7e-4b19-a0d5-6e2b9c4f7a13");
    public string Name => "Reservation slots held in the cart on the slot 2.5";

    public async Task<bool> UpgradeProcess(IServiceProvider serviceProvider)
    {
        var databaseContext = serviceProvider.GetRequiredService<IDatabaseContext>();
        var logService = serviceProvider.GetRequiredService<ILogger<MigrationReservationCartHold>>();

        try
        {
            //the old holds are not carried over: the cart holds its slots again on the customer's next visit
            await databaseContext.DeleteTable(CustomerReservationsHelperTable);
        }
        catch (Exception ex)
        {
            logService.LogError(ex, "UpgradeProcess - ReservationCartHold (2.5)");
            return false;
        }

        return true;
    }
}
