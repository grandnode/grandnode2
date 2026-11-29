namespace Grand.Business.Core.Utilities.Catalog;

/// <summary>
///     What a calendar generation did. Nothing is written when it reached the limit or would change the interval unit.
/// </summary>
/// <param name="Created">slots created</param>
/// <param name="Skipped">slots of the plan that already existed</param>
/// <param name="LimitReached">the plan needs more than <see cref="ReservationCalendarPlan.MaxSlots" /> new slots</param>
/// <param name="IntervalUnitChanged">the product has slots by days and the plan is by minutes or hours, or the reverse</param>
public record ReservationCalendarResult(
    int Created,
    int Skipped,
    bool LimitReached = false,
    bool IntervalUnitChanged = false);
