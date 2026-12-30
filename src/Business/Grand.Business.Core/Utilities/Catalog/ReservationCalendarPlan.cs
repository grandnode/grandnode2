using Grand.Domain.Catalog;

namespace Grand.Business.Core.Utilities.Catalog;

/// <summary>
///     The slots to generate in a reservation product's calendar.
/// </summary>
/// <param name="StartDate">first day of the calendar</param>
/// <param name="EndDate">last day of the calendar, included</param>
/// <param name="StartTime">first slot of a day; minute and hour units only</param>
/// <param name="EndTime">last slot of a day, included; minute and hour units only</param>
/// <param name="IntervalUnit">unit of the interval</param>
/// <param name="Interval">time between two slots, in the unit</param>
/// <param name="WeekDays">days of the week that get slots</param>
/// <param name="Quantity">slots at the same time; minute and hour units only, a day slot is one per resource</param>
/// <param name="Resource">resource a day slot books; day unit only</param>
/// <param name="Parameter">parameter of a minute or hour slot; minute and hour units only</param>
/// <param name="Duration">duration shown with each slot</param>
public record ReservationCalendarPlan(
    DateTime StartDate,
    DateTime EndDate,
    TimeSpan StartTime,
    TimeSpan EndTime,
    IntervalUnit IntervalUnit,
    int Interval,
    IReadOnlyCollection<DayOfWeek> WeekDays,
    int Quantity,
    string? Resource,
    string? Parameter,
    string? Duration)
{
    /// <summary>
    ///     The most slots one generation creates.
    /// </summary>
    public const int MaxSlots = 1000;
}
