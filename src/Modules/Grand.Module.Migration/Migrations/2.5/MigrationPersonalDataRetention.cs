using Grand.Data;
using Grand.Domain.Tasks;
using Grand.Infrastructure.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Grand.Module.Migration.Migrations._2._5;

public class MigrationPersonalDataRetention : IMigration
{
    private const string TaskName = "Personal data retention";

    public int Priority => 0;
    public DbVersion Version => new(2, 5);
    public Guid Identity => new("dc56bbed-fe6f-41c1-9265-5b8de7ad3ecc");
    public string Name => "Personal data retention task 2.5";

    public async Task<bool> UpgradeProcess(IServiceProvider serviceProvider)
    {
        var taskRepository = serviceProvider.GetRequiredService<IRepository<ScheduleTask>>();
        var logService = serviceProvider.GetRequiredService<ILogger<MigrationPersonalDataRetention>>();

        try
        {
            //enabled: its first run deletes sent or given-up e-mails older than 90 days and contact form messages older
            //than 365 days, unless the "DataRetention" section of appsettings.json sets other periods (0 keeps the data)
            var query = taskRepository.Table.Where(x => x.ScheduleTaskName == TaskName);
            if (!await taskRepository.AnyAsync(query))
                await taskRepository.InsertAsync(new ScheduleTask {
                    ScheduleTaskName = TaskName, Enabled = true, StopOnError = false, TimeInterval = 1440
                });
        }
        catch (Exception ex)
        {
            logService.LogError(ex, "UpgradeProcess - Personal data retention task (2.5)");
            return false;
        }

        return true;
    }
}
