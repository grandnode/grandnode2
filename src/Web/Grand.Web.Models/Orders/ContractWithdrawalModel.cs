using Grand.Infrastructure.ModelBinding;
using Grand.Infrastructure.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Grand.Web.Models.Orders;

/// <summary>
///     The withdrawal from the contract of an order: the customer names the order, the e-mail address it was placed
///     with and themselves, then confirms on a summary. No reason is asked for
/// </summary>
public class ContractWithdrawalModel : BaseModel
{
    [GrandResourceDisplayName("MerchandiseReturns.Withdrawal.OrderNumber")]
    public string? OrderNumber { get; set; }

    [GrandResourceDisplayName("MerchandiseReturns.Withdrawal.Email")]
    public string? Email { get; set; }

    [GrandResourceDisplayName("MerchandiseReturns.Withdrawal.Name")]
    public string? Name { get; set; }

    /// <summary>Set by the server only: the number of items the withdrawal covers, shown on the summary</summary>
    [BindNever]
    public int Quantity { get; set; }

    /// <summary>Set by the server only: nothing of the order was shipped yet, so the withdrawal cancels it</summary>
    [BindNever]
    public bool CancelsOrder { get; set; }

    /// <summary>
    ///     Set by the server only: the token of the summary, which the confirmation posts. The order, the name and the
    ///     address come from it, never from fields the visitor could change
    /// </summary>
    [BindNever]
    public string? Token { get; set; }

    /// <summary>Set by the server only: the answer shown once the form is sent or the withdrawal is saved</summary>
    [BindNever]
    public string? Result { get; set; }
}
