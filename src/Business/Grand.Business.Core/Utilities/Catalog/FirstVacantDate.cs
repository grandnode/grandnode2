namespace Grand.Business.Core.Utilities.Catalog;

/// <summary>
///     The date of the first vacant slot of one parameter of a reservation product
/// </summary>
/// <param name="Parameter">parameter of the slots, empty for slots without one</param>
/// <param name="Date">date of its first vacant slot</param>
public record FirstVacantDate(string Parameter, DateTime Date);
