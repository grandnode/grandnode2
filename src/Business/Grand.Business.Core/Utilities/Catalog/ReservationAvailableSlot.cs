namespace Grand.Business.Core.Utilities.Catalog;

/// <summary>
///     A free slot of a reservation product by minutes or hours
/// </summary>
/// <param name="Id">slot identifier</param>
/// <param name="Time">store time the slot starts at</param>
/// <param name="Parameter">parameter of the slot</param>
/// <param name="Duration">duration of the slot as the store shows it</param>
public record ReservationAvailableSlot(string Id, DateTime Time, string? Parameter, string? Duration);
