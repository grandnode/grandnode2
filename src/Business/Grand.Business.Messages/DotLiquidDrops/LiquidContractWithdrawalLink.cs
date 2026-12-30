using DotLiquid;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using System.Net;

namespace Grand.Business.Messages.DotLiquidDrops;

/// <summary>
///     The link that opens the summary of a withdrawal from the contract of an order, to confirm it. The token is stored
///     nowhere, so it reaches the template here
/// </summary>
public class LiquidContractWithdrawalLink : Drop
{
    private readonly Order _order;
    private readonly string _token;
    private readonly string url;

    public LiquidContractWithdrawalLink(Order order, Store store, DomainHost host, string token)
    {
        _order = order;
        _token = token;
        url = host?.Url.Trim('/') ?? store.Url.Trim('/');
        AdditionalTokens = new Dictionary<string, string>();
    }

    public string OrderNumber => _order.OrderNumber.ToString();

    public string Url => $"{url}/withdrawal/confirm?token={WebUtility.UrlEncode(_token)}";

    public IDictionary<string, string> AdditionalTokens { get; set; }
}
