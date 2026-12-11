using Grand.Business.Core.Interfaces.Catalog.Collections;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Queries.Catalog;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Media;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Features.Handlers.Catalog;
using Grand.Web.Features.Models.Catalog;
using Grand.Web.Features.Models.Products;
using Grand.Web.Models.Catalog;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Catalog;

[TestClass]
public class GetCollectionFeaturedProductsHandlerTests
{
    private readonly GetCollectionFeaturedProductsHandler _handler;
    private readonly Mock<IMediator> _mediatorMock;
    private readonly Mock<IProductService> _productServiceMock;

    public GetCollectionFeaturedProductsHandlerTests()
    {
        var collectionServiceMock = new Mock<ICollectionService>();
        collectionServiceMock.Setup(s => s.GetAllCollectionFeaturedProductsOnHomePage(It.IsAny<CatalogAccess>()))
            .ReturnsAsync(new List<Collection> { new() { Id = "collection-1" } });

        _mediatorMock = new Mock<IMediator>();
        _mediatorMock.Setup(m => m.Send(It.IsAny<GetSearchProductsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new PagedList<Product>(new List<Product> { new() { Id = "product-1" } }, 0, 10),
                (IList<string>)new List<string>()));
        //each request prepares its own overview, as prices depend on the customer
        _mediatorMock.Setup(m => m.Send(It.IsAny<GetProductOverview>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((GetProductOverview request, CancellationToken _) =>
                request.Products.Select(x => new ProductOverviewModel { Id = x.Id }).ToList());

        _productServiceMock = new Mock<IProductService>();
        _productServiceMock.Setup(s => s.GetProductsByIds(It.IsAny<string[]>(), It.IsAny<CatalogAccess>()))
            .ReturnsAsync((string[] ids, CatalogAccess _) => ids.Select(id => new Product { Id = id }).ToList());

        var translationServiceMock = new Mock<IRequestTranslationService>();
        translationServiceMock.Setup(s => s.GetResource(It.IsAny<string>())).Returns("{0}");

        var cacheBase = new MemoryCacheBase(new MemoryCache(new MemoryCacheOptions()), new Mock<IMediator>().Object,
            new CacheConfig { DefaultCacheTimeMinutes = 1 });

        _handler = new GetCollectionFeaturedProductsHandler(_mediatorMock.Object, collectionServiceMock.Object,
            _productServiceMock.Object, cacheBase, new Mock<IPictureService>().Object, translationServiceMock.Object,
            new MediaSettings(), new CatalogSettings(), new AccessControlConfig());
    }

    private Task<IList<CollectionModel>> Handle()
    {
        return _handler.Handle(new GetCollectionFeaturedProducts {
            Customer = new Customer(),
            Store = new Domain.Stores.Store { Id = "store-1" },
            Language = new Language { Id = "lang-1" }
        }, CancellationToken.None);
    }

    [TestMethod]
    public async Task Handle_SecondRequest_DoesNotChangeTheModelOfTheFirst()
    {
        var first = await Handle();
        var firstProducts = first.Single().FeaturedProducts;

        var second = await Handle();

        Assert.AreNotSame(first.Single(), second.Single());
        Assert.AreSame(firstProducts, first.Single().FeaturedProducts);
        Assert.AreEqual("product-1", second.Single().FeaturedProducts.Single().Id);
    }

    [TestMethod]
    public async Task Handle_SecondRequest_DoesNotSearchProductsAgain()
    {
        await Handle();
        await Handle();

        _mediatorMock.Verify(m => m.Send(It.IsAny<GetSearchProductsQuery>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _productServiceMock.Verify(
            s => s.GetProductsByIds(It.Is<string[]>(ids => ids.SequenceEqual(new[] { "product-1" })),
                It.IsAny<CatalogAccess>()), Times.Exactly(2));
    }

    [TestMethod]
    public async Task Handle_ProductNotAvailableToCustomer_LeavesFeaturedProductsEmpty()
    {
        _productServiceMock.Setup(s => s.GetProductsByIds(It.IsAny<string[]>(), It.IsAny<CatalogAccess>()))
            .ReturnsAsync(new List<Product>());

        var model = await Handle();

        Assert.AreEqual("collection-1", model.Single().Id);
        Assert.AreEqual(0, model.Single().FeaturedProducts.Count);
    }
}
