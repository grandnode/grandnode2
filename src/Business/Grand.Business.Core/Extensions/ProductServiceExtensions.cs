using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Domain.Catalog;

namespace Grand.Business.Core.Extensions;

public static class ProductServiceExtensions
{
    /// <summary>
    ///     Gets a value indicating whether a product of the bundle was deleted. A bundle is sold whole, so such a
    ///     bundle cannot be bought; an unpublished product still belongs to it, as stores sell some products only
    ///     inside a bundle
    /// </summary>
    /// <param name="productService">Product service</param>
    /// <param name="product">Product; anything other than a bundle has no bundle products</param>
    /// <returns>True when the product is a bundle with a deleted product</returns>
    public static async Task<bool> HasDeletedBundleProduct(this IProductService productService, Product product)
    {
        if (product.ProductTypeId != ProductType.BundledProduct) return false;

        foreach (var item in product.BundleProducts)
            if (await productService.GetProductById(item.ProductId) == null)
                return true;

        return false;
    }
}
