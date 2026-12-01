using Grand.Mediator;

namespace Grand.Business.Core.Queries.Catalog;

/// <summary>
///     Whether a store has reservation products, published or not: a product taken off sale keeps its bookings
/// </summary>
public class HasReservationProductsQuery : IRequest<bool>
{
    public required string StoreId { get; set; }
}
