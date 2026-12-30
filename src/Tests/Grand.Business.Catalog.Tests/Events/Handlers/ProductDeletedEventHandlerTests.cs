using Grand.Business.Catalog.Events.Handlers;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Seo;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Infrastructure.Events;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Catalog.Tests.Events.Handlers;

[TestClass]
public class ProductDeletedEventHandlerTests
{
    private IRepository<CustomerGroupProduct> _customerGroupProductRepository;
    private IRepository<Customer> _customerRepository;
    private IRepository<EntityUrl> _entityUrlRepository;
    private ProductDeletedEventHandler _handler;
    private IRepository<ProductDeleted> _productDeletedRepository;
    private IRepository<ProductPriceHistory> _productPriceHistoryRepository;
    private IRepository<ProductReservation> _productReservationRepository;
    private IRepository<ProductReview> _productReviewRepository;
    private IRepository<ProductTag> _productTagRepository;
    private Mock<IProductTagService> _productTagService;
    private Mock<ICacheBase> _cacheMock;
    private IRepository<Product> _repository;

    public ProductDeletedEventHandlerTests()
    {
        _repository = new MongoDBRepositoryTest<Product>();
        _customerGroupProductRepository = new MongoDBRepositoryTest<CustomerGroupProduct>();
        _customerRepository = new MongoDBRepositoryTest<Customer>();
        _entityUrlRepository = new MongoDBRepositoryTest<EntityUrl>();
        _productTagRepository = new MongoDBRepositoryTest<ProductTag>();
        _productReviewRepository = new MongoDBRepositoryTest<ProductReview>();
        _productDeletedRepository = new MongoDBRepositoryTest<ProductDeleted>();
        _productReservationRepository = new MongoDBRepositoryTest<ProductReservation>();
        _productPriceHistoryRepository = new MongoDBRepositoryTest<ProductPriceHistory>();
        _productTagService = new Mock<IProductTagService>();
        _cacheMock = new Mock<ICacheBase>();
        _handler = new ProductDeletedEventHandler(_repository, _customerGroupProductRepository,
            _customerRepository, _entityUrlRepository, _productTagRepository, _productReviewRepository,
            _productDeletedRepository, _productReservationRepository, _productPriceHistoryRepository,
            _cacheMock.Object);
    }


    [TestMethod]
    public async Task HandleTest()
    {
        //Arrange
        var product = new Product();
        product.RecommendedProduct.Add("1");
        product.RelatedProducts.Add(new RelatedProduct { ProductId2 = "1" });
        product.CrossSellProduct.Add("1");
        product.SimilarProducts.Add(new SimilarProduct { ProductId2 = "1" });
        await _repository.InsertAsync(product);
        //Act
        await _handler.Handle(new EntityDeleted<Product>(new Product { Id = "1" }), CancellationToken.None);

        //Assert
        var result = _repository.Table.FirstOrDefault(x => x.Id == product.Id);
        Assert.IsNotNull(result);
        Assert.IsEmpty(result.RelatedProducts);
        Assert.IsEmpty(result.RecommendedProduct);
        Assert.IsEmpty(result.CrossSellProduct);
        Assert.IsEmpty(result.SimilarProducts);
        _cacheMock.Verify(c => c.RemoveByPrefix(CacheKey.PRODUCTS_PATTERN_KEY, true), Times.Once);
    }

    [TestMethod]
    public async Task Handle_DeletesVacantSlotsOfTheProductOnly()
    {
        //Arrange
        await _productReservationRepository.InsertAsync(new ProductReservation { Id = "vacant", ProductId = "1", OrderId = "" });
        await _productReservationRepository.InsertAsync(new ProductReservation { Id = "vacant-null", ProductId = "1" });
        await _productReservationRepository.InsertAsync(new ProductReservation {
            Id = "held", ProductId = "1", OrderId = "", HeldByCustomerId = "c1", HeldUntilUtc = DateTime.UtcNow.AddMinutes(10)
        });
        await _productReservationRepository.InsertAsync(new ProductReservation { Id = "booked", ProductId = "1", OrderId = "order1" });
        await _productReservationRepository.InsertAsync(new ProductReservation { Id = "other", ProductId = "2", OrderId = "" });

        //Act
        await _handler.Handle(new EntityDeleted<Product>(new Product { Id = "1" }), CancellationToken.None);

        //Assert
        var left = _productReservationRepository.Table.Select(x => x.Id).OrderBy(x => x).ToList();
        CollectionAssert.AreEqual(new[] { "booked", "other" }, left);
    }

    [TestMethod]
    public async Task Handle_DeletesThePriceHistoryOfTheProductOnly()
    {
        //Arrange
        await _productPriceHistoryRepository.InsertAsync(new ProductPriceHistory { Id = "own", ProductId = "1" });
        await _productPriceHistoryRepository.InsertAsync(new ProductPriceHistory { Id = "other", ProductId = "2" });

        //Act
        await _handler.Handle(new EntityDeleted<Product>(new Product { Id = "1" }), CancellationToken.None);

        //Assert
        CollectionAssert.AreEqual(new[] { "other" }, _productPriceHistoryRepository.Table.Select(x => x.Id).ToList());
        _cacheMock.Verify(c => c.RemoveAsync(string.Format(CacheKey.PRODUCTPRICEHISTORY_BY_PRODUCT_KEY, "1"), true),
            Times.Once);
    }
}
