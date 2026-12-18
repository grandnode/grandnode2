using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Domain.Catalog;
using Grand.Domain.Permissions;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Features.Models.Products;

namespace Grand.Web.Features.Handlers.Products;

public class GetStorefrontProductHandler : IRequestHandler<GetStorefrontProduct, Product?>
{
    private readonly IAclService _aclService;
    private readonly CatalogSettings _catalogSettings;
    private readonly IContextAccessor _contextAccessor;
    private readonly IPermissionService _permissionService;
    private readonly IProductService _productService;

    public GetStorefrontProductHandler(IProductService productService, IContextAccessor contextAccessor,
        IAclService aclService, IPermissionService permissionService, CatalogSettings catalogSettings)
    {
        _productService = productService;
        _contextAccessor = contextAccessor;
        _aclService = aclService;
        _permissionService = permissionService;
        _catalogSettings = catalogSettings;
    }

    public async Task<Product?> Handle(GetStorefrontProduct request, CancellationToken cancellationToken)
    {
        var product = await _productService.GetProductById(request.ProductId);
        if (product == null)
            return null;

        var customer = _contextAccessor.WorkContext.CurrentCustomer;

        //published? A catalog manager may preview an unpublished product
        if (!product.Published && !_catalogSettings.AllowViewUnpublishedProductPage &&
            !await _permissionService.Authorize(StandardPermission.ManageProducts, customer))
            return null;

        //ACL (access control list) and store access
        if (!_aclService.Authorize(product, customer) ||
            !_aclService.Authorize(product, _contextAccessor.StoreContext.CurrentStore.Id))
            return null;

        //availability dates; a catalog manager may preview a product outside its window
        if (!product.IsAvailable() && product.ProductTypeId != ProductType.Auction &&
            !await _permissionService.Authorize(StandardPermission.ManageProducts, customer))
            return null;

        return product;
    }
}
