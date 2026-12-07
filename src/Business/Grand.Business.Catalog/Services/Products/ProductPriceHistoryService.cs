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

        //the period reaches back from this change at most, so an older change decides no lowest price any more: the
        //previous price of the first change within the period is the price at its start; one day more covers a store
        //that reads dates as local time
        var obsoleteBeforeUtc = change.CreatedOnUtc.ToUniversalTime().AddDays(-(LowestPriceDays + 1));
        await _productPriceHistoryRepository.DeleteManyAsync(x =>
            x.ProductId == productId && x.CreatedOnUtc < obsoleteBeforeUtc);

        //event notification
        await _mediator.EntityInserted(change);
    }

    /// <summary>
    ///     Gets the lowest base price of each product in the 30 days before its price reduction - see LowestPrice
    /// </summary>
    /// <param name="products">Products</param>
    /// <param name="reducedByDiscount">Whether the shown reduction is a discount on the current price</param>
    /// <returns>The lowest base price by product identifier, in the primary store currency, as Product.Price is</returns>
    public virtual async Task<IDictionary<string, double>> GetLowestPrices(IEnumerable<Product> products,
        bool reducedByDiscount)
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

        var nowUtc = DateTime.UtcNow;
        return distinctProducts.ToDictionary(x => x.Id,
            x => LowestPrice(x.Price, changes[x.Id], nowUtc, reducedByDiscount));
    }

    /// <summary>
    ///     The lowest base price of the 30 days before the price reduction (Directive 98/6/EC, art. 6a). When the current
    ///     price came from a decrease and that decrease is the shown reduction, the period is the 30 days before it,
    ///     however long ago it was, and the reduced price itself does not count. Otherwise - no history, the last change
    ///     was not a decrease, or the shown reduction is a discount on the current price - it is the 30 days before now,
    ///     the current price included. Within the period count the price set and the price replaced by every change: the
    ///     price replaced by the first of them is the one in effect at its start
    /// </summary>
    /// <param name="currentPrice">The current base price</param>
    /// <param name="changes">The recorded changes of the product, in any order</param>
    /// <param name="nowUtc">The current moment</param>
    /// <param name="reducedByDiscount">Whether the shown reduction is a discount on the current price</param>
    public static double LowestPrice(double currentPrice, IEnumerable<ProductPriceHistory> changes, DateTime nowUtc,
        bool reducedByDiscount)
    {
        //a store that reads dates as local time returns them as such
        var ordered = changes.Select(x => (Change: x, DateUtc: x.CreatedOnUtc.ToUniversalTime()))
            .OrderBy(x => x.DateUtc).ToList();

        //the current price came from a decrease when the last change lowered the price to it; a discount reduces the
        //current price, so the decrease is then part of the period before the reduction
        if (!reducedByDiscount && ordered.Count > 0 && ordered[^1] is var (last, lastUtc) &&
            last.Price < last.PreviousPrice && last.Price.Equals(currentPrice))
        {
            var startUtc = lastUtc.AddDays(-LowestPriceDays);
            return ordered.Take(ordered.Count - 1).Where(x => x.DateUtc >= startUtc)
                .Aggregate(last.PreviousPrice,
                    (lowest, x) => Math.Min(lowest, Math.Min(x.Change.Price, x.Change.PreviousPrice)));
        }

        var sinceUtc = nowUtc.AddDays(-LowestPriceDays);
        return ordered.Where(x => x.DateUtc >= sinceUtc)
            .Aggregate(currentPrice, (lowest, x) => Math.Min(lowest, Math.Min(x.Change.Price, x.Change.PreviousPrice)));
    }
}
