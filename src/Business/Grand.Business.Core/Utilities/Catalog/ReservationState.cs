namespace Grand.Business.Core.Utilities.Catalog;

/// <summary>
///     State of a reservation slot at a moment
/// </summary>
public enum ReservationState
{
    /// <summary>
    ///     No order booked it and no cart holds it
    /// </summary>
    Free = 0,

    /// <summary>
    ///     A cart holds it until its hold ends
    /// </summary>
    Held = 1,

    /// <summary>
    ///     An order booked it
    /// </summary>
    Booked = 2,

    /// <summary>
    ///     Staff took it out of sale with a note
    /// </summary>
    Blocked = 3
}
