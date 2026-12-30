using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Domain.Catalog;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Features.Handlers.Products;
using Grand.Web.Features.Models.Products;
using Moq;

namespace Grand.Web.Tests.Controllers;

internal static class StorefrontProductMediator
{
    /// <summary>
    ///     Lets a mocked mediator answer GetStorefrontProduct with the real handler, so a controller test runs through
    ///     the storefront visibility rule as the application does
    /// </summary>
    public static void AnswerStorefrontProduct(this Mock<IMediator> mediatorMock, IProductService productService,
        IContextAccessor contextAccessor, IAclService aclService, IPermissionService permissionService,
        CatalogSettings catalogSettings)
    {
        var handler = new GetStorefrontProductHandler(productService, contextAccessor, aclService, permissionService,
            catalogSettings);
        mediatorMock.Setup(x => x.Send(It.IsAny<GetStorefrontProduct>(), It.IsAny<CancellationToken>()))
            .Returns((IRequest<Product?> request, CancellationToken cancellationToken) =>
                handler.Handle((GetStorefrontProduct)request, cancellationToken));
    }
}
