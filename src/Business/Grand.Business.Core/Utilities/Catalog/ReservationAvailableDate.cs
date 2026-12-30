namespace Grand.Business.Core.Utilities.Catalog;

/// <summary>
///     A store date a reservation product can be booked on
/// </summary>
/// <param name="Date">store date</param>
/// <param name="FirstEndDate">
///     of a product by days, the first end date a range starting on the date can take by the product's minimum
///     length; null for a product by minutes or hours
/// </param>
/// <param name="LastEndDate">
///     of a product by days, the last end date a range starting on the date can take on one resource and by the
///     product's maximum length; null for a product by minutes or hours
/// </param>
/// <param name="Slots">of a product by minutes or hours, the free slots of the date, the earliest first; empty by days</param>
public record ReservationAvailableDate(
    DateTime Date,
    DateTime? FirstEndDate,
    DateTime? LastEndDate,
    IList<ReservationAvailableSlot> Slots);
