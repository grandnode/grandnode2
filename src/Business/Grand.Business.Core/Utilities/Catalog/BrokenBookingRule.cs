namespace Grand.Business.Core.Utilities.Catalog;

/// <summary>
///     A booking rule of a reservation product that a reservation breaks
/// </summary>
/// <param name="Resource">resource of the warning, formatted with the limit</param>
/// <param name="Limit">days or hours the rule sets on the product</param>
public record BrokenBookingRule(string Resource, int Limit);
