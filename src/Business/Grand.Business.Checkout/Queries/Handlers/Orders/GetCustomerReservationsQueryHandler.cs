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
        var query = from o in _orderRepository.Table
            where o.CustomerId == request.CustomerId && o.StoreId == request.StoreId && !o.Deleted &&
                  o.OrderStatusId != (int)OrderStatusSystem.Cancelled &&
                  o.OrderItems.Any(i => i.RentalStartDateUtc != null)
            select new {
                o.Id,
                ProductIds = o.OrderItems.Where(i => i.RentalStartDateUtc != null).Select(i => i.ProductId)
            };
        var orders = await _orderRepository.ToListAsync(query, cancellationToken);
        if (orders.Count == 0)
            return new PagedList<CustomerReservation>([], request.PageIndex, pageSize, 0);

        var orderIds = orders.Select(x => (string?)x.Id).ToList();
        //the products narrow the slots read by their index, as the orders alone have none
        var productIds = orders.SelectMany(x => x.ProductIds).Distinct().ToList();
        var reservationQuery = from r in _productReservationRepository.Table
            where productIds.Contains(r.ProductId) && orderIds.Contains(r.OrderId)
            group r by new { r.OrderId, r.OrderItemId, r.ProductId }
            into g
            select new CustomerReservation {
                OrderId = g.Key.OrderId!,
                OrderItemId = g.Key.OrderItemId,
                ProductId = g.Key.ProductId,
                FirstDate = g.Min(x => x.Date),
                LastDate = g.Max(x => x.Date),
                Resource = g.First().Resource,
                Parameter = g.First().Parameter
            };
        //one customer's reservations are few, so they are read once and ordered and paged here;
        //a stored date is read back in UTC (MongoDB) or local time (LiteDB)
        var reservations = await _productReservationRepository.ToListAsync(reservationQuery, cancellationToken);
        foreach (var reservation in reservations)
        {
            reservation.FirstDate = reservation.FirstDate.ToUniversalTime();
            reservation.LastDate = reservation.LastDate.ToUniversalTime();
        }

        var upcoming = reservations.Where(x => x.LastDate >= request.UpcomingFromUtc)
            .OrderBy(x => x.FirstDate).ThenBy(x => x.OrderId).ThenBy(x => x.OrderItemId);
        var past = reservations.Where(x => x.LastDate < request.UpcomingFromUtc)
            .OrderByDescending(x => x.FirstDate).ThenBy(x => x.OrderId).ThenBy(x => x.OrderItemId);

        return new PagedList<CustomerReservation>(upcoming.Concat(past), request.PageIndex, pageSize);
    }
}
