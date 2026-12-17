using Grand.Domain.Catalog;
using Grand.Mediator;

namespace Grand.Web.Features.Models.Products;

/// <summary>
///     The product as the current customer may see it on the storefront; null when it is missing or kept from the
///     customer. Every public endpoint that takes a product's id loads the product through this, so it answers a hidden
///     product the way it answers a missing one.
/// </summary>
public class GetStorefrontProduct : IRequest<Product?>
{
    public string? ProductId { get; set; }
}
