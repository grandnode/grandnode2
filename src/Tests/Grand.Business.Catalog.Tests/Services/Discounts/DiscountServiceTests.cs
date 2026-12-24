using Grand.Business.Catalog.Events.Handlers.Cache;
using Grand.Business.Catalog.Queries.Handlers;
using Grand.Business.Catalog.Services.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Queries.Catalog;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Discounts;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Events;
using Grand.Infrastructure.Tests.Caching;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Catalog.Tests.Services.Discounts;

[TestClass]
public class DiscountServiceTests
{
    private MemoryCacheBase _cacheBase;
    private DiscountService _dicountService;
    private IEnumerable<IDiscountAmountProvider> _discountAmountProviders;
    private IRepository<DiscountCoupon> _discountCouponRepository;
    private DiscountProviderLoader _discountProviderLoader;
    private IEnumerable<IDiscountProvider> _discountProviders;
    private IRepository<DiscountUsageHistory> _discountUsageHistoryRepository;
    private DiscountValidationService _discountValidationService;
    private GetDiscountAmountProviderHandler _getDiscountAmountProviderHandler;
    private Mock<IMediator> _mediatorMock;
    private IRepository<Discount> _repository;
    private Mock<IWorkContext> _workContextMock;
    private Mock<IStoreContext> _storeContextMock;
    private GetDiscountUsageHistoryQueryHandler handler;

    public DiscountServiceTests()
    {
        _repository = new MongoDBRepositoryTest<Discount>();
        _discountCouponRepository = new MongoDBRepositoryTest<DiscountCoupon>();
        _discountUsageHistoryRepository = new MongoDBRepositoryTest<DiscountUsageHistory>();
        _workContextMock = new Mock<IWorkContext>();
        _storeContextMock = new Mock<IStoreContext>();
        _storeContextMock.Setup(c => c.CurrentStore).Returns(() => new Store { Id = "" });
        _workContextMock.Setup(c => c.CurrentCustomer).Returns(() => new Customer());
        _mediatorMock = new Mock<IMediator>();
        _cacheBase = new MemoryCacheBase(MemoryCacheTest.Get(), _mediatorMock.Object,
            new CacheConfig { DefaultCacheTimeMinutes = 1 });

        _discountProviders = new List<IDiscountProvider> { new DiscountProviderTest() };
        _discountAmountProviders = new List<IDiscountAmountProvider> { new DiscountAmountProviderTests() };
        _discountProviderLoader = new DiscountProviderLoader(_discountProviders, _discountAmountProviders);
        _discountValidationService =
            new DiscountValidationService(_discountProviderLoader, _discountCouponRepository,
                _discountUsageHistoryRepository, _cacheBase);
        _dicountService = new DiscountService(_cacheBase, _repository, _discountCouponRepository,
            _discountUsageHistoryRepository, _mediatorMock.Object, new AccessControlConfig(),
            new MongoResourceLockTest());
        handler = new GetDiscountUsageHistoryQueryHandler(_discountUsageHistoryRepository);
        _getDiscountAmountProviderHandler = new GetDiscountAmountProviderHandler(_discountProviderLoader);
    }

