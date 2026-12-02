using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain;
using Grand.Mediator;

namespace Grand.Business.Core.Queries.Checkout.Orders;

/// <summary>
///     What a customer booked in a store, one row per order item: the upcoming ones first, the soonest first, then
///     the past ones, the latest first. A cancelled or deleted order books nothing.
/// </summary>
public class GetCustomerReservationsQuery : IRequest<IPagedList<CustomerReservation>>
{
    public required string CustomerId { get; set; }
    public required string StoreId { get; set; }

    /// <summary>Reservations whose last slot starts before this moment are past.</summary>
    public DateTime UpcomingFromUtc { get; set; }

    public int PageIndex { get; set; }
    public int PageSize { get; set; } = int.MaxValue;
}
