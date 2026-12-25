using Grand.Domain.Localization;
using Grand.Domain.Messages;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Mediator;

namespace Grand.Business.Messages.Commands;

/// <summary>
///     Gets the calendar file (.ics) of an order's reservations as an email attachment, one event per reservation item;
///     null when the order has none
/// </summary>
public class GetReservationCalendarCommand : IRequest<EmailAttachment?>
{
    public required Order Order { get; set; }
    public required Store Store { get; set; }
    public required Language Language { get; set; }
}
