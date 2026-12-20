using Grand.Data;
using Grand.Domain.Admin;
using Grand.Domain.Configuration;
using Grand.Domain.Permissions;
using Grand.Infrastructure.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Module.Migration.Migrations._2._5;

/// <summary>
///     Removes what the push notifications feature left in an installation: its two collections, its settings, its
///     permission with the denied actions and the customer group links, and its admin menu entries.
///     Idempotent: every step deletes whatever is still there and does nothing when it is gone
/// </summary>
public class MigrationRemovePushNotifications : IMigration
{
    //the removed entity types, as their collections were named
    private static readonly string[] Collections = ["PushRegistration", "PushMessage"];
    private const string SettingName = "pushnotificationssettings";
    private const string PermissionName = "ManagePushNotifications";
    private static readonly string[] MenuEntries = ["PushNotifications", "Push notifications settings"];

    public int Priority => 4;
    public DbVersion Version => new(2, 5);
    public Guid Identity => new("8354a671-cb51-497f-9951-d604f921bbec");
    public string Name => "Remove push notifications 2.5";

    public async Task<bool> UpgradeProcess(IServiceProvider serviceProvider)
    {
        var databaseContext = serviceProvider.GetRequiredService<IDatabaseContext>();
        var settingRepository = serviceProvider.GetRequiredService<IRepository<Setting>>();
        var permissionRepository = serviceProvider.GetRequiredService<IRepository<Permission>>();
        var permissionActionRepository = serviceProvider.GetRequiredService<IRepository<PermissionAction>>();
        var siteMapRepository = serviceProvider.GetRequiredService<IRepository<AdminSiteMap>>();
        var logService = serviceProvider.GetRequiredService<ILogger<MigrationRemovePushNotifications>>();

        try
        {
            foreach (var collection in Collections)
                await databaseContext.DeleteTable(collection);

            //the setting of every store
            await settingRepository.DeleteManyAsync(x => x.Name == SettingName);

            //the permission document holds its customer group links
            await permissionRepository.DeleteManyAsync(x => x.SystemName == PermissionName);
            await permissionActionRepository.DeleteManyAsync(x => x.SystemName == PermissionName);

            var roots = await siteMapRepository.ToListAsync(siteMapRepository.Table);
            foreach (var root in roots)
                if (RemoveEntries(root))
                    await siteMapRepository.UpdateAsync(root);
        }
        catch (Exception ex)
        {
            //false stops the migration process here and retries it on the next start
            logService.LogError(ex, "UpgradeProcess - RemovePushNotifications (2.5)");
            return false;
        }

        return true;
    }

    /// <summary>
    ///     Drops the menu entries and the permission name from the node and its descendants. True when it changed
    /// </summary>
    private static bool RemoveEntries(AdminSiteMap node)
    {
        var changed = false;
        foreach (var child in node.ChildNodes.Where(x => MenuEntries.Contains(x.SystemName)).ToList())
            changed |= node.ChildNodes.Remove(child);
        while (node.PermissionNames.Remove(PermissionName)) changed = true;
        foreach (var child in node.ChildNodes)
            changed |= RemoveEntries(child);
        return changed;
    }
}
