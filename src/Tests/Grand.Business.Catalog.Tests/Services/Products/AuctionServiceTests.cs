using Grand.Business.Catalog.Services.Products;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Catalog.Tests.Services.Products;

[TestClass]
public class AuctionServiceTests
{
    private AuctionService _auctionService;
    private Mock<IMediator> _mediatorMock;
    private IRepository<Product> _productrepository;
    private IRepository<Bid> _repository;
    private Mock<IWorkContext> _workContextMock;
    private Mock<IStoreContext> _storeContextMock;

    public AuctionServiceTests()
    {
        _repository = new MongoDBRepositoryTest<Bid>();
        _productrepository = new MongoDBRepositoryTest<Product>();
        _workContextMock = new Mock<IWorkContext>();
        _storeContextMock = new Mock<IStoreContext>();
        _storeContextMock.Setup(c => c.CurrentStore).Returns(() => new Store { Id = "" });
        _workContextMock.Setup(c => c.CurrentCustomer).Returns(() => new Customer());
        _mediatorMock = new Mock<IMediator>();
        _auctionService = new AuctionService(_repository, _productrepository, _mediatorMock.Object);
    }

    [TestMethod]
    public async Task GetBidTest()
    {
        //Arrange
        var bid = new Bid {
            Amount = 10
        };
        await _auctionService.InsertBid(bid);

        //Act
        var result = await _auctionService.GetBid(bid.Id);

        //Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(10, result.Amount);
    }

    [TestMethod]
    public async Task GetLatestBidTest()
    {
        //Arrange
        var bid1 = new Bid {
            Amount = 10,
            ProductId = "1",
            Date = DateTime.UtcNow.AddDays(-1)
        };
        await _auctionService.InsertBid(bid1);
        var bid2 = new Bid {
            Amount = 12,
            ProductId = "1",
            Date = DateTime.UtcNow
        };
        await _auctionService.InsertBid(bid2);

        //Act
        var result = await _auctionService.GetLatestBid("1");

        //Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(12, result.Amount);
    }

    [TestMethod]
    public async Task GetBidsByProductIdTest()
    {
        //Arrange
        var bid1 = new Bid {
            Amount = 10,
            ProductId = "1",
            Date = DateTime.UtcNow.AddDays(-1)
        };
        await _auctionService.InsertBid(bid1);
        var bid2 = new Bid {
            Amount = 12,
            ProductId = "1",
            Date = DateTime.UtcNow
        };
        await _auctionService.InsertBid(bid2);

        //Act
        var result = await _auctionService.GetBidsByProductId("1");

        //Assert
        Assert.IsNotNull(result);
        Assert.HasCount(2, result);
    }

    [TestMethod]
    public async Task GetBidsByCustomerIdTest()
    {
        //Arrange
        var bid1 = new Bid {
            Amount = 10,
            ProductId = "1",
            CustomerId = "1",
            Date = DateTime.UtcNow.AddDays(-1)
        };
        await _auctionService.InsertBid(bid1);
        var bid2 = new Bid {
            Amount = 12,
            ProductId = "1",
            CustomerId = "2",
            Date = DateTime.UtcNow
        };
        await _auctionService.InsertBid(bid2);

        //Act
        var result = await _auctionService.GetBidsByCustomerId("1");

        //Assert
        Assert.IsNotNull(result);
        Assert.HasCount(1, result);
    }

    [TestMethod]
    public async Task InsertBidTest()
    {
        //Arrange
        var bid1 = new Bid {
            Amount = 10,
            ProductId = "1",
            CustomerId = "1",
            Date = DateTime.UtcNow.AddDays(-1)
        };
        await _auctionService.InsertBid(bid1);

        //Assert
        Assert.IsNotEmpty(_repository.Table);
        Assert.HasCount(1, _repository.Table);
    }

    [TestMethod]
    public async Task UpdateBidTest()
    {
        //Arrange
        var bid1 = new Bid {
            Amount = 10,
            ProductId = "1",
            CustomerId = "1",
            Date = DateTime.UtcNow.AddDays(-1)
        };
        await _auctionService.InsertBid(bid1);
        bid1.Amount = 12;
        //Act
        await _auctionService.UpdateBid(bid1);
        //Assert
        Assert.AreEqual(12, _repository.Table.First().Amount);
    }

    [TestMethod]
    public async Task DeleteBidTest()
    {
        //Arrange
        var bid1 = new Bid {
            Amount = 10,
            ProductId = "1",
            CustomerId = "1",
            Date = DateTime.UtcNow.AddDays(-1)
        };
        await _auctionService.InsertBid(bid1);
        //Act
        await _auctionService.DeleteBid(bid1);
        //Assert
        Assert.IsEmpty(_repository.Table);
    }

