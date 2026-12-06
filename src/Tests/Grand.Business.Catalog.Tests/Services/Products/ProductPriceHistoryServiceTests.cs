using Grand.Business.Catalog.Services.Products;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Catalog;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Events;
using Grand.Infrastructure.Tests.Caching;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Catalog.Tests.Services.Products;

[TestClass]
public class ProductPriceHistoryServiceTests
{
    private readonly MemoryCacheBase _cacheBase;
    private readonly Mock<IMediator> _mediatorMock;
    private readonly IRepository<ProductPriceHistory> _repository;
    private readonly ProductPriceHistoryService _service;

    public ProductPriceHistoryServiceTests()
    {
        _repository = new MongoDBRepositoryTest<ProductPriceHistory>();
        _mediatorMock = new Mock<IMediator>();
        _cacheBase = new MemoryCacheBase(MemoryCacheTest.Get(), _mediatorMock.Object,
            new CacheConfig { DefaultCacheTimeMinutes = 1 });
        _service = new ProductPriceHistoryService(_repository, _cacheBase, _mediatorMock.Object);
    }

    private async Task<ProductPriceHistory> InsertChange(string productId, double previousPrice, double price,
        int daysAgo)
    {
        var change = new ProductPriceHistory { ProductId = productId, PreviousPrice = previousPrice, Price = price };
        await _repository.InsertAsync(change);
        await _repository.UpdateField(change.Id, x => x.CreatedOnUtc, DateTime.UtcNow.AddDays(-daysAgo));
        return change;
    }

