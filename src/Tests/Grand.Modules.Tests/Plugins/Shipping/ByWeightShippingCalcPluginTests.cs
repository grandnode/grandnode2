using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.CheckoutAttributes;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Shipping;
using Grand.Infrastructure;
using Grand.Infrastructure.Caching;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Shipping.ByWeight;
using Shipping.ByWeight.Domain;
using Shipping.ByWeight.Services;

namespace Grand.Modules.Tests.Plugins.Shipping;

[TestClass]
public class ByWeightShippingCalcPluginTests
{
    [TestMethod]
    public async Task GetShippingOptions_CustomerWithoutCheckoutAttributes_DoesNotThrow()
    {
        var product = new Product { Weight = 2 };
        var productService = new Mock<IProductService>();
        productService.Setup(x => x.GetProductById(product.Id, It.IsAny<bool>())).ReturnsAsync(product);
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(x => x.StoreContext.CurrentStore).Returns(new Grand.Domain.Stores.Store());
        contextAccessor.Setup(x => x.WorkContext.CurrentCustomer).Returns(new Customer());
        var shippingMethodService = new Mock<IShippingMethodService>();
        shippingMethodService
            .Setup(x => x.GetAllShippingMethods(It.IsAny<string>(), It.IsAny<Customer>(), It.IsAny<string>()))
            .ReturnsAsync(new List<ShippingMethod>());
        var provider = new ByWeightShippingCalcPlugin(shippingMethodService.Object, contextAccessor.Object,
            Mock.Of<IRequestTranslationService>(), productService.Object, Mock.Of<ICheckoutAttributeParser>(),
            Mock.Of<ICurrencyService>(), Mock.Of<IPricingService>(), Mock.Of<IShippingByWeightService>(),
            new ByWeightShippingSettings());
        //a customer who never chose checkout attributes, or whose choice the last order cleared
        var request = new GetShippingOptionRequest {
            Customer = new Customer(),
            StoreId = "store",
            ShippingAddress = new Address(),
            Items = [
                new GetShippingOptionRequest.PackageItem(new ShoppingCartItem
                    { ProductId = product.Id, Quantity = 1, IsFreeShipping = true })
            ]
        };

        var response = await provider.GetShippingOptions(request);

        Assert.IsTrue(response.Success);
    }

    private static readonly ShippingByWeightRecord Record = new() {
        AdditionalFixedCost = 10, RatePerWeightUnit = 1, PercentageRateOfSubtotal = 5, From = 0, To = 1000
    };

    private static async Task<(GetShippingOptionResponse Response, Mock<IShippingByWeightService> Service)> Rate(
        params (string WarehouseId, double Weight, double SubTotal)[] items)
    {
        var products = items.Select(x => new Product { Weight = x.Weight }).ToList();
        var productService = new Mock<IProductService>();
        var pricingService = new Mock<IPricingService>();
        var request = new GetShippingOptionRequest {
            Customer = new Customer(),
            StoreId = "store",
            ShippingAddress = new Address { CountryId = "country" }
        };
        for (var i = 0; i < items.Length; i++)
        {
            var product = products[i];
            var cartItem = new ShoppingCartItem { ProductId = product.Id, Quantity = 1, WarehouseId = items[i].WarehouseId };
            productService.Setup(x => x.GetProductById(product.Id, It.IsAny<bool>())).ReturnsAsync(product);
            pricingService.Setup(x => x.GetSubTotal(cartItem, product, It.IsAny<Customer>(),
                    It.IsAny<Grand.Domain.Stores.Store>(), It.IsAny<Currency>(), It.IsAny<bool>()))
                .ReturnsAsync((items[i].SubTotal, 0d, []));
            request.Items.Add(new GetShippingOptionRequest.PackageItem(cartItem));
        }

        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(x => x.StoreContext.CurrentStore).Returns(new Grand.Domain.Stores.Store { Id = "store" });
        contextAccessor.Setup(x => x.WorkContext.CurrentCustomer).Returns(new Customer());
        contextAccessor.Setup(x => x.WorkContext.WorkingLanguage).Returns(new Language());
        contextAccessor.Setup(x => x.WorkContext.WorkingCurrency).Returns(new Currency());
        var shippingMethodService = new Mock<IShippingMethodService>();
        shippingMethodService
            .Setup(x => x.GetAllShippingMethods(It.IsAny<string>(), It.IsAny<Customer>(), It.IsAny<string>()))
            .ReturnsAsync([new ShippingMethod { Id = "method", Name = "By weight" }]);
        var currencyService = new Mock<ICurrencyService>();
        currencyService.Setup(x => x.ConvertFromPrimaryStoreCurrency(It.IsAny<double>(), It.IsAny<Currency>()))
            .ReturnsAsync((double amount, Currency _) => amount);
        var shippingByWeightService = new Mock<IShippingByWeightService>();
        shippingByWeightService.Setup(x => x.FindRecord("method", "store", It.IsAny<string>(), "country",
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<double>()))
            .ReturnsAsync(Record);
        var provider = new ByWeightShippingCalcPlugin(shippingMethodService.Object, contextAccessor.Object,
            Mock.Of<IRequestTranslationService>(), productService.Object, Mock.Of<ICheckoutAttributeParser>(),
            currencyService.Object, pricingService.Object, shippingByWeightService.Object,
            new ByWeightShippingSettings());

        return (await provider.GetShippingOptions(request), shippingByWeightService);
    }

