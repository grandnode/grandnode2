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

        var result = await _service.GetLowestPrices([product], false);

        Assert.AreEqual(99, result[product.Id]);
    }

    [TestMethod]
    public async Task GetLowestPrices_RaisedWithinThePeriod_ReturnsThePriceBeforeTheRaise()
    {
        var product = new Product { Id = Guid.NewGuid().ToString("N"), Price = 100 };
        await InsertChange(product.Id, 80, 100, 5);

        var result = await _service.GetLowestPrices([product], false);

        Assert.AreEqual(80, result[product.Id]);
    }

    [TestMethod]
    public async Task GetLowestPrices_ChangedBeforeThePeriod_ReturnsThePriceInEffectSince()
    {
        var product = new Product { Id = Guid.NewGuid().ToString("N"), Price = 100 };
        await InsertChange(product.Id, 80, 100, 40);

        var result = await _service.GetLowestPrices([product], false);

        Assert.AreEqual(100, result[product.Id]);
    }

    [TestMethod]
    public async Task GetLowestPrices_DecreasedLongAgo_ReturnsThePriceBeforeTheDecrease()
    {
        var product = new Product { Id = Guid.NewGuid().ToString("N"), Price = 80 };
        await InsertChange(product.Id, 120, 100, 55);
        await InsertChange(product.Id, 100, 80, 40);

        var result = await _service.GetLowestPrices([product], false);

        Assert.AreEqual(100, result[product.Id]);
    }

    [TestMethod]
    public async Task GetLowestPrices_DecreasedLongAgoThenDiscounted_ReturnsTheCurrentPrice()
    {
        var product = new Product { Id = Guid.NewGuid().ToString("N"), Price = 80 };
        await InsertChange(product.Id, 120, 100, 55);
        await InsertChange(product.Id, 100, 80, 40);

        var result = await _service.GetLowestPrices([product], true);

        Assert.AreEqual(80, result[product.Id]);
    }

    [TestMethod]
    public async Task GetLowestPrices_SeveralProducts_ReadsEachOnesOwnChanges()
    {
        var raised = new Product { Id = Guid.NewGuid().ToString("N"), Price = 50 };
        var untouched = new Product { Id = Guid.NewGuid().ToString("N"), Price = 30 };
        await InsertChange(raised.Id, 45, 50, 3);

        var result = await _service.GetLowestPrices([raised, untouched], false);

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

        var first = await service.GetLowestPrices(products, false);
        var second = await service.GetLowestPrices(products, false);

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

        var result = await service.GetLowestPrices([], false);

        Assert.IsEmpty(result);
        repositoryMock.Verify(x => x.ToListAsync(It.IsAny<IQueryable<ProductPriceHistory>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    private static ProductPriceHistory Change(double previousPrice, double price, double daysAgo) =>
        new() { PreviousPrice = previousPrice, Price = price, CreatedOnUtc = DateTime.UtcNow.AddDays(-daysAgo) };

    [TestMethod]
    public void LowestPrice_NoHistory_IsTheCurrentPrice()
    {
        Assert.AreEqual(25, ProductPriceHistoryService.LowestPrice(25, [], DateTime.UtcNow, false));
    }

    [TestMethod]
    public void LowestPrice_DecreasedToday_IsThePriceBeforeTheDecrease()
    {
        //100 for weeks, then 80 today
        ProductPriceHistory[] changes = [Change(90, 100, 50), Change(100, 80, 0)];

        Assert.AreEqual(100, ProductPriceHistoryService.LowestPrice(80, changes, DateTime.UtcNow, false));
    }

    [TestMethod]
    public void LowestPrice_DecreasedLongAgo_IsStillThePriceBeforeTheDecrease()
    {
        //100 -> 80 forty days ago, nothing since
        ProductPriceHistory[] changes = [Change(100, 80, 40)];

        Assert.AreEqual(100, ProductPriceHistoryService.LowestPrice(80, changes, DateTime.UtcNow, false));
    }

    [TestMethod]
    public void LowestPrice_DecreasedThenDiscounted_IsTheReducedPrice()
    {
        //100 for weeks, 100 -> 80 two days ago, then a discount on 80: the reduction shown is the discount
        ProductPriceHistory[] changes = [Change(90, 100, 50), Change(100, 80, 2)];

        Assert.AreEqual(80, ProductPriceHistoryService.LowestPrice(80, changes, DateTime.UtcNow, true));
    }

    [TestMethod]
    public void LowestPrice_LoweredWithinTheLastMonthThenDiscounted_IsTheLowestOfTheLastMonth()
    {
        //70 -> 100 twenty days ago, 100 -> 90 two days ago, then a discount on 90: 70 applied within 30 days
        ProductPriceHistory[] changes = [Change(70, 100, 20), Change(100, 90, 2)];

        Assert.AreEqual(70, ProductPriceHistoryService.LowestPrice(90, changes, DateTime.UtcNow, true));
    }

    [TestMethod]
    public void LowestPrice_TwoDecreases_IsTheLowestOfTheMonthBeforeTheLastOne()
    {
        //100 -> 90 ten days ago, 90 -> 80 today
        ProductPriceHistory[] changes = [Change(100, 90, 10), Change(90, 80, 0)];

        Assert.AreEqual(90, ProductPriceHistoryService.LowestPrice(80, changes, DateTime.UtcNow, false));
    }

    [TestMethod]
    public void LowestPrice_Decrease_CountsOnlyTheMonthBeforeIt()
    {
        //70 until 50 days ago, then 120; 120 -> 100 five days ago: 70 applied more than 30 days before the decrease
        ProductPriceHistory[] changes = [Change(70, 120, 50), Change(120, 100, 5)];

        Assert.AreEqual(120, ProductPriceHistoryService.LowestPrice(100, changes, DateTime.UtcNow, false));
    }

    [TestMethod]
    public void LowestPrice_IncreasedWithinTheLastMonth_IsThePriceBeforeTheIncrease()
    {
        //80 -> 100 ten days ago; a discount on 100 shows a reduction from 100, and 80 applied within 30 days
        ProductPriceHistory[] changes = [Change(80, 100, 10)];

        Assert.AreEqual(80, ProductPriceHistoryService.LowestPrice(100, changes, DateTime.UtcNow, false));
    }

    [TestMethod]
    public void LowestPrice_IncreasedBeforeTheLastMonth_IsTheCurrentPrice()
    {
        ProductPriceHistory[] changes = [Change(80, 100, 45)];

        Assert.AreEqual(100, ProductPriceHistoryService.LowestPrice(100, changes, DateTime.UtcNow, false));
    }

    [TestMethod]
    public void LowestPrice_LastDecreaseNotTheCurrentPrice_CountsTheLastMonthWithTheCurrentPrice()
    {
        //the price was changed without a record afterwards: the decrease does not describe the current price
        ProductPriceHistory[] changes = [Change(100, 80, 5)];

        Assert.AreEqual(60, ProductPriceHistoryService.LowestPrice(60, changes, DateTime.UtcNow, false));
    }

    [TestMethod]
    public void LowestPrice_DateReadAsLocalTime_IsComparedInUtc()
    {
        ProductPriceHistory[] changes = [
            new() { PreviousPrice = 50, Price = 90, CreatedOnUtc = DateTime.UtcNow.AddDays(-10).ToLocalTime() }
        ];

        Assert.AreEqual(50, ProductPriceHistoryService.LowestPrice(90, changes, DateTime.UtcNow, false));
    }
}