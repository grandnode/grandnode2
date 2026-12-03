using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Domain.Catalog;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Catalog;
using System.Net;

namespace Grand.Web.AdminShared.Services;

public class ProductBundleViewModelService(
    IProductService productService,
    IAdminDataScope<Product> scope)
    : IProductBundleViewModelService
{
    public virtual async Task InsertBundleProductModel(ProductModel.AddBundleProductModel model)
    {
        var productId1 = await productService.GetProductById(model.ProductId, true)
            ?? throw new ArgumentException("No product found with the specified id");

        foreach (var id in model.SelectedProductIds)
        {
            var product = await productService.GetProductById(id);
            // scope.HasAccess: the popup's search is already scoped, but the posted ids are not - skip any
            // product the current panel (Store, Vendor) has no access to, so it cannot be bundled by id.
            if (product == null || !await scope.HasAccess(product)) continue;

            var existingBundleProducts = productId1.BundleProducts;
            if (model.ProductId != id)
                if (!existingBundleProducts.Any(x => x.ProductId == id))
                {
                    var bundle = new BundleProduct {
                        ProductId = id,
                        DisplayOrder = 1,
                        Quantity = 1
                    };
                    productId1.BundleProducts.Add(bundle);
                    await productService.InsertBundleProduct(bundle, productId1.Id);
                }
        }
    }

    public virtual async Task UpdateBundleProductModel(ProductModel.BundleProductModel model)
    {
        //the bundle grid posts the product of the row
        ArgumentException.ThrowIfNullOrEmpty(model.ProductId);
        var product = await productService.GetProductById(model.ProductBundleId, true)
            ?? throw new ArgumentException("No product found with the specified id");
        var bundleProduct = product.BundleProducts.FirstOrDefault(x => x.Id == model.Id);
        if (bundleProduct == null)
            throw new ArgumentException("No bundle product found with the specified id");

        //the product of the row may be deleted, the owner then edits the row to put a replacement in
        if (model.ProductId != bundleProduct.ProductId)
        {
            var replacement = await productService.GetProductById(model.ProductId);
            if (replacement == null || replacement.Id == product.Id || !await scope.HasAccess(replacement))
                throw new ArgumentException("No product found with the specified id");
        }

        bundleProduct.ProductId = model.ProductId;
        bundleProduct.Quantity = model.Quantity > 0 ? model.Quantity : 1;
        bundleProduct.DisplayOrder = model.DisplayOrder;
        await productService.UpdateBundleProduct(bundleProduct, product.Id);
    }

    public virtual async Task DeleteBundleProductModel(ProductModel.BundleProductModel model)
    {
        var product = await productService.GetProductById(model.ProductBundleId, true)
            ?? throw new ArgumentException("No product found with the specified id");
        var bundleProduct = product.BundleProducts.FirstOrDefault(x => x.Id == model.Id);
        if (bundleProduct == null)
            throw new ArgumentException("No bundle product found with the specified id");

        await productService.DeleteBundleProduct(bundleProduct, product.Id);
    }
}
