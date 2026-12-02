namespace Grand.Business.Core.Interfaces.Checkout.Orders;

/// <summary>
///     E-mails the customers of booked reservations before they begin
/// </summary>
public interface IReservationReminderService
{
    /// <summary>
    ///     Sends the reminders of the reservations beginning within the hours set per store
    ///     (<see cref="Grand.Domain.Orders.ShoppingCartSettings.ReservationReminderHoursBefore" />). Each order item is
    ///     reminded once; one booked after its reminder was due, or already begun, is not reminded
    /// </summary>
    /// <param name="utcNow">Current date and time in UTC</param>
    /// <param name="cancellationToken">Cancellation token, checked between order items</param>
    Task SendReservationReminders(DateTime utcNow, CancellationToken cancellationToken = default);
}
