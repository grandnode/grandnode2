using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Mediator;

namespace Grand.Web.Commands.Models.Orders;

/// <summary>
///     Sends the link that opens the summary of a withdrawal from the contract of an order to the order's address the
///     visitor named; true when an e-mail was queued, which the page never tells
/// </summary>
public class SendContractWithdrawalLinkCommand : IRequest<bool>
{
    public required Order Order { get; set; }

    /// <summary>
    ///     The name the customer gave, carried by the link to the withdrawal
    /// </summary>
    public required string Name { get; set; }

    /// <summary>
    ///     The address the customer gave: one the order was placed with, where the link goes
    /// </summary>
    public required string Email { get; set; }

    public required DomainHost Host { get; set; }
}
