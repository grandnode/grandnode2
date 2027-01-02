using Grand.Business.Catalog.Events.Handlers.Cache;
using Grand.Business.Catalog.Services.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Data;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Discounts;
using Grand.Domain.Stores;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Events;
using Grand.Infrastructure.Tests.Caching;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Catalog.Tests.Services.Discounts;

/// <summary>
///     A product list validates the same discount once for each of its products: the service must read the
///     database once for all of them, and again as soon as the answer may have changed
/// </summary>
[TestClass]
public class DiscountValidationServiceTests
{
    private readonly MemoryCacheBase _cacheBase;
    private readonly Mock<IRepository<DiscountCoupon>> _couponRepository;
    private readonly Mock<IRepository<DiscountUsageHistory>> _usageRepository;
    private readonly DiscountValidationService _service;

    public DiscountValidationServiceTests()
    {
        _cacheBase = new MemoryCacheBase(MemoryCacheTest.Get(), new CacheConfig { DefaultCacheTimeMinutes = 1 });
        _couponRepository = new Mock<IRepository<DiscountCoupon>>();
        _couponRepository.Setup(x => x.Table).Returns(new List<DiscountCoupon>().AsQueryable());
        _usageRepository = new Mock<IRepository<DiscountUsageHistory>>();
        _usageRepository.Setup(x => x.Table).Returns(new List<DiscountUsageHistory>().AsQueryable());
        _service = new DiscountValidationService(new Mock<IDiscountProviderLoader>().Object,
            _couponRepository.Object, _usageRepository.Object, _cacheBase);
    }

    private static Discount PerUserDiscount(string id = "discount1")
    {
        return new Discount {
            Id = id,
            IsEnabled = true,
            CurrencyCode = "USD",
            DiscountTypeId = DiscountType.AssignedToAllProducts,
            DiscountLimitationId = DiscountLimitationType.NTimesPerUser,
            LimitationTimes = 1
        };
    }

    private static Discount CouponDiscount()
    {
        return new Discount {
            Id = "discount1",
            IsEnabled = true,
            CurrencyCode = "USD",
            DiscountTypeId = DiscountType.AssignedToAllProducts,
            RequiresCouponCode = true,
            Reused = true
        };
    }

    private async Task<bool> IsValid(Discount discount, Customer customer)
    {
        var result = await _service.ValidateDiscount(discount, customer, new Store { Id = "store1" },
            new Currency { CurrencyCode = "USD" });
        return result.IsValid;
    }

    private void UsedTimes(int usedTimes)
    {
        _usageRepository
            .Setup(x => x.CountAsync(It.IsAny<IQueryable<DiscountUsageHistory>>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                //the products of a list all ask before the first answer is back
                await Task.Delay(20);
                return usedTimes;
            });
    }

    private void VerifyCounted(Times times)
    {
        _usageRepository.Verify(
            x => x.CountAsync(It.IsAny<IQueryable<DiscountUsageHistory>>(), It.IsAny<CancellationToken>()), times);
    }

    private void VerifyCouponRead(Times times)
    {
        _couponRepository.Verify(
            x => x.AnyAsync(It.IsAny<IQueryable<DiscountCoupon>>(), It.IsAny<CancellationToken>()), times);
    }

    private static Customer CustomerWithCoupon(string couponCode)
    {
        var customer = new Customer { Id = "customer1" };
        customer.UserFields.Add(new UserField
            { Key = SystemCustomerFieldNames.DiscountCoupons, Value = couponCode, StoreId = "" });
        return customer;
    }

    [TestMethod]
    public async Task ValidateDiscount_ForManyProductsAtOnce_CountsTheUsesOfTheCustomerOnce()
    {
        UsedTimes(0);
        var customer = new Customer { Id = "customer1" };

        var results = await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => IsValid(PerUserDiscount(), customer)));

        Assert.IsTrue(results.All(x => x));
        VerifyCounted(Times.Once());
    }

    [TestMethod]
    public async Task ValidateDiscount_OnSeveralThreadsAtOnce_CountsTheUsesOfTheCustomerOnce()
    {
        //the products of a list continue on several threads as soon as an earlier read is back
        UsedTimes(0);
        _usageRepository.Setup(x => x.Table).Returns(() =>
        {
            Thread.Sleep(50);
            return new List<DiscountUsageHistory>().AsQueryable();
        });
        var customer = new Customer { Id = "customer1" };

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => IsValid(PerUserDiscount(), customer))));

        VerifyCounted(Times.Once());
    }

    [TestMethod]
    public async Task ValidateDiscount_AnotherCustomerOrDiscount_CountsAgain()
    {
        UsedTimes(0);

        await IsValid(PerUserDiscount(), new Customer { Id = "customer1" });
        await IsValid(PerUserDiscount(), new Customer { Id = "customer2" });
        await IsValid(PerUserDiscount("discount2"), new Customer { Id = "customer1" });

        VerifyCounted(Times.Exactly(3));
    }

    [TestMethod]
    public async Task ValidateDiscount_AfterAUseIsRecorded_CountsAgain()
    {
        var customer = new Customer { Id = "customer1" };
        UsedTimes(0);
        var before = await IsValid(PerUserDiscount(), customer);

        UsedTimes(1);
        await new DiscountCacheEventHandler(_cacheBase).Handle(
            new EntityInserted<DiscountUsageHistory>(new DiscountUsageHistory()), CancellationToken.None);
        var after = await IsValid(PerUserDiscount(), customer);

        Assert.IsTrue(before);
        Assert.IsFalse(after);
    }

    [TestMethod]
    public async Task ValidateDiscount_ForManyProducts_ReadsAnAppliedCouponOnce()
    {
        var customer = CustomerWithCoupon("CODE1");

        for (var i = 0; i < 24; i++)
            await IsValid(CouponDiscount(), customer);

        VerifyCouponRead(Times.Once());
    }

    [TestMethod]
    public async Task ValidateDiscount_AfterTheCouponChanges_ReadsTheNewOne()
    {
        await IsValid(CouponDiscount(), CustomerWithCoupon("CODE1"));
        await IsValid(CouponDiscount(), CustomerWithCoupon("CODE2"));

        VerifyCouponRead(Times.Exactly(2));
    }

    [TestMethod]
    public async Task ValidateDiscount_AfterACouponIsDeleted_ReadsItAgain()
    {
        var customer = CustomerWithCoupon("CODE1");
        await IsValid(CouponDiscount(), customer);

        await new DiscountCacheEventHandler(_cacheBase).Handle(
            new EntityDeleted<DiscountCoupon>(new DiscountCoupon()), CancellationToken.None);
        await IsValid(CouponDiscount(), customer);

        VerifyCouponRead(Times.Exactly(2));
    }
}
