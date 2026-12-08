using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Mediator;

namespace Grand.Web.Commands.Models.Orders;

/// <summary>
///     Withdraws from the contract of an order: one merchandise return of everything still returnable, without a
///     reason, and the messages of a new return to the customer and the store owner
/// </summary>
public class ContractWithdrawalCommand : IRequest<MerchandiseReturnSubmitResult>
{
    public required Order Order { get; set; }

    /// <summary>
    ///     The name the customer gave, kept with the return
    /// </summary>
    public required string Name { get; set; }

    /// <summary>
    ///     The e-mail address the customer gave: one the order was placed with
    /// </summary>
    public required string Email { get; set; }

    /// <summary>
    ///     The language the customer read the form in
    /// </summary>
    public required string LanguageId { get; set; }

    /// <summary>
    ///     Host of the storefront request, which the messages' links use when it is one of the store's domains
    /// </summary>
    public DomainHost? Host { get; set; }
}
