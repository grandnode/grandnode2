using Grand.Domain.Orders;
using Grand.Mediator;

namespace Grand.Web.Commands.Models.Orders;

/// <summary>
///     Withdraws from the contract of an order nothing of which has been shipped yet: the order is cancelled, with the
///     messages of a cancellation to the customer and the store owner. False when the order cannot be cancelled so
/// </summary>
public class ContractWithdrawalCancelCommand : IRequest<bool>
{
    public required Order Order { get; set; }

    /// <summary>
    ///     The name the customer gave, kept in the staff note
    /// </summary>
    public required string Name { get; set; }

    /// <summary>
    ///     The e-mail address the customer gave: one the order was placed with
    /// </summary>
    public required string Email { get; set; }
}
