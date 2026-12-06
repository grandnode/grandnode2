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
    public async Task UpdateBundleProductModel_PostedProductId_DoesNotChangeProductOfRow()
    {
        var bundle = BundleWithDeletedProduct();
        SetupOwnershipForInsertTests(new Product { Id = "owned" }, new Product { Id = "not-owned" });

        await _productBundleViewModelService.UpdateBundleProductModel(new ProductModel.BundleProductModel {
            Id = "row", ProductBundleId = "main", ProductId = "owned", Quantity = 2, DisplayOrder = 4
        });

        var row = bundle.BundleProducts.Single();
        Assert.AreEqual("deleted", row.ProductId);
        Assert.AreEqual(2, row.Quantity);
        Assert.AreEqual(4, row.DisplayOrder);
    }

    [TestMethod]
    [DataRow(ProductType.GroupedProduct, false, false, false)]
    [DataRow(ProductType.Reservation, false, false, false)]
    [DataRow(ProductType.BundledProduct, false, false, false)]
    [DataRow(ProductType.Auction, false, false, false)]
    [DataRow(ProductType.SimpleProduct, true, false, false)]
    [DataRow(ProductType.SimpleProduct, false, true, false)]
    [DataRow(ProductType.SimpleProduct, false, false, true)]
    public async Task InsertBundleProductModel_ProductOtherThanSimple_NotInserted(ProductType productType,
        bool isGiftVoucher, bool isRecurring, bool enteredPrice)
    {
        var bundle = new Product { Id = "main" };
        _productServiceMock.Setup(p => p.GetProductById("main", It.IsAny<bool>())).ReturnsAsync(bundle);
        SetupOwnershipForInsertTests(
            new Product {
                Id = "owned", ProductTypeId = productType, IsGiftVoucher = isGiftVoucher, IsRecurring = isRecurring,
                EnteredPrice = enteredPrice
            },
            new Product { Id = "not-owned" });

        await _productBundleViewModelService.InsertBundleProductModel(new ProductModel.AddBundleProductModel {
            ProductId = "main", SelectedProductIds = ["owned"]
        });

        Assert.IsEmpty(bundle.BundleProducts);
        _productServiceMock.Verify(p => p.InsertBundleProduct(It.IsAny<BundleProduct>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task InsertBundleProductModel_NewRowsGoAfterTheLast()
    {
        var bundle = new Product { Id = "main" };
        bundle.BundleProducts.Add(new BundleProduct { Id = "row", ProductId = "existing", DisplayOrder = 5 });
        _productServiceMock.Setup(p => p.GetProductById("main", It.IsAny<bool>())).ReturnsAsync(bundle);
        foreach (var id in new[] { "first", "second" })
        {
            var product = new Product { Id = id };
            _productServiceMock.Setup(p => p.GetProductById(id, It.IsAny<bool>())).ReturnsAsync(product);
            _scopeMock.Setup(s => s.HasAccess(product)).ReturnsAsync(true);
        }

        await _productBundleViewModelService.InsertBundleProductModel(new ProductModel.AddBundleProductModel {
            ProductId = "main", SelectedProductIds = ["first", "second"]
        });

        Assert.AreEqual(6, bundle.BundleProducts.Single(x => x.ProductId == "first").DisplayOrder);
        Assert.AreEqual(7, bundle.BundleProducts.Single(x => x.ProductId == "second").DisplayOrder);
    }
}
