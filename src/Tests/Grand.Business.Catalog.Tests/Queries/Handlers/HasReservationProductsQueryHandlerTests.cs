using Grand.Business.Catalog.Queries.Handlers;
using Grand.Business.Core.Queries.Catalog;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Catalog;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Catalog.Tests.Queries.Handlers;

[TestClass]
public class HasReservationProductsQueryHandlerTests
{
    private Mock<ICacheBase> _cacheMock;
    private HasReservationProductsQueryHandler _handler;
    private MongoDBRepositoryTest<Product> _repository;

    public HasReservationProductsQueryHandlerTests()
    {
        _repository = new MongoDBRepositoryTest<Product>();
        _cacheMock = new Mock<ICacheBase>();
        _cacheMock.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<Func<Task<bool>>>()))
            .Returns((string _, Func<Task<bool>> acquire) => acquire());
        _handler = new HasReservationProductsQueryHandler(_repository, _cacheMock.Object);
    }

    private Task<bool> Handle(string storeId = "s1")
    {
        return _handler.Handle(new HasReservationProductsQuery { StoreId = storeId }, CancellationToken.None);
    }

    [TestMethod]
    public async Task Handle_ReservationProductOfAllStores_True()
    {
        await _repository.InsertAsync(new Product { ProductTypeId = ProductType.Reservation });

        Assert.IsTrue(await Handle());
    }

    [TestMethod]
    public async Task Handle_ReservationProductUnpublished_True()
    {
        //its bookings stay the customers' to see
        await _repository.InsertAsync(new Product { ProductTypeId = ProductType.Reservation, Published = false });

        Assert.IsTrue(await Handle());
    }

    [TestMethod]
    public async Task Handle_ReservationProductOfAnotherStore_False()
    {
        await _repository.InsertAsync(new Product {
            ProductTypeId = ProductType.Reservation, LimitedToStores = true, Stores = ["s2"]
        });

        Assert.IsFalse(await Handle());
    }

    [TestMethod]
    public async Task Handle_ReservationProductLimitedToTheStore_True()
    {
        await _repository.InsertAsync(new Product {
            ProductTypeId = ProductType.Reservation, LimitedToStores = true, Stores = ["s2", "s1"]
        });

        Assert.IsTrue(await Handle());
    }

    [TestMethod]
    public async Task Handle_OtherProductTypesOnly_False()
    {
        await _repository.InsertAsync(new Product { ProductTypeId = ProductType.SimpleProduct });

        Assert.IsFalse(await Handle());
    }

    [TestMethod]
    public async Task Handle_CachedPerStore()
    {
        await Handle("s7");

        _cacheMock.Verify(x => x.GetAsync(string.Format(CacheKey.PRODUCTS_RESERVATION_KEY, "s7"),
            It.IsAny<Func<Task<bool>>>()), Times.Once);
    }
}
