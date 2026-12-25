namespace Grand.Domain.Catalog;

/// <summary>
///     Represents who a consumer can contact about the safety of a brand's products: its manufacturer
///     or the responsible person in the EU (EU General Product Safety Regulation)
/// </summary>
public class SafetyContact
{
    /// <summary>
    ///     Gets or sets the name of the company
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    ///     Gets or sets the postal address (plain text, one line per address line)
    /// </summary>
    public string? PostalAddress { get; set; }

    /// <summary>
    ///     Gets or sets the electronic address: an e-mail address or a contact URL
    /// </summary>
    public string? ElectronicAddress { get; set; }
}
