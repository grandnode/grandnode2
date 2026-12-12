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
}
