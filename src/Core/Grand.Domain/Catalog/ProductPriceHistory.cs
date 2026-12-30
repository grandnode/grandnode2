namespace Grand.Domain.Catalog;

/// <summary>
///     One change of a product's base price (Product.Price); records are only ever added, and CreatedOnUtc is the moment
///     of the change
/// </summary>
public class ProductPriceHistory : BaseEntity
{
    public string ProductId { get; set; } = null!;

    /// <summary>
    ///     The price that applies from this change on
    /// </summary>
    public double Price { get; set; }

    /// <summary>
    ///     The price that applied until this change
    /// </summary>
    public double PreviousPrice { get; set; }
}
