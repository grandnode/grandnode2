using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Web.Models.Customer;
using Grand.Mediator;

namespace Grand.Web.Commands.Models.Customers;

/// <summary>
///     Returns whether a newsletter activation e-mail was sent
/// </summary>
public class UpdateCustomerInfoCommand : IRequest<bool>
{
    public required Customer Customer { get; set; }
    public required Domain.Stores.Store Store { get; set; }
    public required Domain.Stores.DomainHost Host { get; set; }
    public required Domain.Localization.Language Language { get; set; }
    public required CustomerInfoModel Model { get; set; }
    public required IList<CustomAttribute> CustomerAttributes { get; set; }
    public Customer? OriginalCustomerIfImpersonated { get; set; }
}