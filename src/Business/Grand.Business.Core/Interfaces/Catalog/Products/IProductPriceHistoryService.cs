using Grand.Domain.Catalog;

namespace Grand.Business.Core.Interfaces.Catalog.Products;

/// <summary>
///     The history of a product's base price (Product.Price), kept for the lowest price of the last 30 days that a price
///     reduction has to show
/// </summary>
public interface IProductPriceHistoryService
{
    /// <summary>
    ///     Records a change of the base price; nothing is recorded when the price stays the same
    /// </summary>
    /// <param name="productId">Product identifier</param>
    /// <param name="previousPrice">The base price that applied until now</param>
    /// <param name="price">The base price that applies from now on</param>
    Task InsertPriceChange(string productId, double previousPrice, double price);

    /// <summary>
    ///     Gets the lowest base price of each product in the 30 days before its price reduction: before the decrease
    ///     that set the current price, without the reduced price itself; when the current price did not come from a
    ///     decrease, or the shown reduction is a discount on the current price, the last 30 days with the current price.
    ///     A product without recorded changes gets its current price
    /// </summary>
    /// <param name="products">Products</param>
    /// <param name="reducedByDiscount">Whether the shown reduction is a discount on the current price</param>
    /// <returns>The lowest base price by product identifier, in the primary store currency, as Product.Price is</returns>
    Task<IDictionary<string, double>> GetLowestPrices(IEnumerable<Product> products, bool reducedByDiscount);
}
