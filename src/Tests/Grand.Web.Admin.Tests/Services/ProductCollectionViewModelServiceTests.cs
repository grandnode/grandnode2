using Grand.Business.Core.Interfaces.Catalog.Collections;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Domain.Catalog;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Services;

[TestClass]
public class ProductCollectionViewModelServiceTests
{
    private readonly Mock<IProductService> _productServiceMock = new();
    private readonly Mock<IProductCollectionService> _productCollectionServiceMock = new();
    private readonly Mock<IAdminDataScope<Product>> _scopeMock = new();
    private readonly ProductCollectionViewModelService _service;

    public ProductCollectionViewModelServiceTests()
    {
        _service = new ProductCollectionViewModelService(_productServiceMock.Object,
            new Mock<ICollectionService>().Object, _productCollectionServiceMock.Object, _scopeMock.Object);
    }

    private Product StoredProduct(params ProductCollection[] mappings)
    {
        var product = new Product { Id = "p1" };
        foreach (var mapping in mappings)
            product.ProductCollections.Add(mapping);
        _productServiceMock.Setup(x => x.GetProductById("p1", true)).ReturnsAsync(product);
        return product;
    }

    [TestMethod]
    [DataRow("vendor1", false)]
    [DataRow(null, true)]
    public async Task InsertProductCollection_FeaturedIsTakenOnlyWhereThePanelShowsIt(string? vendorId,
        bool expected)
    {
        _scopeMock.Setup(x => x.DefaultVendorId).Returns(vendorId);
        StoredProduct();

        await _service.InsertProductCollection(new ProductModel.ProductCollectionModel
            { ProductId = "p1", CollectionId = "c1", IsFeaturedProduct = true, DisplayOrder = 2 });

        _productCollectionServiceMock.Verify(x => x.InsertProductCollection(
            It.Is<ProductCollection>(m => m.IsFeaturedProduct == expected && m.DisplayOrder == 2), "p1"), Times.Once);
    }

    [TestMethod]
    [DataRow("vendor1", false, true, "c1", false)]
    [DataRow("vendor1", true, false, "c1", true)]
    //the featured choice belongs to the collection it was made for
    [DataRow("vendor1", true, true, "c2", false)]
    [DataRow(null, false, true, "c1", true)]
    [DataRow(null, true, true, "c2", true)]
    public async Task UpdateProductCollection_Featured(string? vendorId, bool stored, bool posted,
        string postedCollectionId, bool expected)
    {
        _scopeMock.Setup(x => x.DefaultVendorId).Returns(vendorId);
        var mapping = new ProductCollection { CollectionId = "c1", IsFeaturedProduct = stored };
        StoredProduct(mapping);

        await _service.UpdateProductCollection(new ProductModel.ProductCollectionModel {
            Id = mapping.Id, ProductId = "p1", CollectionId = postedCollectionId, IsFeaturedProduct = posted
        });

        _productCollectionServiceMock.Verify(x => x.UpdateProductCollection(
            It.Is<ProductCollection>(m => m.CollectionId == postedCollectionId && m.IsFeaturedProduct == expected), "p1"),
            Times.Once);
    }
}
