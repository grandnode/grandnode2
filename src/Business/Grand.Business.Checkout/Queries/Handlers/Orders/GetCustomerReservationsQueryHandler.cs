using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;
using Grand.Mediator;

namespace Grand.Business.Checkout.Queries.Handlers.Orders;

public class GetCustomerReservationsQueryHandler : IRequestHandler<GetCustomerReservationsQuery,
    IPagedList<CustomerReservation>>
{
    private readonly IRepository<Order> _orderRepository;
    private readonly IRepository<ProductReservation> _productReservationRepository;

    public GetCustomerReservationsQueryHandler(IRepository<Order> orderRepository,
        IRepository<ProductReservation> productReservationRepository)
    {
        _orderRepository = orderRepository;
        _productReservationRepository = productReservationRepository;
    }

    public async Task<IPagedList<CustomerReservation>> Handle(GetCustomerReservationsQuery request,
        CancellationToken cancellationToken)
    {
        var pageSize = Math.Max(request.PageSize, 1);

        //a reservation item has its first date on the order item, so only the orders with one are read
        var orders = await _orderRepository.ToListAsync(_orderRepository.Table
            .Where(x => x.CustomerId == request.CustomerId && x.StoreId == request.StoreId && !x.Deleted &&
                        x.OrderStatusId != (int)OrderStatusSystem.Cancelled &&
                        x.OrderItems.Any(i => i.RentalStartDateUtc != null))
            .Select(x => new {
                x.Id,
                ProductIds = x.OrderItems.Where(i => i.RentalStartDateUtc != null).Select(i => i.ProductId)
            }), cancellationToken);
        if (orders.Count == 0)
            return new PagedList<CustomerReservation>([], request.PageIndex, pageSize, 0);

        var orderIds = orders.Select(x => (string?)x.Id).ToList();
        //the products narrow the slots read by their index, as the orders alone have none
        var productIds = orders.SelectMany(x => x.ProductIds).Distinct().ToList();
        var reservations = _productReservationRepository.Table
            .Where(x => productIds.Contains(x.ProductId) && orderIds.Contains(x.OrderId))
            .GroupBy(x => new { x.OrderId, x.OrderItemId, x.ProductId })
            .Select(g => new CustomerReservation {
                OrderId = g.Key.OrderId!,
                OrderItemId = g.Key.OrderItemId,
                ProductId = g.Key.ProductId,
                FirstDate = g.Min(x => x.Date),
                LastDate = g.Max(x => x.Date),
                Resource = g.First().Resource,
                Parameter = g.First().Parameter
            });

        var upcoming = reservations.Where(x => x.LastDate >= request.UpcomingFromUtc)
            .OrderBy(x => x.FirstDate).ThenBy(x => x.OrderItemId);
        var past = reservations.Where(x => x.LastDate < request.UpcomingFromUtc)
            .OrderByDescending(x => x.FirstDate).ThenBy(x => x.OrderItemId);
        var upcomingCount = await _productReservationRepository.CountAsync(upcoming, cancellationToken);
        var pastCount = await _productReservationRepository.CountAsync(past, cancellationToken);

        //one list paged across both parts: a page may end the upcoming ones and begin the past ones
        var skip = (long)request.PageIndex * pageSize;
        var rows = new List<CustomerReservation>();
        if (skip < upcomingCount)
            rows.AddRange(await _productReservationRepository.ToListAsync(
                upcoming.Skip((int)skip).Take(pageSize), cancellationToken));
        if (rows.Count < pageSize && skip + rows.Count < upcomingCount + pastCount)
            rows.AddRange(await _productReservationRepository.ToListAsync(
                past.Skip((int)Math.Max(skip - upcomingCount, 0)).Take(pageSize - rows.Count), cancellationToken));

        return new PagedList<CustomerReservation>(rows, request.PageIndex, pageSize, upcomingCount + pastCount);
    }
}
