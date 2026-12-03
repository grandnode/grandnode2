namespace Grand.Business.Messages.Calendar;

/// <summary>
///     An event of a calendar file
/// </summary>
/// <param name="Uid">Identifier that stays the same for the same event</param>
/// <param name="Summary">Title</param>
/// <param name="Start">Start: a date of an all-day event, else an instant</param>
/// <param name="End">End, not included: the day after the last day of an all-day event; null when not known</param>
/// <param name="AllDay">True when the event lasts whole days</param>
/// <param name="Location">Where it takes place</param>
/// <param name="Description">Description</param>
public record CalendarEvent(
    string Uid,
    string Summary,
    DateTime Start,
    DateTime? End,
    bool AllDay,
    string? Location,
    string? Description);