    [TestMethod]
    public async Task GetShippingOptions_SingleWarehouse_RatesWholeCartOnce()
    {
        var (response, _) = await Rate(("w1", 4, 120), ("w1", 6, 80));

        //10 fixed + 10 kg * 1 + 5% of 200
        Assert.AreEqual(30, response.ShippingOptions.Single().Rate);
    }

    [TestMethod]
    public async Task GetShippingOptions_TwoWarehouses_RatesEachWarehouseOnItsOwnItems()
    {
        var (response, service) = await Rate(("w1", 5, 100), ("w2", 5, 100));

        //each warehouse: 10 fixed + 5 kg * 1 + 5% of 100
        Assert.AreEqual(40, response.ShippingOptions.Single().Rate);
        service.Verify(x => x.FindRecord("method", "store", "w1", "country", It.IsAny<string>(),
            It.IsAny<string>(), 5), Times.Once);
        service.Verify(x => x.FindRecord("method", "store", "w2", "country", It.IsAny<string>(),
            It.IsAny<string>(), 5), Times.Once);
    }

    private static Task<ShippingByWeightRecord?> FindRecord(List<ShippingByWeightRecord> records,
        string? warehouseId, string? stateProvinceId, string? zip)
    {
        var cache = new Mock<ICacheBase>();
        cache.Setup(x => x.GetAsync(It.IsAny<string>(),
                It.IsAny<Func<Task<IPagedList<ShippingByWeightRecord>>>>()))
            .ReturnsAsync(new PagedList<ShippingByWeightRecord>(records, 0, int.MaxValue));
        var service = new ShippingByWeightService(cache.Object, Mock.Of<Grand.Data.IRepository<ShippingByWeightRecord>>(),
            Mock.Of<IMediator>());

        return service.FindRecord("method", "store", warehouseId, "country", stateProvinceId, zip, 1);
    }

    [TestMethod]
    [DataRow(null, null, null)]
    [DataRow("", "", "")]
    public async Task FindRecord_EmptyRequestValues_SkipRecordsBoundToAValue(string? warehouseId,
        string? stateProvinceId, string? zip)
    {
        var general = new ShippingByWeightRecord { ShippingMethodId = "method", To = 10 };
        List<ShippingByWeightRecord> records = [
            new() { ShippingMethodId = "method", To = 10, WarehouseId = "w1" },
            new() { ShippingMethodId = "method", To = 10, StateProvinceId = "state" },
            new() { ShippingMethodId = "method", To = 10, Zip = "00-001" },
            general
        ];

        var record = await FindRecord(records, warehouseId, stateProvinceId, zip);

        Assert.AreSame(general, record);
    }

    [TestMethod]
    public async Task FindRecord_RequestValues_PreferRecordsBoundToThem()
    {
        var bound = new ShippingByWeightRecord {
            ShippingMethodId = "method", To = 10, WarehouseId = "w1", StateProvinceId = "state", Zip = "00-001"
        };
        List<ShippingByWeightRecord> records = [new() { ShippingMethodId = "method", To = 10 }, bound];

        var record = await FindRecord(records, "w1", "state", "00-001");

        Assert.AreSame(bound, record);
    }
}
