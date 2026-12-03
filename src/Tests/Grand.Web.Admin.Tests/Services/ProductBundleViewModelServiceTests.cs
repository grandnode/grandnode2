using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Domain.Catalog;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Services;

[TestClass]
public class ProductBundleViewModelServiceTests
{
    private Mock<IProductService> _productServiceMock;
    private ProductBundleViewModelService _productBundleViewModelService;
    private Mock<IAdminDataScope<Product>> _scopeMock;

    public ProductBundleViewModelServiceTests()
    {
        _productServiceMock = new Mock<IProductService>();
        _scopeMock = new Mock<IAdminDataScope<Product>>();
        _productBundleViewModelService = new ProductBundleViewModelService(_productServiceMock.Object, _scopeMock.Object);
    }

    private void SetupOwnershipForInsertTests(Product ownedProduct, Product notOwnedProduct)
    {
        _productServiceMock.Setup(p => p.GetProductById(ownedProduct.Id, It.IsAny<bool>())).ReturnsAsync(ownedProduct);
        _productServiceMock.Setup(p => p.GetProductById(notOwnedProduct.Id, It.IsAny<bool>())).ReturnsAsync(notOwnedProduct);
        _scopeMock.Setup(s => s.HasAccess(ownedProduct)).ReturnsAsync(true);
        _scopeMock.Setup(s => s.HasAccess(notOwnedProduct)).ReturnsAsync(false);
    }

    [TestMethod]
    public async Task InsertBundleProductModel_DropsNotOwnedSelectedId()
    {
        var mainProduct = new Product { Id = "main" };
        var owned = new Product { Id = "owned" };
        var notOwned = new Product { Id = "not-owned" };
        _productServiceMock.Setup(p => p.GetProductById("main", It.IsAny<bool>())).ReturnsAsync(mainProduct);
        SetupOwnershipForInsertTests(owned, notOwned);

        var model = new ProductModel.AddBundleProductModel {
            ProductId = "main",
            SelectedProductIds = ["owned", "not-owned"]
        };
        await _productBundleViewModelService.InsertBundleProductModel(model);

        Assert.IsTrue(mainProduct.BundleProducts.Any(x => x.ProductId == "owned"),
            "The owned selected product should be inserted.");
        Assert.IsFalse(mainProduct.BundleProducts.Any(x => x.ProductId == "not-owned"),
            "A not-owned selected product must be silently dropped, not inserted.");
        _productServiceMock.Verify(p => p.InsertBundleProduct(It.Is<BundleProduct>(r => r.ProductId == "not-owned"), It.IsAny<string>()), Times.Never);
    }

    private Product BundleWithDeletedProduct()
    {
        var bundle = new Product { Id = "main" };
        bundle.BundleProducts.Add(new BundleProduct { Id = "row", ProductId = "deleted", Quantity = 1 });
        _productServiceMock.Setup(p => p.GetProductById("main", It.IsAny<bool>())).ReturnsAsync(bundle);
        return bundle;
    }

    [TestMethod]
    public async Task UpdateBundleProductModel_DeletedProduct_RowStillEditable()
    {
        var bundle = BundleWithDeletedProduct();

        await _productBundleViewModelService.UpdateBundleProductModel(new ProductModel.BundleProductModel {
            Id = "row", ProductBundleId = "main", ProductId = "deleted", Quantity = 3, DisplayOrder = 2
        });

        Assert.AreEqual(3, bundle.BundleProducts.Single().Quantity);
        _productServiceMock.Verify(p => p.UpdateBundleProduct(bundle.BundleProducts.Single(), "main"), Times.Once);
    }

    [TestMethod]
    public async Task UpdateBundleProductModel_DeletedProduct_ReplacedByOwnedProduct()
    {
        var bundle = BundleWithDeletedProduct();
        SetupOwnershipForInsertTests(new Product { Id = "owned" }, new Product { Id = "not-owned" });

        await _productBundleViewModelService.UpdateBundleProductModel(new ProductModel.BundleProductModel {
            Id = "row", ProductBundleId = "main", ProductId = "owned", Quantity = 1
        });

        Assert.AreEqual("owned", bundle.BundleProducts.Single().ProductId);
    }

    [TestMethod]
    public async Task UpdateBundleProductModel_ReplacementNotOwned_Throws()
    {
        var bundle = BundleWithDeletedProduct();
        SetupOwnershipForInsertTests(new Product { Id = "owned" }, new Product { Id = "not-owned" });

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            _productBundleViewModelService.UpdateBundleProductModel(new ProductModel.BundleProductModel {
                Id = "row", ProductBundleId = "main", ProductId = "not-owned", Quantity = 1
            }));

        Assert.AreEqual("deleted", bundle.BundleProducts.Single().ProductId);
        _productServiceMock.Verify(p => p.UpdateBundleProduct(It.IsAny<BundleProduct>(), It.IsAny<string>()), Times.Never);
    }
}
