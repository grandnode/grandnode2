using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;

namespace Grand.Module.ScheduledTasks.BackgroundServices;

/// <summary>
///     E-mails the customers of booked reservations before they begin
/// </summary>
public class ReservationReminderScheduleTask(IReservationReminderService reservationReminderService) : IScheduleTask
{
    public async Task Execute(CancellationToken cancellationToken)
    {
        await reservationReminderService.SendReservationReminders(DateTime.UtcNow, cancellationToken);
    }
}
