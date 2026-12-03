namespace Grand.Business.Core.Utilities.Catalog;

/// <summary>
///     What clearing a calendar did
/// </summary>
/// <param name="Deleted">slots deleted</param>
/// <param name="BlockedKept">slots kept because staff blocked them</param>
public record ReservationCalendarCleared(
    int Deleted,
    int BlockedKept);
