namespace Grand.Business.Core.Utilities.Catalog;

/// <summary>
///     What a calendar generation did. Nothing is written when it reached the limit.
/// </summary>
/// <param name="Created">slots created</param>
/// <param name="Skipped">slots of the plan that already existed</param>
/// <param name="LimitReached">the plan needs more than <see cref="ReservationCalendarPlan.MaxSlots" /> new slots</param>
public record ReservationCalendarResult(
    int Created,
    int Skipped,
    bool LimitReached = false);
