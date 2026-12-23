using Grand.Domain.Orders;
using Grand.Mediator;

namespace Grand.Business.Core.Commands.Checkout.Orders;

/// <summary>
///     Cancels an order without shipments and gives back what it took. False when another caller cancelled the order
///     since this one read it: nothing is given back twice.
///     A cancellation that fails leaves the order's status as it was: send the command again to finish it
/// </summary>
public class CancelOrderCommand : IRequest<bool>
{
    public required Order Order { get; set; }
    public bool NotifyCustomer { get; set; }
    public bool NotifyStoreOwner { get; set; } = false;
}