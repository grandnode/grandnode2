using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Domain.Catalog;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Services;

[TestClass]
public class ProductCategoryViewModelServiceTests
{
    private readonly Mock<IProductService> _productServiceMock = new();
    private readonly Mock<IProductCategoryService> _productCategoryServiceMock = new();
    private readonly Mock<IAdminDataScope<Product>> _scopeMock = new();
    private readonly ProductCategoryViewModelService _service;

    public ProductCategoryViewModelServiceTests()
    {
        _service = new ProductCategoryViewModelService(_productServiceMock.Object,
            new Mock<ICategoryService>().Object, _productCategoryServiceMock.Object, _scopeMock.Object);
    }

    private Product StoredProduct(params ProductCategory[] mappings)
    {
        var product = new Product { Id = "p1" };
        foreach (var mapping in mappings)
            product.ProductCategories.Add(mapping);
        _productServiceMock.Setup(x => x.GetProductById("p1", true)).ReturnsAsync(product);
        return product;
    }

    [TestMethod]
    [DataRow("vendor1", false)]
    [DataRow(null, true)]
    public async Task InsertProductCategoryModel_FeaturedIsTakenOnlyWhereThePanelShowsIt(string? vendorId,
        bool expected)
    {
        _scopeMock.Setup(x => x.DefaultVendorId).Returns(vendorId);
        StoredProduct();

        await _service.InsertProductCategoryModel(new ProductModel.ProductCategoryModel
            { ProductId = "p1", CategoryId = "c1", IsFeaturedProduct = true, DisplayOrder = 2 });

        _productCategoryServiceMock.Verify(x => x.InsertProductCategory(
            It.Is<ProductCategory>(m => m.IsFeaturedProduct == expected && m.DisplayOrder == 2), "p1"), Times.Once);
    }

    [TestMethod]
    [DataRow("vendor1", false, true, "c1", false)]
    [DataRow("vendor1", true, false, "c1", true)]
    //the featured choice belongs to the category it was made for
    [DataRow("vendor1", true, true, "c2", false)]
    [DataRow(null, false, true, "c1", true)]
    [DataRow(null, true, true, "c2", true)]
    public async Task UpdateProductCategoryModel_Featured(string? vendorId, bool stored, bool posted,
        string postedCategoryId, bool expected)
    {
        _scopeMock.Setup(x => x.DefaultVendorId).Returns(vendorId);
        var mapping = new ProductCategory { CategoryId = "c1", IsFeaturedProduct = stored };
        StoredProduct(mapping);

        await _service.UpdateProductCategoryModel(new ProductModel.ProductCategoryModel {
            Id = mapping.Id, ProductId = "p1", CategoryId = postedCategoryId, IsFeaturedProduct = posted
        });

        _productCategoryServiceMock.Verify(x => x.UpdateProductCategory(
            It.Is<ProductCategory>(m => m.CategoryId == postedCategoryId && m.IsFeaturedProduct == expected), "p1"),
            Times.Once);
    }
}