    [TestMethod]
    public async Task DeleteBid_EqualHighestBidsRemain_TheStoredHighestBidderStays()
    {
        //Arrange
        var product = new Product { ProductTypeId = ProductType.Auction, HighestBid = 120, HighestBidder = "later" };
        _productrepository.Insert(product);
        var deleted = new Bid { Amount = 120, ProductId = product.Id, CustomerId = "top", Date = DateTime.UtcNow };
        await _auctionService.InsertBid(deleted);
        await _auctionService.InsertBid(new Bid {
            Amount = 100, ProductId = product.Id, CustomerId = "earlier", Date = DateTime.UtcNow.AddMinutes(-2)
        });
        await _auctionService.InsertBid(new Bid {
            Amount = 100, ProductId = product.Id, CustomerId = "later", Date = DateTime.UtcNow.AddMinutes(-1)
        });

        //Act
        await _auctionService.DeleteBid(deleted);

        //Assert
        var result = _productrepository.Table.First(x => x.Id == product.Id);
        Assert.AreEqual(100, result.HighestBid);
        Assert.AreEqual("later", result.HighestBidder);
    }

    [TestMethod]
    public async Task UpdateHighestBidTest()
    {
        //Arrange
        var product = new Product();
        _productrepository.Insert(product);

        //Act
        await _auctionService.UpdateHighestBid(product, 15, "sample");

        //Assert
        Assert.AreEqual(15, _productrepository.Table.First(x => x.Id == product.Id).HighestBid);
    }

    [TestMethod]
    public async Task GetAuctionsToEndTest()
    {
        //Arrange
        var product1 = new Product {
            ProductTypeId = ProductType.Auction,
            AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(1)
        };
        _productrepository.Insert(product1);
        var product2 = new Product {
            ProductTypeId = ProductType.Auction,
            AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(-1)
        };
        _productrepository.Insert(product2);

        //Act
        var result = await _auctionService.GetAuctionsToEnd();

        //Assert
        Assert.HasCount(1, result);
    }

    [TestMethod]
    public async Task UpdateAuctionEndedTest()
    {
        //Arrange
        var product1 = new Product {
            ProductTypeId = ProductType.Auction,
            AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(1)
        };
        _productrepository.Insert(product1);

        //Act
        await _auctionService.UpdateAuctionEnded(product1, true, true);

        //Assert
        Assert.IsTrue(_productrepository.Table.First(x => x.Id == product1.Id).AuctionEnded);
    }

    [TestMethod]
    public async Task NewBidTest()
    {
        //Arrange
        var bid1 = new Bid {
            Amount = 10,
            ProductId = "1",
            CustomerId = "1",
            Date = DateTime.UtcNow.AddDays(-1)
        };
        await _auctionService.InsertBid(bid1);
        //Act
        await _auctionService.NewBid(new Customer { Id = "1" }, new Product { Id = "1" }, new Store(), new Language(),
            "", 12);
        //Assert
        Assert.AreEqual(12, _repository.Table.Where(x => x.ProductId == "1").Max(x => x.Amount));
    }

    [TestMethod]
    public async Task CancelBidByOrderTest()
    {
        //Arrange
        var bid1 = new Bid {
            Amount = 10,
            ProductId = "1",
            CustomerId = "1",
            OrderId = "1",
            Date = DateTime.UtcNow.AddDays(-1)
        };
        await _auctionService.InsertBid(bid1);
        //Act
        await _auctionService.CancelBidByOrder("1");
        //Assert
        Assert.AreEqual(0, _repository.Table.Count());
    }

    [TestMethod]
    public async Task NewBid_LowerBidValidatedAgainstTheSameState_DoesNotLowerTheHighestBid()
    {
        //Arrange - both bids were checked against the same product, as two concurrent requests are
        var product = new Product { ProductTypeId = ProductType.Auction, StartPrice = 100 };
        _productrepository.Insert(product);
        var seenByFirst = _productrepository.Table.First(x => x.Id == product.Id);
        var seenBySecond = _productrepository.Table.First(x => x.Id == product.Id);

        //Act
        await _auctionService.NewBid(new Customer { Id = "high" }, seenByFirst, new Store(), new Language(), "", 120);
        await _auctionService.NewBid(new Customer { Id = "low" }, seenBySecond, new Store(), new Language(), "", 110);

        //Assert
        var result = _productrepository.Table.First(x => x.Id == product.Id);
        Assert.AreEqual(120, result.HighestBid);
        Assert.AreEqual("high", result.HighestBidder);
        Assert.AreEqual(2, _repository.Table.Count(x => x.ProductId == product.Id));
    }

