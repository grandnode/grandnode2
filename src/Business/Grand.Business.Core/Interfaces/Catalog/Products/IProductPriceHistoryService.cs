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
    ///     Gets the lowest base price of each product in the last 30 days: the price in effect at the start of that
    ///     period, every price set within it, and the current price. A product without recorded changes in that period
    ///     gets its current price
    /// </summary>
    /// <param name="products">Products</param>
    /// <returns>The lowest base price by product identifier, in the primary store currency, as Product.Price is</returns>
    Task<IDictionary<string, double>> GetLowestPrices(IEnumerable<Product> products);
}
