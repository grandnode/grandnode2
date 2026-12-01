using Grand.Business.Core.Queries.Catalog;
using Grand.Data;
using Grand.Domain.Catalog;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Mediator;

namespace Grand.Business.Catalog.Queries.Handlers;

public class HasReservationProductsQueryHandler : IRequestHandler<HasReservationProductsQuery, bool>
{
    private readonly ICacheBase _cacheBase;
    private readonly IRepository<Product> _productRepository;

    public HasReservationProductsQueryHandler(IRepository<Product> productRepository, ICacheBase cacheBase)
    {
        _productRepository = productRepository;
        _cacheBase = cacheBase;
    }

    public async Task<bool> Handle(HasReservationProductsQuery request, CancellationToken cancellationToken)
    {
        //asked on every account page, so the answer is cached until a product is added, changed or deleted
        return await _cacheBase.GetAsync(string.Format(CacheKey.PRODUCTS_RESERVATION_KEY, request.StoreId),
            () => _productRepository.AnyAsync(_productRepository.Table.Where(x =>
                x.ProductTypeId == ProductType.Reservation &&
                (!x.LimitedToStores || x.Stores.Contains(request.StoreId))), cancellationToken));
    }
}