    [TestMethod]
    public async Task UpdateHighestBid_KeepsFieldsChangedSinceTheProductWasRead()
    {
        //Arrange
        var product = new Product { ProductTypeId = ProductType.Auction, Name = "read" };
        _productrepository.Insert(product);
        var stale = _productrepository.Table.First(x => x.Id == product.Id);
        await _productrepository.UpdateField(product.Id, x => x.Name, "edited meanwhile");

        //Act
        await _auctionService.UpdateHighestBid(stale, 15, "bidder");

        //Assert
        var result = _productrepository.Table.First(x => x.Id == product.Id);
        Assert.AreEqual("edited meanwhile", result.Name);
        Assert.AreEqual(15, result.HighestBid);
        Assert.AreEqual("bidder", result.HighestBidder);
    }

    [TestMethod]
    public async Task UpdateAuctionEnded_KeepsFieldsChangedSinceTheProductWasRead()
    {
        //Arrange
        var product = new Product {
            ProductTypeId = ProductType.Auction, AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(1)
        };
        _productrepository.Insert(product);
        var stale = _productrepository.Table.First(x => x.Id == product.Id);
        await _productrepository.UpdateField(product.Id, x => x.HighestBid, 50d);

        //Act
        await _auctionService.UpdateAuctionEnded(stale, true, true);

        //Assert
        var result = _productrepository.Table.First(x => x.Id == product.Id);
        Assert.AreEqual(50, result.HighestBid);
        Assert.IsTrue(result.AuctionEnded);
        Assert.IsTrue(result.AvailableEndDateTimeUtc <= DateTime.UtcNow);
    }

    [TestMethod]
    public async Task CancelBidByOrder_AuctionStaysEnded_HighestBidFromRemainingBids()
    {
        //Arrange
        var product = new Product {
            ProductTypeId = ProductType.Auction,
            AuctionEnded = true,
            AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(-1),
            HighestBid = 20,
            HighestBidder = "winner"
        };
        _productrepository.Insert(product);
        await _auctionService.InsertBid(new Bid {
            Amount = 20, ProductId = product.Id, CustomerId = "winner", OrderId = "order1", Win = true
        });
        await _auctionService.InsertBid(new Bid { Amount = 15, ProductId = product.Id, CustomerId = "second" });

        //Act
        await _auctionService.CancelBidByOrder("order1");

        //Assert
        var result = _productrepository.Table.First(x => x.Id == product.Id);
        Assert.IsTrue(result.AuctionEnded);
        Assert.AreEqual(15, result.HighestBid);
        Assert.AreEqual("", result.HighestBidder);
        Assert.AreEqual(1, _repository.Table.Count());
    }

    [TestMethod]
    public async Task CancelBidByOrder_EveryBidOfTheOrderIsDeleted()
    {
        //Arrange
        var product1 = new Product { ProductTypeId = ProductType.Auction, AuctionEnded = true, HighestBid = 20 };
        var product2 = new Product { ProductTypeId = ProductType.Auction, AuctionEnded = true, HighestBid = 30 };
        _productrepository.Insert(product1);
        _productrepository.Insert(product2);
        await _auctionService.InsertBid(new Bid {
            Amount = 20, ProductId = product1.Id, CustomerId = "winner", OrderId = "order1", Win = true
        });
        await _auctionService.InsertBid(new Bid {
            Amount = 30, ProductId = product2.Id, CustomerId = "winner", OrderId = "order1", Win = true
        });

        //Act
        await _auctionService.CancelBidByOrder("order1");

        //Assert
        Assert.AreEqual(0, _repository.Table.Count());
        Assert.AreEqual(0, _productrepository.Table.First(x => x.Id == product2.Id).HighestBid);
        _mediatorMock.Verify(x => x.Publish(It.IsAny<EntityDeleted<Bid>>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [TestMethod]
    public async Task CancelBidByOrder_EarlierBidsOfTheCancellingCustomerDoNotCount()
    {
        //Arrange
        var product = new Product { ProductTypeId = ProductType.Auction, AuctionEnded = true, HighestBid = 20 };
        _productrepository.Insert(product);
        await _auctionService.InsertBid(new Bid {
            Amount = 20, ProductId = product.Id, CustomerId = "winner", OrderId = "order1", Win = true
        });
        await _auctionService.InsertBid(new Bid { Amount = 18, ProductId = product.Id, CustomerId = "winner" });
        await _auctionService.InsertBid(new Bid { Amount = 15, ProductId = product.Id, CustomerId = "second" });

        //Act
        await _auctionService.CancelBidByOrder("order1");

        //Assert
        Assert.AreEqual(15, _productrepository.Table.First(x => x.Id == product.Id).HighestBid);
    }
}
