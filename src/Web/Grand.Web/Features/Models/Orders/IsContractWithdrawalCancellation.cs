using Grand.Domain.Orders;
using Grand.Mediator;

namespace Grand.Web.Features.Models.Orders;

/// <summary>
///     Whether a withdrawal from the contract of the order cancels it: nothing of it has been shipped yet, so there is
///     nothing to send back
/// </summary>
public class IsContractWithdrawalCancellation : IRequest<bool>
{
    public required Order Order { get; set; }
}
