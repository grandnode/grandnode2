using Grand.Domain.Orders;
using Grand.Mediator;

namespace Grand.Business.Core.Commands.Checkout.Orders;

/// <summary>
///     Cancels an order without shipments and gives back what it took. The order is read again under a lock, so
///     <see cref="Order" /> may be an old copy; its status and payment fields are brought up to date by a cancel.
///     False when nothing was cancelled: another caller cancelled or deleted the order since this one read it, so
///     nothing is given back twice, or <see cref="OnlyIfUnpaid" /> refused it
/// </summary>
public class CancelOrderCommand : IRequest<bool>
{
    public required Order Order { get; set; }
    public bool NotifyCustomer { get; set; }
    public bool NotifyStoreOwner { get; set; } = false;

    /// <summary>
    ///     For a cancel nobody decides on after looking at the payment (the expiry task, the customer cancelling an
    ///     unpaid order): refused unless the stored order is still pending and unshipped, and neither it nor its
    ///     payment transaction has money taken or held
    /// </summary>
    public bool OnlyIfUnpaid { get; set; }
}