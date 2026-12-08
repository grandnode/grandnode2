using Grand.Domain.Orders;
using Grand.Mediator;

namespace Grand.Web.Features.Models.Orders;

/// <summary>
///     The order of the store a withdrawal from the contract names: its number and the e-mail address it was placed
///     with must both match; null otherwise, whatever did not match
/// </summary>
public class GetContractWithdrawalOrder : IRequest<Order?>
{
    public string? OrderNumber { get; set; }
    public string? Email { get; set; }
    public required string StoreId { get; set; }
}
