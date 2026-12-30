using Grand.Domain.Orders;

namespace Grand.Web.Services;

/// <summary>
///     The token that carries a withdrawal from the contract of an order to its confirmation: in the link sent to the
///     order's e-mail address, or in the summary shown to the visitor who may open the order. A time-limited protected
///     payload stored nowhere else
/// </summary>
public interface IContractWithdrawalLinkService
{
    /// <summary>
    ///     The token of the withdrawal the customer named the order, their name and the order's address for
    /// </summary>
    string Token(Order order, string name, string email);

    /// <summary>
    ///     The withdrawal a token carries in the store; null when it expired, was changed or is of another store
    /// </summary>
    ContractWithdrawalLink? Read(string? token, string storeId);
}

/// <summary>
///     A withdrawal on its way to the confirmation: the order, and the name and address the customer gave
/// </summary>
public record ContractWithdrawalLink(string OrderId, string Name, string Email);
