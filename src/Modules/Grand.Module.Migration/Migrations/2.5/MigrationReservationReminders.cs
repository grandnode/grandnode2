using Grand.Data;
using Grand.Domain.Messages;
using Grand.Domain.Tasks;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Infrastructure.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static Grand.Module.Migration.Migrations._2._5.MigrationOrderApproval;

namespace Grand.Module.Migration.Migrations._2._5;

/// <summary>
///     Reservation reminders: the hourly task and the customer e-mail. The installer seeds the same (the template body
///     is repeated - a test keeps them equal); the task is enabled here too, as it only reminds of reservations still to
///     begin. Idempotent: what exists is left alone
/// </summary>
public class MigrationReservationReminders : IMigration
{
    private const string TaskName = "Reservation reminders";

    public int Priority => 3;
    public DbVersion Version => new(2, 5);
    public Guid Identity => new("3c5e8f0a-7b2d-4e91-b6a4-1f9d2c8e5a37");
    public string Name => "Reservation reminders: task and e-mail 2.5";

    public async Task<bool> UpgradeProcess(IServiceProvider serviceProvider)
    {
        var logService = serviceProvider.GetRequiredService<ILogger<MigrationReservationReminders>>();
        var success = true;

        async Task Step(string name, Func<Task> step)
        {
            try
            {
                await step();
            }
            catch (Exception ex)
            {
                logService.LogError(ex, "UpgradeProcess - ReservationReminders {Step} (2.5)", name);
                success = false;
            }
        }

        await Step("task", () => AddTask(serviceProvider));
        await Step("template", () => AddTemplate(serviceProvider));
        return success;
    }

    private static async Task AddTask(IServiceProvider serviceProvider)
    {
        var repository = serviceProvider.GetRequiredService<IRepository<ScheduleTask>>();
        var query = repository.Table.Where(x => x.ScheduleTaskName == TaskName);
        if (!await repository.AnyAsync(query))
            await repository.InsertAsync(new ScheduleTask {
                ScheduleTaskName = TaskName, Enabled = true, StopOnError = false, TimeInterval = 60
            });
    }

    private static async Task AddTemplate(IServiceProvider serviceProvider)
    {
        var repository = serviceProvider.GetRequiredService<IRepository<MessageTemplate>>();
        var template = Template(await GetEmailAccountId(serviceProvider));
        var name = template.Name;
        var query = repository.Table.Where(x => x.Name == name);
        if (!await repository.AnyAsync(query))
            await repository.InsertAsync(template);

        //a lookup made before the upgrade may have cached "no such template"
        var cache = serviceProvider.GetService<ICacheBase>();
        if (cache != null)
            await cache.RemoveByPrefix(CacheKey.MESSAGETEMPLATES_PATTERN_KEY);
    }

    private const string ReservationRows = @"<table role='presentation' style='width:100%; border-collapse: collapse; font-size: 14px; margin: 16px 0;'>
                <tr><td style='padding: 0.4em 0;'><strong>Product:</strong></td><td style='padding: 0.4em 0;'>{{Reservation.ProductName}}</td></tr>
                <tr><td style='padding: 0.4em 0;'><strong>Date:</strong></td><td style='padding: 0.4em 0;'>{{Reservation.Date}}</td></tr>
                {% if Reservation.Resource != '' %}
                <tr><td style='padding: 0.4em 0;'><strong>Resource:</strong></td><td style='padding: 0.4em 0;'>{{Reservation.Resource}}</td></tr>
                {% endif %}
                {% if Reservation.Parameter != '' %}
                <tr><td style='padding: 0.4em 0;'><strong>Option:</strong></td><td style='padding: 0.4em 0;'>{{Reservation.Parameter}}</td></tr>
                {% endif %}
                {% if Reservation.Duration != '' %}
                <tr><td style='padding: 0.4em 0;'><strong>Duration:</strong></td><td style='padding: 0.4em 0;'>{{Reservation.Duration}}</td></tr>
                {% endif %}
                <tr><td style='padding: 0.4em 0;'><strong>Order number:</strong></td><td style='padding: 0.4em 0;'>{{Order.OrderNumber}}</td></tr>
                </table>";

    /// <summary>
    ///     The template, as the installer seeds it: same name, subject and tokens
    /// </summary>
    public static MessageTemplate Template(string emailAccountId)
    {
        return new MessageTemplate {
            Name = "ReservationReminder.CustomerNotification",
            Subject = "{{Store.Name}} — Reminder: your reservation on {{Reservation.Date}}",
            Body = Layout(
                "A reminder: your reservation begins soon.",
                "Your reservation begins soon",
                @"<p>Hello {{Order.CustomerFullName}},</p>
                <p>This is a friendly reminder of your reservation of <strong>{{Reservation.ProductName}}</strong> on <strong>{{Reservation.Date}}</strong>.</p>"
                + ReservationRows
                + "{% if Reservation.Url != '' %}" + Button("{{Reservation.Url}}", "View your reservations") +
                "{% endif %}"
                + @"<p>If you have any questions, just reply to this email.</p>"),
            IsActive = true,
            EmailAccountId = emailAccountId
        };
    }
}
