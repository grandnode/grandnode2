using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Data;
using Grand.Domain.Catalog;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;

namespace Grand.Business.Catalog.Services.Products;

/// <summary>
///     Product price history service
/// </summary>
public class ProductPriceHistoryService : IProductPriceHistoryService
{
    /// <summary>
    ///     The period, in days, of the lowest price shown with a price reduction
    /// </summary>
    public const int LowestPriceDays = 30;

    private const int MaxProductIdsPerQuery = 500;

    private readonly ICacheBase _cacheBase;
    private readonly IMediator _mediator;
    private readonly IRepository<ProductPriceHistory> _productPriceHistoryRepository;

    public ProductPriceHistoryService(
        IRepository<ProductPriceHistory> productPriceHistoryRepository,
        ICacheBase cacheBase,
        IMediator mediator)
    {
        _productPriceHistoryRepository = productPriceHistoryRepository;
        _cacheBase = cacheBase;
        _mediator = mediator;
    }

    /// <summary>
    ///     Records a change of the base price; nothing is recorded when the price stays the same
    /// </summary>
    /// <param name="productId">Product identifier</param>
    /// <param name="previousPrice">The base price that applied until now</param>
    /// <param name="price">The base price that applies from now on</param>
    public virtual async Task InsertPriceChange(string productId, double previousPrice, double price)
    {
        ArgumentException.ThrowIfNullOrEmpty(productId);

        if (previousPrice.Equals(price))
            return;

        var change = new ProductPriceHistory { ProductId = productId, Price = price, PreviousPrice = previousPrice };
        await _productPriceHistoryRepository.InsertAsync(change);

        //a change older than the period decides no lowest price any more: the previous price of the first change
        //within the period is the price at its start; one day more covers a store that reads dates as local time
        var obsoleteBeforeUtc = DateTime.UtcNow.AddDays(-(LowestPriceDays + 1));
        await _productPriceHistoryRepository.DeleteManyAsync(x =>
            x.ProductId == productId && x.CreatedOnUtc < obsoleteBeforeUtc);

        //event notification
        await _mediator.EntityInserted(change);
    }

    /// <summary>
    ///     Gets the lowest base price of each product in the last 30 days: the price in effect at the start of that
    ///     period, every price set within it, and the current price. A product without recorded changes in that period
    ///     gets its current price
    /// </summary>
    /// <param name="products">Products</param>
    /// <returns>The lowest base price by product identifier, in the primary store currency, as Product.Price is</returns>
    public virtual async Task<IDictionary<string, double>> GetLowestPrices(IEnumerable<Product> products)
    {
        ArgumentNullException.ThrowIfNull(products);

        var distinctProducts = products.Where(x => !string.IsNullOrEmpty(x.Id)).DistinctBy(x => x.Id).ToList();

        //cached changes are taken as they are; only the misses are read from the database, with one query per batch,
        //so a listing costs at most one round trip
        var changes = new Dictionary<string, IList<ProductPriceHistory>>();
        var missing = new List<string>();
        foreach (var product in distinctProducts)
            if (_cacheBase.TryGet(string.Format(CacheKey.PRODUCTPRICEHISTORY_BY_PRODUCT_KEY, product.Id),
                    out IList<ProductPriceHistory>? cached) && cached != null)
                changes[product.Id] = cached;
            else
                missing.Add(product.Id);

        foreach (var batch in missing.Chunk(MaxProductIdsPerQuery))
        {
            var query = _productPriceHistoryRepository.Table.Where(x => batch.Contains(x.ProductId));
            var loaded = (await _productPriceHistoryRepository.ToListAsync(query)).ToLookup(x => x.ProductId);
            foreach (var id in batch)
                changes[id] = await _cacheBase.GetAsync(
                    string.Format(CacheKey.PRODUCTPRICEHISTORY_BY_PRODUCT_KEY, id),
                    () => Task.FromResult<IList<ProductPriceHistory>>(loaded[id].ToList()));
        }

        var sinceUtc = DateTime.UtcNow.AddDays(-LowestPriceDays);
        return distinctProducts.ToDictionary(x => x.Id, x => LowestPrice(x.Price, changes[x.Id], sinceUtc));
    }

    /// <summary>
    ///     The lowest base price since a moment: the current price, and the price set and the price replaced by every
    ///     change since then - the price replaced by the first of them is the one in effect at the start
    /// </summary>
    /// <param name="currentPrice">The current base price</param>
    /// <param name="changes">The recorded changes of the product, in any order</param>
    /// <param name="sinceUtc">The start of the period</param>
    public static double LowestPrice(double currentPrice, IEnumerable<ProductPriceHistory> changes, DateTime sinceUtc)
    {
        var lowest = currentPrice;
        //a store that reads dates as local time returns them as such
        foreach (var change in changes.Where(x => x.CreatedOnUtc.ToUniversalTime() >= sinceUtc))
            lowest = Math.Min(lowest, Math.Min(change.Price, change.PreviousPrice));

        return lowest;
    }
}
