using Grand.Business.Messages.DotLiquidDrops;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Mediator;

namespace Grand.Business.Messages.Commands.Tokens;

public class GetReservationTokensCommand : IRequest<LiquidReservation>
{
    public required OrderItem OrderItem { get; set; }
    public required Product Product { get; set; }

    /// <summary>
    ///     First slot the order item books
    /// </summary>
    public required ProductReservation Reservation { get; set; }

    public Customer? Customer { get; set; }
    public required Store Store { get; set; }
    public DomainHost? Host { get; set; }
    public required Language Language { get; set; }
}
