using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Orders;
using Grand.Mediator;

namespace Grand.Business.Checkout.Queries.Handlers.Orders;

public class
    GetMerchandiseReturnQueryHandler : IRequestHandler<GetMerchandiseReturnQuery, IPagedList<MerchandiseReturn>>
{
    private readonly IRepository<MerchandiseReturn> _merchandiseReturnRepository;

    public GetMerchandiseReturnQueryHandler(IRepository<MerchandiseReturn> merchandiseReturnRepository)
    {
        _merchandiseReturnRepository = merchandiseReturnRepository;
    }

    public async Task<IPagedList<MerchandiseReturn>> Handle(GetMerchandiseReturnQuery request,
        CancellationToken cancellationToken)
    {
        var query = from p in _merchandiseReturnRepository.Table
            select p;

        if (!string.IsNullOrEmpty(request.StoreId))
            query = query.Where(rr => request.StoreId == rr.StoreId);

        if (!string.IsNullOrEmpty(request.CustomerId))
            query = query.Where(rr => request.CustomerId == rr.CustomerId);

        if (!string.IsNullOrEmpty(request.VendorId))
            query = query.Where(rr => request.VendorId == rr.VendorId);

        if (!string.IsNullOrEmpty(request.OwnerId))
            query = query.Where(rr => request.OwnerId == rr.OwnerId);

        if (!string.IsNullOrEmpty(request.OrderId))
            query = query.Where(rr => request.OrderId == rr.OrderId);

        //the sales employee of the order, copied to the return when it was made
        if (!string.IsNullOrEmpty(request.SalesEmployeeId))
            query = query.Where(rr => rr.SeId == request.SalesEmployeeId);

        if (request.Rs.HasValue)
        {
            var returnStatusId = (int)request.Rs.Value;
            query = query.Where(rr => rr.MerchandiseReturnStatusId == returnStatusId);
        }

        if (!string.IsNullOrEmpty(request.OrderItemId))
            query = query.Where(rr => rr.MerchandiseReturnItems.Any(x => x.OrderItemId == request.OrderItemId));

        if (!string.IsNullOrEmpty(request.ReturnShippingProvider))
            query = query.Where(rr =>
                rr.ReturnShipping != null && rr.ReturnShipping.ProviderSystemName == request.ReturnShippingProvider);

        if (!string.IsNullOrEmpty(request.ReasonId))
            query = query.Where(rr => rr.MerchandiseReturnItems.Any(x => x.ReasonId == request.ReasonId));

        if (request.OpenOnly)
            query = query.Where(rr => rr.MerchandiseReturnStatusId == (int)MerchandiseReturnStatus.Pending ||
                                      rr.MerchandiseReturnStatusId == (int)MerchandiseReturnStatus.Accepted ||
                                      rr.MerchandiseReturnStatusId == (int)MerchandiseReturnStatus.Received);

        if (request.ContractWithdrawalOnly)
            query = query.Where(rr => rr.ContractWithdrawal);

        if (request.CreatedFromUtc.HasValue)
            query = query.Where(rr => request.CreatedFromUtc.Value <= rr.CreatedOnUtc);

        if (request.CreatedToUtc.HasValue)
            query = query.Where(rr => request.CreatedToUtc.Value >= rr.CreatedOnUtc);

        query = query.OrderByDescending(rr => rr.CreatedOnUtc);

        return await _merchandiseReturnRepository.PagedAsync(query, request.PageIndex, request.PageSize, cancellationToken);
    }
}