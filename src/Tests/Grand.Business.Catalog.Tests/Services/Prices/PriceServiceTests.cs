using Grand.Business.Catalog.Services.Prices;
using Grand.Business.Common.Services.Directory;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Data;
using Grand.Data.Mongo;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Discounts;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Caching;
using Grand.SharedKernel.Extensions;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Catalog.Tests.Services.Prices;

[TestClass]
public class PriceServiceTests
{
    private CatalogSettings _catalogSettings;
    private Currency _currency;
    private ICurrencyService _currencyService;
    private CurrencySettings _currencySettings;
    private IMediator _eventPublisher;
    private IPricingService _pricingService;
    private IProductService _productService;
    private ShoppingCartSettings _shoppingCartSettings;
    private Store _store;
    private IContextAccessor _workContext;
    private Mock<IDiscountService> tempDiscountServiceMock;
    private Mock<IProductService> tempProductService;
    private Mock<IContextAccessor> tempWorkContext;
    private Mock<IDiscountHandlerService> tempDiscountApplicationService;
    private IDiscountService _discountService;
    public PriceServiceTests()
    {
        var settingsPath = Path.Combine("", CommonPath.AppData, CommonPath.SettingsFile);
        DataSettingsManager.Initialize(settingsPath);

        _store = new Store { Id = "1" };
        _currency = new Currency {
            Id = "1",
            CurrencyCode = "USD",
            Rate = 1,
            Published = true,
            MidpointRoundId = MidpointRounding.ToEven,
            RoundingTypeId = RoundingType.Rounding001
        };
        tempWorkContext = new Mock<IContextAccessor>();
        {
            tempWorkContext.Setup(instance => instance.WorkContext.WorkingCurrency).Returns(_currency);
            tempWorkContext.Setup(c => c.StoreContext.CurrentStore).Returns(_store);
            _workContext = tempWorkContext.Object;
        }

        tempProductService = new Mock<IProductService>();
        {
            _productService = tempProductService.Object;
        }
        _shoppingCartSettings = new ShoppingCartSettings();
        _catalogSettings = new CatalogSettings();
        var eventPublisher = new Mock<IMediator>();
        _eventPublisher = eventPublisher.Object;

        _currencySettings = new CurrencySettings {
            PrimaryExchangeRateCurrencyId = "1",
            PrimaryStoreCurrencyId = "1"
        };


        tempDiscountServiceMock = new Mock<IDiscountService>();
        {
            _discountService = tempDiscountServiceMock.Object;
        }
        var tempCurrency = new Mock<ICurrencyService>();
        {
            tempCurrency.Setup(instance => instance.GetPrimaryStoreCurrency()).ReturnsAsync(_currency);
        }
        var cacheManager = new Mock<ICacheBase>().Object;
        IRepository<Currency> _currencyRepository;
        var tempCurrencyRepository = new Mock<IRepository<Currency>>();
        {
            var IMongoCollection = new Mock<MongoRepository<Currency>>(Mock.Of<IAuditInfoProvider>()).Object;
            IMongoCollection.Insert(_currency);


            tempCurrencyRepository.Setup(x => x.Table).Returns(IMongoCollection.Table);
            tempCurrencyRepository.Setup(x => x.GetByIdAsync(_currency.Id)).ReturnsAsync(_currency);
            _currencyRepository = tempCurrencyRepository.Object;
        }

        var _aclService = new Mock<IAclService>().Object;
        var _serviceProvider = new Mock<IServiceProvider>().Object;

        _currencyService = new CurrencyService(
            cacheManager, _currencyRepository, _aclService,
            _currencySettings, _eventPublisher);

        tempDiscountApplicationService = new Mock<IDiscountHandlerService>();

        _pricingService = new PricingService(
            _productService,
            _eventPublisher,
            _currencyService,
            tempDiscountApplicationService.Object,
            _shoppingCartSettings,
            _catalogSettings);
    }

