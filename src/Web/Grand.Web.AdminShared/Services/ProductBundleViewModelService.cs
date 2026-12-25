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
        var bundle = await productService.GetProductById(model.ProductId, true)
            ?? throw new ArgumentException("No product found with the specified id");

        foreach (var id in model.SelectedProductIds)
        {
            if (id == bundle.Id || bundle.BundleProducts.Any(x => x.ProductId == id)) continue;

            var product = await productService.GetProductById(id);
            // scope.HasAccess: the popup's search is already scoped, but the posted ids are not - skip any
            // product the current panel (Store, Vendor) has no access to, so it cannot be bundled by id.
            // CanBeBundleComponent: the popup lists simple products only, the posted ids may be anything.
            if (product == null || !product.CanBeBundleComponent() || !await scope.HasAccess(product)) continue;

            var bundleProduct = new BundleProduct {
                ProductId = id,
                DisplayOrder = bundle.BundleProducts.Select(x => x.DisplayOrder).DefaultIfEmpty(0).Max() + 1,
                Quantity = 1
            };
            bundle.BundleProducts.Add(bundleProduct);
            await productService.InsertBundleProduct(bundleProduct, bundle.Id);
        }
    }

    public virtual async Task UpdateBundleProductModel(ProductModel.BundleProductModel model)
    {
        var product = await productService.GetProductById(model.ProductBundleId, true)
            ?? throw new ArgumentException("No product found with the specified id");
        var bundleProduct = product.BundleProducts.FirstOrDefault(x => x.Id == model.Id);
        if (bundleProduct == null)
            throw new ArgumentException("No bundle product found with the specified id");

        //the grid edits quantity and display order only, the product of a row is never changed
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