    [TestMethod]
    public async Task GetDiscountByIdTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test"
        };
        await _dicountService.InsertDiscount(discount);

        //Act
        var result = await _dicountService.GetDiscountById(discount.Id);

        //Assert
        Assert.IsNotNull(result);
        Assert.AreEqual("test", result.Name);
    }

    [TestMethod]
    public async Task GetAllDiscountsTest()
    {
        //Arrange
        var discount1 = new Discount {
            Name = "test1",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount1);

        var discount2 = new Discount {
            Name = "test2",
            IsEnabled = true
        };

        await _dicountService.InsertDiscount(discount2);

        //Act
        var result = await _dicountService.GetDiscountsQuery(null);

        //Assert
        Assert.IsNotNull(result);
        Assert.HasCount(2, result);
    }

    [TestMethod]
    public async Task InsertDiscountTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test"
        };
        //Act
        await _dicountService.InsertDiscount(discount);

        //Assert
        Assert.IsNotNull(_repository.Table.FirstOrDefault(x => x.Name == "test"));
        Assert.AreEqual("test", _repository.Table.First(x => x.Name == "test").Name);
    }

    [TestMethod]
    public async Task UpdateDiscountTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test"
        };
        await _dicountService.InsertDiscount(discount);

        //Act
        discount.Name = "test2";
        await _dicountService.UpdateDiscount(discount);

        //Assert
        Assert.IsNotNull(_repository.Table.FirstOrDefault(x => x.Name == "test2"));
        Assert.AreEqual("test2", _repository.Table.First(x => x.Name == "test2").Name);
    }

    [TestMethod]
    public async Task DeleteDiscountTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test"
        };
        await _dicountService.InsertDiscount(discount);

        //Act
        await _dicountService.DeleteDiscount(discount);

        //Assert
        Assert.IsNull(_repository.Table.FirstOrDefault(x => x.Name == "test"));
    }

    [TestMethod]
    public void LoadDiscountProviderBySystemNameTest_NotNull()
    {
        //Act
        var provider = _discountProviderLoader.LoadDiscountProviderByRuleSystemName("RuleSystemName");
        //Assert
        Assert.IsNotNull(provider);
    }

    [TestMethod]
    public void LoadDiscountProviderBySystemNameTest_Null()
    {
        //Act
        var provider = _discountProviderLoader.LoadDiscountProviderByRuleSystemName("RuleSystemName2");
        //Assert
        Assert.IsNull(provider);
    }

    [TestMethod]
    public void LoadAllDiscountProvidersTest()
    {
        //Act
        var providers = _discountProviderLoader.LoadAllDiscountProviders();
        //Assert
        Assert.HasCount(1, providers);
    }

    [TestMethod]
    public async Task GetDiscountByCouponCodeTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);

        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);

        //Act
        var coupon = await _dicountService.GetDiscountByCouponCode("TEST123");

        //Assert
        Assert.IsNotNull(coupon);
        Assert.AreEqual(discount.Id, coupon.Id);
    }

    [TestMethod]
    public async Task GetAllCouponCodesByDiscountIdTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);

        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);
        var discountCoupon1 = new DiscountCoupon {
            CouponCode = "TEST124",
            DiscountId = discount.Id
        };
        await _discountCouponRepository.InsertAsync(discountCoupon1);
        var discountCoupon2 = new DiscountCoupon {
            CouponCode = "TEST125",
            DiscountId = "id"
        };
        await _discountCouponRepository.InsertAsync(discountCoupon2);
        //Act
        var coupon = await _dicountService.GetAllCouponCodesByDiscountId(discount.Id);
        //Assert
        Assert.HasCount(2, coupon);
    }

    [TestMethod]
    public async Task GetDiscountCodeByIdTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);

        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);
        var discountCoupon1 = new DiscountCoupon {
            CouponCode = "TEST124",
            DiscountId = discount.Id
        };
        await _discountCouponRepository.InsertAsync(discountCoupon1);
        var discountCoupon2 = new DiscountCoupon {
            CouponCode = "TEST125",
            DiscountId = "id"
        };
        await _discountCouponRepository.InsertAsync(discountCoupon2);
        //Act
        var coupon = await _dicountService.GetDiscountCodeById(discountCoupon.Id);
        //Assert
        Assert.IsNotNull(coupon);
        Assert.AreEqual("TEST123", coupon.CouponCode);
    }

    [TestMethod]
    public async Task GetDiscountCodeByCodeTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);

        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);
        var discountCoupon1 = new DiscountCoupon {
            CouponCode = "TEST124",
            DiscountId = discount.Id
        };
        await _discountCouponRepository.InsertAsync(discountCoupon1);
        var discountCoupon2 = new DiscountCoupon {
            CouponCode = "TEST125",
            DiscountId = "id"
        };
        await _discountCouponRepository.InsertAsync(discountCoupon2);
        //Act
        var coupon = await _dicountService.GetDiscountCodeByCode(discountCoupon.CouponCode);
        //Assert
        Assert.IsNotNull(coupon);
        Assert.AreEqual("TEST123", coupon.CouponCode);
    }

    [TestMethod]
    public async Task DeleteDiscountCouponTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);

        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);
        var discountCoupon1 = new DiscountCoupon {
            CouponCode = "TEST124",
            DiscountId = discount.Id
        };
        await _discountCouponRepository.InsertAsync(discountCoupon1);
        var discountCoupon2 = new DiscountCoupon {
            CouponCode = "TEST125",
            DiscountId = "id"
        };
        await _discountCouponRepository.InsertAsync(discountCoupon2);

        //Act
        await _dicountService.DeleteDiscountCoupon(discountCoupon);
        //Assert
        Assert.IsNull(_discountCouponRepository.Table.FirstOrDefault(x => x.Id == discountCoupon.Id));
    }

    [TestMethod]
    public async Task InsertDiscountCouponTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);

        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id
        };
        //Act
        await _discountCouponRepository.InsertAsync(discountCoupon);

        //Assert
        Assert.IsNotNull(_discountCouponRepository.Table.FirstOrDefault(x => x.Id == discountCoupon.Id));
    }

    [TestMethod]
    public async Task DiscountCouponSetAsUsedTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);

        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);

        //Act
        await _dicountService.DiscountCouponSetAsUsed("TEST123", true);

        //Assert
        Assert.IsNotNull(_discountCouponRepository.Table.FirstOrDefault(x => x.Id == discountCoupon.Id));
        Assert.IsTrue(_discountCouponRepository.Table.First(x => x.Id == discountCoupon.Id).Used);
    }

    [TestMethod]
    public async Task CancelDiscountTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);
        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id,
            Used = true
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);

        var discountUsageHistory = new DiscountUsageHistory {
            DiscountId = discount.Id,
            OrderId = "123",
            CouponCode = "TEST123"
        };
        await _discountUsageHistoryRepository.InsertAsync(discountUsageHistory);

        //Act
        await _dicountService.CancelDiscount("123");

        //Assert
        Assert.IsTrue(_discountUsageHistoryRepository.Table.First(x => x.Id == discountUsageHistory.Id)
            .Canceled);
        Assert.IsFalse(_discountCouponRepository.Table.First(x => x.Id == discountCoupon.Id).Used);
    }

    [TestMethod]
    public async Task CancelDiscount_Repeated_KeepsTheCouponUsedByAnotherOrder()
    {
        var coupon = new DiscountCoupon { CouponCode = "TEST123", DiscountId = "d1", Used = true, Qty = 1 };
        await _discountCouponRepository.InsertAsync(coupon);
        await _discountUsageHistoryRepository.InsertAsync(new DiscountUsageHistory {
            DiscountId = "d1", OrderId = "123", CouponCode = "TEST123"
        });

        await _dicountService.CancelDiscount("123");
        //another order uses the coupon given back
        await _dicountService.DiscountCouponSetAsUsed("TEST123", true);
        await _dicountService.CancelDiscount("123");

        var stored = _discountCouponRepository.Table.First(x => x.Id == coupon.Id);
        Assert.AreEqual(1, stored.Qty);
        Assert.IsTrue(stored.Used);
    }

    [TestMethod]
    public async Task CancelDiscount_Interrupted_NextAttemptGivesTheCouponBackOnce()
    {
        var coupon = new DiscountCoupon { CouponCode = "TEST123", DiscountId = "d1", Used = true, Qty = 2 };
        await _discountCouponRepository.InsertAsync(coupon);
        await _discountUsageHistoryRepository.InsertAsync(new DiscountUsageHistory {
            DiscountId = "d1", OrderId = "123", CouponCode = "TEST123"
        });
        _mediatorMock.Setup(x => x.Publish(It.IsAny<EntityUpdated<DiscountUsageHistory>>(),
            It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());

        await Assert.ThrowsExactlyAsync<TimeoutException>(() => _dicountService.CancelDiscount("123"));

        Assert.AreEqual(2, _discountCouponRepository.Table.First(x => x.Id == coupon.Id).Qty);
        _mediatorMock.Reset();

        await _dicountService.CancelDiscount("123");

        Assert.AreEqual(1, _discountCouponRepository.Table.First(x => x.Id == coupon.Id).Qty);
        Assert.IsTrue(_discountUsageHistoryRepository.Table.First(x => x.OrderId == "123").Canceled);
    }

    //the coupon was saved, but the answer of the database was lost
    [TestMethod]
    public async Task CancelDiscount_SavingTheCouponTimesOut_NextAttemptDoesNotGiveItBackAgain()
    {
        var coupons = new TimeoutAfterUpdateRepository();
        var service = new DiscountService(_cacheBase, _repository, coupons, _discountUsageHistoryRepository,
            _mediatorMock.Object, new AccessControlConfig(), new MongoResourceLockTest());
        var coupon = new DiscountCoupon { CouponCode = "TEST123", DiscountId = "d1", Used = true, Qty = 2 };
        await coupons.InsertAsync(coupon);
        await _discountUsageHistoryRepository.InsertAsync(new DiscountUsageHistory {
            DiscountId = "d1", OrderId = "123", CouponCode = "TEST123"
        });

        await Assert.ThrowsExactlyAsync<TimeoutException>(() => service.CancelDiscount("123"));
        await service.CancelDiscount("123");

        var stored = coupons.Table.First(x => x.Id == coupon.Id);
        Assert.AreEqual(1, stored.Qty);
        Assert.IsTrue(stored.Used);
    }

    private class TimeoutAfterUpdateRepository : MongoDBRepositoryTest<DiscountCoupon>
    {
        public override async Task<DiscountCoupon> UpdateAsync(DiscountCoupon entity)
        {
            await base.UpdateAsync(entity);
            throw new TimeoutException();
        }
    }

    [TestMethod]
    public async Task ValidateDiscountTest_Valid_CouponCodesToValidate()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true,
            CurrencyCode = "USD"
        };
        await _dicountService.InsertDiscount(discount);
        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id,
            Used = true
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);
        var customer = new Customer();
        customer.UserFields.Add(new UserField
            { Key = SystemCustomerFieldNames.DiscountCoupons, Value = "TEST123", StoreId = "" });
        //Act
        var result = await _discountValidationService.ValidateDiscount(discount, customer, new Store(),
            new Currency { CurrencyCode = "USD" });
        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ValidateDiscountTest_InValid_CouponCodesToValidate()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true,
            CurrencyCode = "USD",
            RequiresCouponCode = true
        };
        await _dicountService.InsertDiscount(discount);
        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id,
            Used = true
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);
        var customer = new Customer();
        customer.UserFields.Add(new UserField
            { Key = SystemCustomerFieldNames.DiscountCoupons, Value = "TEST12", StoreId = "" });
        //Act
        var result = await _discountValidationService.ValidateDiscount(discount, customer, new Store(),
            new Currency { CurrencyCode = "USD" });
        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ValidateDiscountTest_InValid_CurrencyCode()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true,
            CurrencyCode = "EUR"
        };
        await _dicountService.InsertDiscount(discount);
        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id,
            Used = true
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);
        var customer = new Customer();
        customer.UserFields.Add(new UserField
            { Key = SystemCustomerFieldNames.DiscountCoupons, Value = "TEST12", StoreId = "" });
        //Act
        var result = await _discountValidationService.ValidateDiscount(discount, customer, new Store(),
            new Currency { CurrencyCode = "USD" });
        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ValidateDiscountTest_InValid_EndDateUtc()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true,
            CurrencyCode = "USD",
            EndDateUtc = DateTime.UtcNow.AddDays(-1)
        };
        await _dicountService.InsertDiscount(discount);
        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id,
            Used = true
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);
        var customer = new Customer();
        customer.UserFields.Add(new UserField
            { Key = SystemCustomerFieldNames.DiscountCoupons, Value = "TEST12", StoreId = "" });
        //Act
        var result = await _discountValidationService.ValidateDiscount(discount, customer, new Store(),
            new Currency { CurrencyCode = "USD" });
        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ValidateDiscountTest_InValid_Disable()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = false,
            CurrencyCode = "USD"
        };
        await _dicountService.InsertDiscount(discount);
        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id,
            Used = true
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);
        var customer = new Customer();
        customer.UserFields.Add(new UserField
            { Key = SystemCustomerFieldNames.DiscountCoupons, Value = "TEST12", StoreId = "" });
        //Act
        var result = await _discountValidationService.ValidateDiscount(discount, customer, new Store(),
            new Currency { CurrencyCode = "USD" });
        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task GetDiscountUsageHistoryByIdTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);
        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id,
            Used = true
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);

        var discountUsageHistory = new DiscountUsageHistory {
            DiscountId = discount.Id,
            OrderId = "123",
            CouponCode = "TEST123"
        };
        await _discountUsageHistoryRepository.InsertAsync(discountUsageHistory);

        //Act
        await _dicountService.GetDiscountUsageHistoryById(discountUsageHistory.Id);

        //Assert
        Assert.IsNotNull(_discountUsageHistoryRepository.Table.FirstOrDefault(x => x.Id == discountUsageHistory.Id));
    }

    [TestMethod]
    public async Task GetAllDiscountUsageHistoryTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);
        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id,
            Used = true
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);

        var discountUsageHistory = new DiscountUsageHistory {
            DiscountId = discount.Id,
            OrderId = "123",
            CouponCode = "TEST123"
        };
        await _discountUsageHistoryRepository.InsertAsync(discountUsageHistory);
        var discountUsageHistory2 = new DiscountUsageHistory {
            DiscountId = discount.Id,
            OrderId = "124",
            CouponCode = "TEST123"
        };
        await _discountUsageHistoryRepository.InsertAsync(discountUsageHistory2);
        //Act
        var usageHistory = await handler.Handle(new GetDiscountUsageHistoryQuery(), CancellationToken.None);

        //Assert
        Assert.HasCount(2, usageHistory);
    }

    [TestMethod]
    public async Task InsertDiscountUsageHistoryTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);
        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id,
            Used = true
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);

        var discountUsageHistory = new DiscountUsageHistory {
            DiscountId = discount.Id,
            OrderId = "123",
            CouponCode = "TEST123"
        };
        await _discountUsageHistoryRepository.InsertAsync(discountUsageHistory);

        //Act
        var usageHistory = await _dicountService.GetDiscountUsageHistoryById(discountUsageHistory.Id);

        //Assert
        Assert.IsNotNull(usageHistory);
        Assert.AreEqual(discountUsageHistory.CouponCode, usageHistory.CouponCode);
    }

    [TestMethod]
    public async Task UpdateDiscountUsageHistoryTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);
        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id,
            Used = true
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);

        var discountUsageHistory = new DiscountUsageHistory {
            DiscountId = discount.Id,
            OrderId = "123",
            CouponCode = "TEST123"
        };
        await _discountUsageHistoryRepository.InsertAsync(discountUsageHistory);

        //Act
        discountUsageHistory.OrderId = "12";
        await _discountUsageHistoryRepository.UpdateAsync(discountUsageHistory);
        var usageHistory = await _dicountService.GetDiscountUsageHistoryById(discountUsageHistory.Id);

        //Assert
        Assert.IsNotNull(usageHistory);
        Assert.AreEqual(discountUsageHistory.OrderId, usageHistory.OrderId);
    }

    [TestMethod]
    public async Task DeleteDiscountUsageHistoryTest()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);
        var discountCoupon = new DiscountCoupon {
            CouponCode = "TEST123",
            DiscountId = discount.Id,
            Used = true
        };
        await _discountCouponRepository.InsertAsync(discountCoupon);

        var discountUsageHistory = new DiscountUsageHistory {
            DiscountId = discount.Id,
            OrderId = "123",
            CouponCode = "TEST123"
        };
        await _discountUsageHistoryRepository.InsertAsync(discountUsageHistory);

        //Act            
        await _discountUsageHistoryRepository.DeleteAsync(discountUsageHistory);
        var usageHistory = await _dicountService.GetDiscountUsageHistoryById(discountUsageHistory.Id);

        //Assert
        Assert.IsNull(usageHistory);
    }

    [TestMethod]
    public async Task GetDiscountAmountTest_global()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            DiscountAmount = 10,
            CurrencyCode = "USD",
            IsEnabled = true
        };
        await _dicountService.InsertDiscount(discount);

        //Act            
        var discountamount = await _dicountService.GetDiscountAmount(discount,
            new Customer(),
            new Currency { CurrencyCode = "USD" }, new Product(), 100);

        //Assert
        Assert.AreEqual(discount.DiscountAmount, discountamount);
    }

    public async Task GetDiscountAmountTest_AssignedToAllProducts()
    {
        //Arrange
        var discount = new Discount {
            Name = "test",
            DiscountAmount = 10,
            CurrencyCode = "USD",
            IsEnabled = true,
            DiscountTypeId = DiscountType.AssignedToAllProducts
        };
        await _dicountService.InsertDiscount(discount);

        //Act            
        var discountamount = await _dicountService.GetDiscountAmount(discount,
            new Customer(),
            new Currency { CurrencyCode = "USD" }, new Product(), 100);

        //Assert
        Assert.AreEqual(discount.DiscountAmount, discountamount);
    }

    [TestMethod]
    public async Task GetPreferredDiscountTest()
    {
        //Arrange
        var discount1 = new Discount {
            Name = "test",
            DiscountAmount = 10,
            CurrencyCode = "USD",
            IsEnabled = true,
            DiscountTypeId = DiscountType.AssignedToAllProducts
        };
        await _dicountService.InsertDiscount(discount1);
        var discount2 = new Discount {
            Name = "test",
            DiscountAmount = 20,
            CurrencyCode = "USD",
            IsEnabled = true,
            DiscountTypeId = DiscountType.AssignedToAllProducts
        };
        await _dicountService.InsertDiscount(discount2);
        //Act            
        var discountamount = await _dicountService.GetPreferredDiscount(
            new List<ApplyDiscount> {
                new() { DiscountId = discount1.Id, IsCumulative = false },
                new() { DiscountId = discount2.Id, IsCumulative = false }
            },
            new Customer(),
            new Currency { CurrencyCode = "USD" }, new Product(), 100);

        //Assert
        Assert.AreEqual(discount2.DiscountAmount, discountamount.discountAmount);
    }

    [TestMethod]
    public async Task GetPreferredDiscountTest_IsCumulative_True()
    {
        //Arrange
        var discount1 = new Discount {
            Name = "test",
            DiscountAmount = 10,
            CurrencyCode = "USD",
            IsEnabled = true,
            DiscountTypeId = DiscountType.AssignedToAllProducts
        };
        await _dicountService.InsertDiscount(discount1);
        var discount2 = new Discount {
            Name = "test",
            DiscountAmount = 20,
            CurrencyCode = "USD",
            IsEnabled = true,
            DiscountTypeId = DiscountType.AssignedToAllProducts
        };
        await _dicountService.InsertDiscount(discount2);
        //Act            
        var discountamount = await _dicountService.GetPreferredDiscount(
            new List<ApplyDiscount> {
                new() { DiscountId = discount1.Id, IsCumulative = true },
                new() { DiscountId = discount2.Id, IsCumulative = true }
            },
            new Customer(),
            new Currency { CurrencyCode = "USD" }, new Product(), 100);

        //Assert
        Assert.AreEqual(discount1.DiscountAmount + discount2.DiscountAmount, discountamount.discountAmount);
    }

    [TestMethod]
    public async Task GetDiscountAmountProviderTest()
    {
        //Arrange
        var discount1 = new Discount {
            Name = "test",
            DiscountAmount = 10,
            CurrencyCode = "USD",
            IsEnabled = true,
            CalculateByPlugin = true,
            DiscountPluginName = "SampleDiscountAmountProvider",
            DiscountTypeId = DiscountType.AssignedToAllProducts
        };
        await _dicountService.InsertDiscount(discount1);
        //Act
        var amount = await _getDiscountAmountProviderHandler.Handle(
            new GetDiscountAmountProvider(discount1, new Customer(), new Product(), new Currency(), 100),
            CancellationToken.None);
        //Assert
        Assert.AreEqual(9, amount);
    }

    [TestMethod]
    public void LoadDiscountAmountProviderBySystemNameTest()
    {
        //Act
        var discountProvider =
            _discountProviderLoader.LoadDiscountAmountProviderBySystemName("SampleDiscountAmountProvider");
        //Assert
        Assert.IsNotNull(discountProvider);
    }

    [TestMethod]
    public void LoadDiscountAmountProvidersTest()
    {
        //Act
        var discountProviders = _discountProviderLoader.LoadDiscountAmountProviders();
        //Assert
        Assert.HasCount(1, discountProviders);
    }

    [TestMethod]
    public async Task ValidateDiscountTest_NTimes_InValid_WhenLimitReached()
    {
        //Arrange
        var discount = await InsertLimitedDiscount(DiscountLimitationType.NTimes, 2);
        await InsertUsage(discount.Id, "customer1");
        await InsertUsage(discount.Id, "customer2");
        //Act
        var result = await _discountValidationService.ValidateDiscount(discount, new Customer(), new Store(),
            new Currency { CurrencyCode = "USD" });
        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ValidateDiscountTest_NTimes_Valid_BelowLimit()
    {
        //Arrange
        var discount = await InsertLimitedDiscount(DiscountLimitationType.NTimes, 2);
        await InsertUsage(discount.Id, "customer1");
        await InsertUsage("otherDiscount", "customer1");
        //Act
        var result = await _discountValidationService.ValidateDiscount(discount, new Customer(), new Store(),
            new Currency { CurrencyCode = "USD" });
        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ValidateDiscountTest_NTimesPerUser_CountsOnlyTheCustomer()
    {
        //Arrange
        var discount = await InsertLimitedDiscount(DiscountLimitationType.NTimesPerUser, 1);
        var customer = new Customer();
        await InsertUsage(discount.Id, "otherCustomer");
        //Act
        var valid = await _discountValidationService.ValidateDiscount(discount, customer, new Store(),
            new Currency { CurrencyCode = "USD" });
        await InsertUsage(discount.Id, customer.Id);
        var used = await _discountValidationService.ValidateDiscount(discount, customer, new Store(),
            new Currency { CurrencyCode = "USD" });
        //Assert
        Assert.IsTrue(valid.IsValid);
        Assert.IsFalse(used.IsValid);
        Assert.AreEqual("ShoppingCart.Discount.CannotBeUsedAnymore", used.UserErrorResource);
    }

    [TestMethod]
    public async Task ValidateDiscountTest_NTimes_SeesUsageOnceTheHistoryEventClearsTheCount()
    {
        //Arrange
        var discount = await InsertLimitedDiscount(DiscountLimitationType.NTimes, 1);
        //Act - order placement validates, records the usage, and the next order validates again
        var first = await _discountValidationService.ValidateDiscount(discount, new Customer(), new Store(),
            new Currency { CurrencyCode = "USD" });
        var usage = new DiscountUsageHistory { DiscountId = discount.Id, CustomerId = "customer1", OrderId = "order" };
        await _discountUsageHistoryRepository.InsertAsync(usage);
        await new DiscountCacheEventHandler(_cacheBase).Handle(new EntityInserted<DiscountUsageHistory>(usage),
            CancellationToken.None);
        var second = await _discountValidationService.ValidateDiscount(discount, new Customer(), new Store(),
            new Currency { CurrencyCode = "USD" });
        //Assert
        Assert.IsTrue(first.IsValid);
        Assert.IsFalse(second.IsValid);
    }

    [TestMethod]
    public async Task ValidateDiscountTest_NTimes_CachesTheUsageCount()
    {
        //Arrange
        var discount = await InsertLimitedDiscount(DiscountLimitationType.NTimes, 2);
        await InsertUsage(discount.Id, "customer1");
        //Act
        var result = await _discountValidationService.ValidateDiscount(discount, new Customer(), new Store(),
            new Currency { CurrencyCode = "USD" });
        //Assert
        Assert.IsTrue(result.IsValid);
        Assert.IsTrue(_cacheBase.TryGet<int>(string.Format(CacheKey.DISCOUNTS_USED_TIMES_KEY, discount.Id),
            out var usedTimes));
        Assert.AreEqual(1, usedTimes);
    }

    [TestMethod]
    public async Task ExistsCodeInDiscountTest()
    {
        //Arrange
        await _discountCouponRepository.InsertAsync(new DiscountCoupon
            { CouponCode = "USED1", DiscountId = "discount1", Used = true });
        //Act & Assert
        Assert.IsTrue(await _discountValidationService.ExistsCodeInDiscount("USED1", "discount1", null));
        Assert.IsTrue(await _discountValidationService.ExistsCodeInDiscount("USED1", "discount1", true));
        Assert.IsFalse(await _discountValidationService.ExistsCodeInDiscount("USED1", "discount1", false));
        Assert.IsFalse(await _discountValidationService.ExistsCodeInDiscount("USED1", "discount2", null));
        Assert.IsFalse(await _discountValidationService.ExistsCodeInDiscount("", "discount1", null));
    }

    private async Task<Discount> InsertLimitedDiscount(DiscountLimitationType limitation, int times)
    {
        var discount = new Discount {
            Name = "limited",
            IsEnabled = true,
            CurrencyCode = "USD",
            DiscountLimitationId = limitation,
            LimitationTimes = times
        };
        await _dicountService.InsertDiscount(discount);
        return discount;
    }

    private Task InsertUsage(string discountId, string customerId)
    {
        return _discountUsageHistoryRepository.InsertAsync(new DiscountUsageHistory
            { DiscountId = discountId, CustomerId = customerId, OrderId = "order" });
    }

    private async Task<Discount> InsertLimitedDiscount(DiscountLimitationType limitation, int times,
        bool reused = true)
    {
        var discount = new Discount {
            Name = "limited", IsEnabled = true, DiscountLimitationId = limitation, LimitationTimes = times,
            Reused = reused
        };
        await _repository.InsertAsync(discount);
        return discount;
    }

    private async Task<DiscountCoupon> InsertCoupon(Discount discount, bool used)
    {
        var coupon = new DiscountCoupon {
            CouponCode = $"C{Guid.NewGuid():N}", DiscountId = discount.Id, Used = used, Qty = used ? 1 : 0
        };
        await _discountCouponRepository.InsertAsync(coupon);
        return coupon;
    }

    private static DiscountUsageHistory Usage(Discount discount, string customerId = "c1", string? couponCode = null)
    {
        return new DiscountUsageHistory {
            DiscountId = discount.Id, CustomerId = customerId, CouponCode = couponCode,
            OrderId = Guid.NewGuid().ToString("N")
        };
    }

    private int UsageCount(Discount discount)
    {
        return _discountUsageHistoryRepository.Table.Count(x => x.DiscountId == discount.Id);
    }

    [TestMethod]
    public async Task TryInsert_NTimesReached_ReturnsFalse()
    {
        var discount = await InsertLimitedDiscount(DiscountLimitationType.NTimes, 1);
        await _discountUsageHistoryRepository.InsertAsync(Usage(discount));

        Assert.IsFalse(await _dicountService.TryInsertDiscountUsageHistory(discount, Usage(discount, "c2")));
        Assert.AreEqual(1, UsageCount(discount));
    }

    [TestMethod]
    public async Task TryInsert_NTimesPerUser_OtherCustomerStillAllowed()
    {
        var discount = await InsertLimitedDiscount(DiscountLimitationType.NTimesPerUser, 1);
        await _discountUsageHistoryRepository.InsertAsync(Usage(discount));

        Assert.IsFalse(await _dicountService.TryInsertDiscountUsageHistory(discount, Usage(discount)));
        Assert.IsTrue(await _dicountService.TryInsertDiscountUsageHistory(discount, Usage(discount, "c2")));
        Assert.AreEqual(2, UsageCount(discount));
    }

    [TestMethod]
    public async Task TryInsert_SingleUseCouponAlreadyUsed_ReturnsFalse()
    {
        var discount = await InsertLimitedDiscount(DiscountLimitationType.Nolimits, 0, false);
        var coupon = await InsertCoupon(discount, true);

        Assert.IsFalse(await _dicountService.TryInsertDiscountUsageHistory(discount,
            Usage(discount, couponCode: coupon.CouponCode)));
        Assert.AreEqual(0, UsageCount(discount));
    }

    [TestMethod]
    public async Task TryInsert_ParallelUsesOfOneTimeDiscount_OnlyOneSucceeds()
    {
        var discount = await InsertLimitedDiscount(DiscountLimitationType.NTimes, 1);

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Task.Run(() =>
            _dicountService.TryInsertDiscountUsageHistory(discount, Usage(discount, $"c{i}")))));

        Assert.AreEqual(1, results.Count(x => x));
        Assert.AreEqual(1, UsageCount(discount));
    }

    [TestMethod]
    public async Task TryInsert_ParallelUsesOfSingleUseCoupon_OnlyOneSucceeds()
    {
        var discount = await InsertLimitedDiscount(DiscountLimitationType.Nolimits, 0, false);
        var coupon = await InsertCoupon(discount, false);

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Task.Run(() =>
            _dicountService.TryInsertDiscountUsageHistory(discount,
                Usage(discount, $"c{i}", coupon.CouponCode)))));

        Assert.AreEqual(1, results.Count(x => x));
        var stored = await _discountCouponRepository.GetByIdAsync(coupon.Id);
        Assert.IsNotNull(stored);
        Assert.IsTrue(stored.Used);
        Assert.AreEqual(1, stored.Qty);
    }

    [TestMethod]
    public async Task Release_DeletesRowAndFreesCoupon()
    {
        var discount = await InsertLimitedDiscount(DiscountLimitationType.Nolimits, 0, false);
        var coupon = await InsertCoupon(discount, false);
        var usage = Usage(discount, couponCode: coupon.CouponCode);
        Assert.IsTrue(await _dicountService.TryInsertDiscountUsageHistory(discount, usage));

        await _dicountService.ReleaseDiscountUsageHistory(usage);

        Assert.AreEqual(0, UsageCount(discount));
        var stored = await _discountCouponRepository.GetByIdAsync(coupon.Id);
        Assert.IsNotNull(stored);
        Assert.IsFalse(stored.Used);
        Assert.AreEqual(0, stored.Qty);
    }
}