    [TestMethod]
    public async Task Can_get_final_product_price()
    {
        var product = new Product {
            Id = "1",
            Name = "product name 01",
            Price = 49.99,
            EnteredPrice = false,
            Published = true
        };
        product.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 49.99 });

        var currency = new Currency {
            Id = "1",
            CurrencyCode = "USD",
            Rate = 1,
            Published = true,
            MidpointRoundId = MidpointRounding.ToEven,
            RoundingTypeId = RoundingType.Rounding001
        };
        var customer = new Customer();
        var pr = await _pricingService.GetFinalPrice(product, customer, _store, currency, 0, false);
        Assert.AreEqual(49.99, pr.finalPrice);
        //returned price FOR ONE UNIT should be the same, even if quantity is different than 1
        Assert.AreEqual(49.99,
            (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 0, false, 10)).finalPrice);
    }

    [TestMethod]
    public async Task Can_get_final_product_price_with_tier_prices()
    {
        var product = new Product {
            Id = "1",
            Name = "product name 01",
            Price = 49.99,
            EnteredPrice = false,
            Published = true
        };
        product.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 49.99 });
        //TierPrice is simply "the more you buy, the less you pay"
        product.TierPrices.Add(new TierPrice { Price = 10, Quantity = 10, CurrencyCode = "USD" });
        product.TierPrices.Add(new TierPrice { Price = 2, Quantity = 200, CurrencyCode = "USD" });

        var customer = new Customer();

        /*
        quantity: <=9           price: 49.99
        quantity: 10-199        price: 10
        quantity: >=200         price: 2
        */

        Assert.AreEqual(49.99,
            (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 0, false)).finalPrice);
        Assert.AreEqual(49.99,
            (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 0, false, 5)).finalPrice);
        Assert.AreEqual(49.99,
            (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 0, false, 9)).finalPrice);

        Assert.AreEqual(10,
            (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 0, false, 10)).finalPrice);
        Assert.AreEqual(10,
            (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 0, false, 11)).finalPrice);
        Assert.AreEqual(10,
            (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 0, false, 151)).finalPrice);
        Assert.AreEqual(10,
            (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 0, false, 199)).finalPrice);

        var p1 = (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 0, false, 200)).finalPrice;
        Assert.AreEqual(2, p1);
        Assert.AreEqual(2,
            (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 0, false, 201)).finalPrice);
        Assert.AreEqual(2,
            (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 0, false, 22201)).finalPrice);
    }


    [TestMethod]
    public async Task Can_get_final_product_price_with_additionalFee()
    {
        //tests if price is valid for additional charge (additional fee) 
        var product = new Product {
            Id = "1",
            Name = "product name 01",
            Price = 49.99,
            EnteredPrice = false,
            Published = true
        };
        product.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 49.99 });
        var customer = new Customer();

        //additional charge +1000
        //==1049.99
        Assert.AreEqual(1049.99,
            (await _pricingService.GetFinalPrice(product, customer, _store, _currency, 1000, false)).finalPrice);
    }

    [TestMethod]
    public async Task Can_get_final_product_price_with_discount()
    {
        var product = new Product {
            Id = "1",
            Name = "product name 01",
            Price = 49.99,
            EnteredPrice = false,
            Published = true
        };
        product.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 49.99 });
        var customer = new Customer();

        var discount001 = new Discount {
            Id = "1",
            Name = "Discount 001",
            DiscountTypeId = DiscountType.AssignedToSkus,
            DiscountAmount = 10,
            DiscountLimitationId = DiscountLimitationType.Nolimits,
            CurrencyCode = _currency.CurrencyCode
        };

        product.AppliedDiscounts.Add(discount001.Id);

        var discountAmount = discount001.DiscountAmount;
        tempDiscountApplicationService.Setup(x => x.GetAllowedDiscounts(It.IsAny<Product>(), It.IsAny<Customer>(), It.IsAny<Store>(),
            It.IsAny<Currency>())).ReturnsAsync((new List<ApplyDiscount>() {
                     new ApplyDiscount()
                        {
                        DiscountId = discount001.Id
                    }
            }));

        tempDiscountApplicationService.Setup(x => x.GetDiscountAmount(It.IsAny<Product>(), It.IsAny<Customer>(), It.IsAny<Store>(), It.IsAny<Currency>(), It.IsAny<double>()))
            .ReturnsAsync((new List<ApplyDiscount>(), 10));

        //it should return 39.99 - price cheaper about 10 
        var finalprice = await _pricingService.GetFinalPrice(product, customer, _store, _currency);
        var pp = finalprice.finalPrice;

        Assert.AreEqual(39.99, pp);
    }

    [TestMethod]
    public async Task Can_get_shopping_cart_item_unitPrice()
    {
        var customer001 = new Customer { Id = "98767" };
        tempWorkContext.Setup(x => x.WorkContext.CurrentCustomer).Returns(customer001);
        tempWorkContext.Setup(x => x.WorkContext.WorkingCurrency).Returns(_currency);
        var product001 = new Product {
            Id = "242422",
            Name = "product name 01",
            Price = 49.99,
            EnteredPrice = false,
            Published = true
        };
        product001.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 49.99 });
        tempProductService.Setup(x => x.GetProductById("242422", false)).ReturnsAsync(product001);


        var shoppingCartItem = new ShoppingCartItem {
            ProductId = product001.Id,
            Quantity = 2
        };

        customer001.ShoppingCartItems.Add(shoppingCartItem);

        tempDiscountServiceMock
            .Setup(x => x.GetActiveDiscountsByContext(DiscountType.AssignedToCategories, "1", _currency.CurrencyCode))
            .ReturnsAsync(new List<Discount>());
        tempDiscountServiceMock
            .Setup(x => x.GetActiveDiscountsByContext(DiscountType.AssignedToCollections, "1", _currency.CurrencyCode))
            .ReturnsAsync(new List<Discount>());
        tempDiscountServiceMock
            .Setup(x => x.GetActiveDiscountsByContext(DiscountType.AssignedToAllProducts, "1", _currency.CurrencyCode))
            .ReturnsAsync(new List<Discount>());
        var pp = (await _pricingService.GetUnitPrice(shoppingCartItem, product001, customer001, _store, _currency))
            .unitprice;
        Assert.AreEqual(49.99, pp);
    }

    [TestMethod]
    [DataRow(false, 4, 49.99)]
    [DataRow(false, 7, 9)]
    [DataRow(false, 12, 8)]
    [DataRow(true, 4, 49.99)]
    [DataRow(true, 7, 9)]
    [DataRow(true, 12, 8)]
    public async Task GetUnitPrice_CombinationTierPrices_PicksTheTierForTheQuantityWhateverTheEntryOrder(
        bool enteredDescending, int quantity, double expected)
    {
        //Arrange - the admin appends tiers in the order they are entered, so the list is not sorted by quantity
        var product = new Product { Id = "comb", Price = 49.99, Published = true };
        product.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 49.99 });
        var mapping = new ProductAttributeMapping { Id = "m1", AttributeControlTypeId = AttributeControlType.DropdownList };
        mapping.ProductAttributeValues.Add(new ProductAttributeValue { Id = "v1" });
        product.ProductAttributeMappings.Add(mapping);
        var attributes = new List<CustomAttribute> { new() { Key = "m1", Value = "v1" } };
        var combination = new ProductAttributeCombination { Attributes = attributes };
        var tiers = new[] {
            new ProductCombinationTierPrices { Quantity = 5, Price = 9 },
            new ProductCombinationTierPrices { Quantity = 10, Price = 8 }
        };
        foreach (var tier in enteredDescending ? tiers.Reverse() : tiers)
            combination.TierPrices.Add(tier);
        product.ProductAttributeCombinations.Add(combination);
        var currencyService = new Mock<ICurrencyService>();
        currencyService.Setup(x => x.ConvertFromPrimaryStoreCurrency(It.IsAny<double>(), _currency))
            .ReturnsAsync((double amount, Currency _) => amount);
        var pricingService = new PricingService(_productService, _eventPublisher, currencyService.Object,
            tempDiscountApplicationService.Object, _shoppingCartSettings, _catalogSettings);

        //Act
        var (unitPrice, _, _) = await pricingService.GetUnitPrice(product, new Customer(), _store, _currency,
            ShoppingCartType.ShoppingCart, quantity, attributes, null, null, null, false);

        //Assert
        Assert.AreEqual(expected, unitPrice);
    }

    [TestMethod]
    [DataRow(false, true, 6)]
    [DataRow(true, true, 6)]
    [DataRow(false, false, 8)]
    [DataRow(true, false, 8)]
    public async Task GetUnitPrice_CombinationTierPricesForTheSameQuantity_PicksTheCheapestAvailable(
        bool groupTierFirst, bool inGroup, double expected)
    {
        //Arrange - a tier for all customers and a cheaper one for a customer group, both from 10 units
        var product = new Product { Id = "comb", Price = 49.99, Published = true };
        product.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 49.99 });
        var mapping = new ProductAttributeMapping { Id = "m1", AttributeControlTypeId = AttributeControlType.DropdownList };
        mapping.ProductAttributeValues.Add(new ProductAttributeValue { Id = "v1" });
        product.ProductAttributeMappings.Add(mapping);
        var attributes = new List<CustomAttribute> { new() { Key = "m1", Value = "v1" } };
        var combination = new ProductAttributeCombination { Attributes = attributes };
        var tiers = new[] {
            new ProductCombinationTierPrices { Quantity = 10, Price = 6, CustomerGroupId = "wholesale" },
            new ProductCombinationTierPrices { Quantity = 10, Price = 8 }
        };
        foreach (var tier in groupTierFirst ? tiers : tiers.Reverse())
            combination.TierPrices.Add(tier);
        product.ProductAttributeCombinations.Add(combination);
        var customer = new Customer();
        if (inGroup)
            customer.Groups.Add("wholesale");
        var currencyService = new Mock<ICurrencyService>();
        currencyService.Setup(x => x.ConvertFromPrimaryStoreCurrency(It.IsAny<double>(), _currency))
            .ReturnsAsync((double amount, Currency _) => amount);
        var pricingService = new PricingService(_productService, _eventPublisher, currencyService.Object,
            tempDiscountApplicationService.Object, _shoppingCartSettings, _catalogSettings);

        //Act
        var (unitPrice, _, _) = await pricingService.GetUnitPrice(product, customer, _store, _currency,
            ShoppingCartType.ShoppingCart, 12, attributes, null, null, null, false);

        //Assert
        Assert.AreEqual(expected, unitPrice);
    }

    [TestMethod]
    [DataRow(false, 20)]
    [DataRow(true, 30)]
    public async Task GetUnitPrice_ReservationAcrossClockChange_ChargesWholeDays(bool incBothDate, double expected)
    {
        var customer = new Customer { Id = "98767" };
        tempWorkContext.Setup(x => x.WorkContext.CurrentCustomer).Returns(customer);
        tempWorkContext.Setup(x => x.WorkContext.WorkingCurrency).Returns(_currency);
        var product = new Product {
            Id = "res1", Price = 10, Published = true, ProductTypeId = ProductType.Reservation,
            IntervalUnitId = IntervalUnit.Day, IncBothDate = incBothDate
        };
        product.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 10 });
        tempDiscountServiceMock
            .Setup(x => x.GetActiveDiscountsByContext(It.IsAny<DiscountType>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new List<Discount>());
        //the store's midnights of 2030-03-30 and 2030-04-01 in Warsaw: 47 hours, the clocks go forward between them
        var item = new ShoppingCartItem {
            ProductId = product.Id, Quantity = 1,
            RentalStartDateUtc = new DateTime(2030, 3, 29, 23, 0, 0, DateTimeKind.Utc),
            RentalEndDateUtc = new DateTime(2030, 3, 31, 22, 0, 0, DateTimeKind.Utc)
        };

        var price = (await _pricingService.GetUnitPrice(item, product, customer, _store, _currency)).unitprice;

        Assert.AreEqual(expected, price);
    }

    [TestMethod]
    public async Task GetUnitPrice_ReservationOfHalfADayMore_RoundsTheHalfUp()
    {
        var customer = new Customer { Id = "98767" };
        tempWorkContext.Setup(x => x.WorkContext.CurrentCustomer).Returns(customer);
        tempWorkContext.Setup(x => x.WorkContext.WorkingCurrency).Returns(_currency);
        var product = new Product {
            Id = "res1", Price = 10, Published = true, ProductTypeId = ProductType.Reservation,
            IntervalUnitId = IntervalUnit.Day
        };
        product.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 10 });
        tempDiscountServiceMock
            .Setup(x => x.GetActiveDiscountsByContext(It.IsAny<DiscountType>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new List<Discount>());
        //a range that does not run from midnight to midnight, e.g. stored before the store's time zone was used:
        //2.5 days are charged as 3, not rounded to the even 2
        var item = new ShoppingCartItem {
            ProductId = product.Id, Quantity = 1,
            RentalStartDateUtc = new DateTime(2030, 1, 10, 0, 0, 0, DateTimeKind.Utc),
            RentalEndDateUtc = new DateTime(2030, 1, 12, 12, 0, 0, DateTimeKind.Utc)
        };

        var price = (await _pricingService.GetUnitPrice(item, product, customer, _store, _currency)).unitprice;

        Assert.AreEqual(30, price);
    }

    [TestMethod]
    public async Task GetSubTotal_PricesTheItemForTheGivenCustomerStoreAndCurrency()
    {
        //Arrange - nothing is set on the ambient context: the price must come from the arguments alone
        var product = new Product { Id = "explicit", Name = "explicit", Price = 10, Published = true };
        product.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 10 });
        var customer = new Customer { Id = "c-explicit" };
        var item = new ShoppingCartItem { ProductId = product.Id, Quantity = 3 };
        tempDiscountApplicationService.Setup(x => x.GetDiscountAmount(It.IsAny<Product>(), customer, _store,
                _currency, It.IsAny<double>()))
            .ReturnsAsync((new List<ApplyDiscount>(), 0));

        //Act
        var (subTotal, _, _) = await _pricingService.GetSubTotal(item, product, customer, _store, _currency);

        //Assert
        Assert.AreEqual(30, subTotal);
    }

    [TestMethod]
    public async Task GetProductAttributeValuePriceAdjustment_ConvertsToTheGivenCurrency()
    {
        //Arrange - a working currency at twice the primary one, so the conversion shows
        var eur = new Currency { Id = "2", CurrencyCode = "EUR", Rate = 2, Published = true,
            MidpointRoundId = MidpointRounding.ToEven, RoundingTypeId = RoundingType.Rounding001 };
        var value = new ProductAttributeValue { PriceAdjustment = 10, AttributeValueTypeId = AttributeValueType.Simple };
        var currencyService = new Mock<ICurrencyService>();
        currencyService.Setup(x => x.ConvertFromPrimaryStoreCurrency(10, eur)).ReturnsAsync(20);
        var pricingService = new PricingService(_productService, _eventPublisher, currencyService.Object,
            tempDiscountApplicationService.Object, _shoppingCartSettings, _catalogSettings);

        //Act
        var adjustment =
            await pricingService.GetProductAttributeValuePriceAdjustment(value, new Customer(), _store, eur);

        //Assert
        Assert.AreEqual(20, adjustment);
    }

    [TestMethod]
    public async Task GetProductAttributeValuePriceAdjustment_NegativeAdjustment_ConvertsToTheGivenCurrency()
    {
        //Arrange - a reduction is converted with the same rate as a surcharge
        var eur = new Currency { Id = "2", CurrencyCode = "EUR", Rate = 2, Published = true,
            MidpointRoundId = MidpointRounding.ToEven, RoundingTypeId = RoundingType.Rounding001 };
        var value = new ProductAttributeValue { PriceAdjustment = -5, AttributeValueTypeId = AttributeValueType.Simple };
        var currencyService = new Mock<ICurrencyService>();
        currencyService.Setup(x => x.ConvertFromPrimaryStoreCurrency(-5, eur)).ReturnsAsync(-10);
        var pricingService = new PricingService(_productService, _eventPublisher, currencyService.Object,
            tempDiscountApplicationService.Object, _shoppingCartSettings, _catalogSettings);

        //Act
        var adjustment =
            await pricingService.GetProductAttributeValuePriceAdjustment(value, new Customer(), _store, eur);

        //Assert
        Assert.AreEqual(-10, adjustment);
    }

    [TestMethod]
    public async Task GetProductAttributeValuePriceAdjustment_AssociatedProduct_ConvertsTheAdditionalCharge()
    {
        //Arrange - the associated product is priced in EUR, the additional charge is entered in the primary currency
        var eur = new Currency { Id = "2", CurrencyCode = "EUR", Rate = 2, Published = true,
            MidpointRoundId = MidpointRounding.ToEven, RoundingTypeId = RoundingType.Rounding001 };
        var associatedProduct = new Product { Id = "assoc", Price = 15, Published = true };
        associatedProduct.ProductPrices.Add(new ProductPrice { CurrencyCode = "EUR", Price = 30 });
        tempProductService.Setup(x => x.GetProductById("assoc", It.IsAny<bool>())).ReturnsAsync(associatedProduct);
        tempDiscountApplicationService.Setup(x => x.GetDiscountAmount(It.IsAny<Product>(), It.IsAny<Customer>(),
                It.IsAny<Store>(), It.IsAny<Currency>(), It.IsAny<double>()))
            .ReturnsAsync((new List<ApplyDiscount>(), 0));
        var value = new ProductAttributeValue {
            AttributeValueTypeId = AttributeValueType.AssociatedToProduct, AssociatedProductId = "assoc",
            PriceAdjustment = 5, Quantity = 2
        };
        var currencyService = new Mock<ICurrencyService>();
        currencyService.Setup(x => x.ConvertFromPrimaryStoreCurrency(5, eur)).ReturnsAsync(10);
        var pricingService = new PricingService(_productService, _eventPublisher, currencyService.Object,
            tempDiscountApplicationService.Object, _shoppingCartSettings, _catalogSettings);

        //Act
        var adjustment =
            await pricingService.GetProductAttributeValuePriceAdjustment(value, new Customer(), _store, eur);

        //Assert - (30 + 10) for each of the 2 units
        Assert.AreEqual(80, adjustment);
    }

    [TestMethod]
    public async Task Can_get_shopping_cart_item_subTotal()
    {
        var product001 = new Product {
            Id = "242422",
            Name = "product name 01",
            Price = 55.11,
            EnteredPrice = false,
            Published = true
        };
        product001.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 55.11 });
        tempProductService.Setup(x => x.GetProductById("242422", false)).ReturnsAsync(product001);

        var customer001 = new Customer { Id = "98767" };
        tempWorkContext.Setup(x => x.WorkContext.CurrentCustomer).Returns(customer001);
        tempWorkContext.Setup(x => x.WorkContext.WorkingCurrency).Returns(_currency);
        var shoppingCartItem = new ShoppingCartItem {
            ProductId = product001.Id, //222
            Quantity = 2
        };

        customer001.ShoppingCartItems.Add(shoppingCartItem);

        tempDiscountServiceMock
            .Setup(x => x.GetActiveDiscountsByContext(DiscountType.AssignedToCategories, "1", _currency.CurrencyCode))
            .ReturnsAsync(new List<Discount>());
        tempDiscountServiceMock
            .Setup(x => x.GetActiveDiscountsByContext(DiscountType.AssignedToCollections, "1", _currency.CurrencyCode))
            .ReturnsAsync(new List<Discount>());
        tempDiscountServiceMock
            .Setup(x => x.GetActiveDiscountsByContext(DiscountType.AssignedToAllProducts, "1", _currency.CurrencyCode))
            .ReturnsAsync(new List<Discount>());
        var subtotal = (await _pricingService.GetSubTotal(shoppingCartItem, product001, customer001, _store, _currency))
            .subTotal;
        Assert.AreEqual(110.22, subtotal);
    }

    [TestMethod]
    [DataRow(0, 5 * (249 - 100))]
    [DataRow(null, 5 * (249 - 100))]
    [DataRow(2, 2 * (249 - 100) + 3 * 249)]
    public async Task GetSubTotal_DiscountedQuantityCap_OnlyAPositiveValueLimits(int? cap, double expected)
    {
        //0 is what the admin form stored for "no limit": it must not mean "discount no item at all"
        var product = new Product { Id = "aurora", Name = "Aurora", Price = 249, Published = true };
        product.ProductPrices.Add(new ProductPrice { CurrencyCode = "USD", Price = 249 });
        tempProductService.Setup(x => x.GetProductById("aurora", false)).ReturnsAsync(product);
        var customer = new Customer { Id = "c1" };
        tempWorkContext.Setup(x => x.WorkContext.CurrentCustomer).Returns(customer);
        tempWorkContext.Setup(x => x.WorkContext.WorkingCurrency).Returns(_currency);
        var item = new ShoppingCartItem { ProductId = product.Id, Quantity = 5 };
        customer.ShoppingCartItems.Add(item);
        tempDiscountApplicationService.Setup(x => x.GetDiscountAmount(It.IsAny<Product>(), It.IsAny<Customer>(),
                It.IsAny<Store>(), It.IsAny<Currency>(), It.IsAny<double>()))
            .ReturnsAsync((new List<ApplyDiscount> { new() { DiscountId = "d1", MaximumDiscountedQuantity = cap } }, 100));

        var (subTotal, _, _) = await _pricingService.GetSubTotal(item, product, customer, _store, _currency);

        Assert.AreEqual(expected, subTotal);
    }

    [TestMethod]
    public async Task Can_get_product_cost()
    {
        var product001 = new Product {
            Id = "242422",
            Name = "product name 01",
            Price = 55.11,
            EnteredPrice = false,
            Published = true,
            ProductCost = 20
        };

        var productCost = await _pricingService.GetProductCost(product001, new List<CustomAttribute>());

        Assert.AreEqual(20, productCost);
    }
}