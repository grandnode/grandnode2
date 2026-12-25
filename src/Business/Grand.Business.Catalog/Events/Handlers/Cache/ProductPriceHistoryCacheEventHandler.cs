using Grand.Domain.Catalog;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Infrastructure.Events;
using Grand.Mediator;

namespace Grand.Business.Catalog.Events.Handlers.Cache;

/// <summary>
///     Price changes are only ever added: a new one clears the cached changes of its product
/// </summary>
public class ProductPriceHistoryCacheEventHandler : INotificationHandler<EntityInserted<ProductPriceHistory>>
{
    private readonly ICacheBase _cacheBase;

    public ProductPriceHistoryCacheEventHandler(ICacheBase cacheBase)
    {
        _cacheBase = cacheBase;
    }

    public async Task Handle(EntityInserted<ProductPriceHistory> notification, CancellationToken cancellationToken)
    {
        await _cacheBase.RemoveAsync(string.Format(CacheKey.PRODUCTPRICEHISTORY_BY_PRODUCT_KEY,
            notification.Entity.ProductId));
    }
}
