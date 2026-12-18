using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Permissions;
using Grand.Infrastructure;
using Grand.Web.Features.Handlers.Products;
using Grand.Web.Features.Models.Products;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Products;

/// <summary>
///     A storefront endpoint gets a product only when the current customer may see it; a catalog manager may preview
///     one that is unpublished or outside its availability window
/// </summary>
[TestClass]
public class GetStorefrontProductHandlerTests
{
    private readonly Mock<IAclService> _aclServiceMock = new();
    private readonly CatalogSettings _catalogSettings = new();
    private readonly Customer _customer = new() { Id = "c1" };
    private readonly GetStorefrontProductHandler _handler;
    private readonly Mock<IPermissionService> _permissionServiceMock = new();
    private readonly Product _product = new() { Id = "p1", Published = true };

    public GetStorefrontProductHandlerTests()
    {
        var productServiceMock = new Mock<IProductService>();
        productServiceMock.Setup(x => x.GetProductById("p1", false)).ReturnsAsync(_product);
        var workContextMock = new Mock<IWorkContext>();
        workContextMock.Setup(x => x.CurrentCustomer).Returns(_customer);
        var storeContextMock = new Mock<IStoreContext>();
        storeContextMock.Setup(x => x.CurrentStore).Returns(new Domain.Stores.Store { Id = "s1" });
        var contextAccessorMock = new Mock<IContextAccessor>();
        contextAccessorMock.Setup(x => x.WorkContext).Returns(workContextMock.Object);
        contextAccessorMock.Setup(x => x.StoreContext).Returns(storeContextMock.Object);
        _aclServiceMock.Setup(x => x.Authorize(_product, _customer)).Returns(true);
        _aclServiceMock.Setup(x => x.Authorize(_product, "s1")).Returns(true);

        _handler = new GetStorefrontProductHandler(productServiceMock.Object, contextAccessorMock.Object,
            _aclServiceMock.Object, _permissionServiceMock.Object, _catalogSettings);
    }

    private Task<Product?> Handle(string productId = "p1")
    {
        return _handler.Handle(new GetStorefrontProduct { ProductId = productId }, CancellationToken.None);
    }

    private void GivenCatalogManager()
    {
        _permissionServiceMock.Setup(x => x.Authorize(StandardPermission.ManageProducts, _customer))
            .ReturnsAsync(true);
    }

    [TestMethod]
    public async Task VisibleProduct_ReturnsIt()
    {
        Assert.AreSame(_product, await Handle());
    }

    [TestMethod]
    public async Task MissingProduct_ReturnsNull()
    {
        Assert.IsNull(await Handle("unknown"));
    }

    [TestMethod]
    public async Task ProductLimitedToOtherCustomerGroups_ReturnsNull()
    {
        _aclServiceMock.Setup(x => x.Authorize(_product, _customer)).Returns(false);

        Assert.IsNull(await Handle());
    }

    [TestMethod]
    public async Task ProductLimitedToOtherStores_ReturnsNull()
    {
        _aclServiceMock.Setup(x => x.Authorize(_product, "s1")).Returns(false);

        Assert.IsNull(await Handle());
    }

    [TestMethod]
    public async Task UnpublishedProduct_ReturnsNull()
    {
        _product.Published = false;

        Assert.IsNull(await Handle());
    }

    [TestMethod]
    public async Task UnpublishedProduct_PagesOfUnpublishedProductsAllowed_ReturnsIt()
    {
        _product.Published = false;
        _catalogSettings.AllowViewUnpublishedProductPage = true;

        Assert.AreSame(_product, await Handle());
    }

    [TestMethod]
    public async Task UnpublishedProduct_CatalogManager_ReturnsIt()
    {
        _product.Published = false;
        GivenCatalogManager();

        Assert.AreSame(_product, await Handle());
    }

    [TestMethod]
    public async Task ProductOutsideItsAvailabilityWindow_ReturnsNull()
    {
        _product.AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(-1);

        Assert.IsNull(await Handle());
    }

    [TestMethod]
    public async Task ProductOutsideItsAvailabilityWindow_CatalogManager_ReturnsIt()
    {
        _product.AvailableStartDateTimeUtc = DateTime.UtcNow.AddDays(30);
        GivenCatalogManager();

        Assert.AreSame(_product, await Handle());
    }

    [TestMethod]
    public async Task AuctionOutsideItsAvailabilityWindow_ReturnsIt()
    {
        _product.ProductTypeId = ProductType.Auction;
        _product.AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(-1);

        Assert.AreSame(_product, await Handle());
    }

    [TestMethod]
    public async Task UnpublishedProduct_CatalogManagerOutsideItsGroups_ReturnsNull()
    {
        _product.Published = false;
        GivenCatalogManager();
        _aclServiceMock.Setup(x => x.Authorize(_product, _customer)).Returns(false);

        Assert.IsNull(await Handle());
    }
}