    [TestMethod]
    public async Task InsertPriceChange_SamePrice_RecordsNothing()
    {
        var productId = Guid.NewGuid().ToString("N");

        await _service.InsertPriceChange(productId, 10, 10);

        Assert.IsFalse(_repository.Table.Any(x => x.ProductId == productId));
        _mediatorMock.Verify(x => x.Publish(It.IsAny<EntityInserted<ProductPriceHistory>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task InsertPriceChange_ChangedPrice_RecordsBothPricesAndPublishes()
    {
        var productId = Guid.NewGuid().ToString("N");

        await _service.InsertPriceChange(productId, 10, 8);

        var change = _repository.Table.Single(x => x.ProductId == productId);
        Assert.AreEqual(10, change.PreviousPrice);
        Assert.AreEqual(8, change.Price);
        _mediatorMock.Verify(x => x.Publish(
            It.Is<EntityInserted<ProductPriceHistory>>(e => e.Entity.ProductId == productId),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task InsertPriceChange_DeletesOnlyTheProductsChangesOlderThanThePeriod()
    {
        var productId = Guid.NewGuid().ToString("N");
        var otherProductId = Guid.NewGuid().ToString("N");
        var obsolete = await InsertChange(productId, 5, 10, 60);
        var recent = await InsertChange(productId, 10, 12, 10);
        var otherObsolete = await InsertChange(otherProductId, 5, 10, 60);

        await _service.InsertPriceChange(productId, 12, 8);

        var ids = _repository.Table.Where(x => x.ProductId == productId).Select(x => x.Id).ToList();
        Assert.HasCount(2, ids);
        CollectionAssert.DoesNotContain(ids, obsolete.Id);
        CollectionAssert.Contains(ids, recent.Id);
        Assert.IsTrue(_repository.Table.Any(x => x.Id == otherObsolete.Id));
    }

    [TestMethod]
    public async Task GetLowestPrices_NoHistory_ReturnsTheCurrentPrice()
    {
        var product = new Product { Id = Guid.NewGuid().ToString("N"), Price = 99 };

        var result = await _service.GetLowestPrices([product]);

        Assert.AreEqual(99, result[product.Id]);
    }

    [TestMethod]
    public async Task GetLowestPrices_RaisedWithinThePeriod_ReturnsThePriceBeforeTheRaise()
    {
        var product = new Product { Id = Guid.NewGuid().ToString("N"), Price = 100 };
        await InsertChange(product.Id, 80, 100, 5);

        var result = await _service.GetLowestPrices([product]);

        Assert.AreEqual(80, result[product.Id]);
    }

    [TestMethod]
    public async Task GetLowestPrices_ChangedBeforeThePeriod_ReturnsThePriceInEffectSince()
    {
        var product = new Product { Id = Guid.NewGuid().ToString("N"), Price = 100 };
        await InsertChange(product.Id, 80, 100, 40);

        var result = await _service.GetLowestPrices([product]);

        Assert.AreEqual(100, result[product.Id]);
    }

    [TestMethod]
    public async Task GetLowestPrices_SeveralProducts_ReadsEachOnesOwnChanges()
    {
        var raised = new Product { Id = Guid.NewGuid().ToString("N"), Price = 50 };
        var untouched = new Product { Id = Guid.NewGuid().ToString("N"), Price = 30 };
        await InsertChange(raised.Id, 45, 50, 3);

        var result = await _service.GetLowestPrices([raised, untouched]);

        Assert.AreEqual(45, result[raised.Id]);
        Assert.AreEqual(30, result[untouched.Id]);
    }

    [TestMethod]
    public async Task GetLowestPrices_ListThenAgain_OneQueryForTheListAndNoneFromTheCache()
    {
        var changes = new List<ProductPriceHistory> {
            new() { ProductId = "p1", PreviousPrice = 8, Price = 10, CreatedOnUtc = DateTime.UtcNow.AddDays(-2) }
        };
        var repositoryMock = new Mock<IRepository<ProductPriceHistory>>();
        repositoryMock.Setup(x => x.Table).Returns(changes.AsQueryable());
        repositoryMock.Setup(x => x.ToListAsync(It.IsAny<IQueryable<ProductPriceHistory>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((IQueryable<ProductPriceHistory> query, CancellationToken _) => query.ToList());
        var service = new ProductPriceHistoryService(repositoryMock.Object, _cacheBase, _mediatorMock.Object);
        Product[] products = [new() { Id = "p1", Price = 10 }, new() { Id = "p2", Price = 20 }];

        var first = await service.GetLowestPrices(products);
        var second = await service.GetLowestPrices(products);

        Assert.AreEqual(8, first["p1"]);
        Assert.AreEqual(20, first["p2"]);
        Assert.AreEqual(8, second["p1"]);
        repositoryMock.Verify(x => x.ToListAsync(It.IsAny<IQueryable<ProductPriceHistory>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task GetLowestPrices_NoProducts_ReadsNothing()
    {
        var repositoryMock = new Mock<IRepository<ProductPriceHistory>>();
        var service = new ProductPriceHistoryService(repositoryMock.Object, _cacheBase, _mediatorMock.Object);

        var result = await service.GetLowestPrices([]);

        Assert.IsEmpty(result);
        repositoryMock.Verify(x => x.ToListAsync(It.IsAny<IQueryable<ProductPriceHistory>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public void LowestPrice_NoChanges_IsTheCurrentPrice()
    {
        Assert.AreEqual(25, ProductPriceHistoryService.LowestPrice(25, [], DateTime.UtcNow.AddDays(-30)));
    }

    [TestMethod]
    public void LowestPrice_ChangesWithinThePeriod_IsTheLowestOfThemAndThePriceAtTheStart()
    {
        var since = DateTime.UtcNow.AddDays(-30);
        //100 at the start of the period, then 70, then 120
        ProductPriceHistory[] changes = [
            new() { PreviousPrice = 70, Price = 120, CreatedOnUtc = DateTime.UtcNow.AddDays(-2) },
            new() { PreviousPrice = 100, Price = 70, CreatedOnUtc = DateTime.UtcNow.AddDays(-20) }
        ];

        Assert.AreEqual(70, ProductPriceHistoryService.LowestPrice(120, changes, since));
    }

    [TestMethod]
    public void LowestPrice_PriceBeforeThePeriodWasLower_IsNotCounted()
    {
        var since = DateTime.UtcNow.AddDays(-30);
        //60 until 45 days ago, then 90, then 80 ten days ago
        ProductPriceHistory[] changes = [
            new() { PreviousPrice = 60, Price = 90, CreatedOnUtc = DateTime.UtcNow.AddDays(-45) },
            new() { PreviousPrice = 90, Price = 80, CreatedOnUtc = DateTime.UtcNow.AddDays(-10) }
        ];

        Assert.AreEqual(80, ProductPriceHistoryService.LowestPrice(80, changes, since));
    }

    [TestMethod]
    public void LowestPrice_PriceAtTheStartWasLowest_IsThePriceTheFirstChangeReplaced()
    {
        var since = DateTime.UtcNow.AddDays(-30);
        ProductPriceHistory[] changes = [
            new() { PreviousPrice = 50, Price = 90, CreatedOnUtc = DateTime.UtcNow.AddDays(-10) }
        ];

        Assert.AreEqual(50, ProductPriceHistoryService.LowestPrice(90, changes, since));
    }

    [TestMethod]
    public void LowestPrice_DateReadAsLocalTime_IsComparedInUtc()
    {
        var since = DateTime.UtcNow.AddDays(-30);
        ProductPriceHistory[] changes = [
            new() { PreviousPrice = 50, Price = 90, CreatedOnUtc = DateTime.UtcNow.AddDays(-10).ToLocalTime() }
        ];

        Assert.AreEqual(50, ProductPriceHistoryService.LowestPrice(90, changes, since));
    }
}
