using Grand.Business.Core.Interfaces.Catalog.Brands;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Localization;
using Grand.Domain.Media;
using Grand.Domain.Permissions;
using Grand.Domain.Tax;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Features.Handlers.Products;
using Grand.Web.Features.Models.Products;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using StoreEntity = Grand.Domain.Stores.Store;

namespace Grand.Web.Tests.Features.Handlers.Products;

[TestClass]
public class GetProductOverviewHandlerTests
{
    private readonly Currency _currency = new() { CurrencyCode = "EUR" };
    private readonly GetProductOverviewHandler _handler;
    private readonly Mock<IProductPriceHistoryService> _productPriceHistoryServiceMock = new();
    private readonly Mock<IPermissionService> _permissionServiceMock = new();

    public GetProductOverviewHandlerTests()
    {
        var workContext = new Mock<IWorkContext>();
        workContext.Setup(x => x.CurrentCustomer).Returns(new Customer());
        workContext.Setup(x => x.WorkingLanguage).Returns(new Language { Id = "lang" });
        workContext.Setup(x => x.WorkingCurrency).Returns(_currency);
        workContext.Setup(x => x.TaxDisplayType).Returns(TaxDisplayType.IncludingTax);
        var storeContext = new Mock<IStoreContext>();
        storeContext.Setup(x => x.CurrentStore).Returns(new StoreEntity { Id = "store" });
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(x => x.WorkContext).Returns(workContext.Object);
        contextAccessor.Setup(x => x.StoreContext).Returns(storeContext.Object);

        _permissionServiceMock.Setup(x => x.Authorize(It.IsAny<Permission>(), It.IsAny<Customer>()))
            .ReturnsAsync(true);

        //the final price is the base price; tax adds 20 %, the working currency is twice the primary one
        var pricingServiceMock = new Mock<IPricingService>();
        pricingServiceMock.Setup(x => x.GetFinalPrice(It.IsAny<Product>(), It.IsAny<Customer>(), It.IsAny<StoreEntity>(),
                It.IsAny<Currency>(), It.IsAny<double>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Product product, Customer _, StoreEntity _, Currency _, double _, bool _, int _) =>
                (product.Price, 0d, new List<ApplyDiscount>(), (TierPrice?)null));
        var taxServiceMock = new Mock<ITaxService>();
        taxServiceMock.Setup(x => x.GetProductPrice(It.IsAny<Product>(), It.IsAny<double>(), It.IsAny<bool>(),
                It.IsAny<Customer>(), It.IsAny<StoreEntity>()))
            .ReturnsAsync((Product _, double price, bool _, Customer _, StoreEntity _) => (price * 1.2, 20d));
        var currencyServiceMock = new Mock<ICurrencyService>();
        currencyServiceMock.Setup(x => x.ConvertFromPrimaryStoreCurrency(It.IsAny<double>(), It.IsAny<Currency>()))
            .ReturnsAsync((double amount, Currency _) => amount * 2);
        var priceFormatterMock = new Mock<IPriceFormatter>();
        priceFormatterMock.Setup(x => x.FormatPrice(It.IsAny<double>(), It.IsAny<Currency>()))
            .Returns((double price, Currency currency) => $"{price:0.00} {currency.CurrencyCode}");

        _handler = new GetProductOverviewHandler(_permissionServiceMock.Object, contextAccessor.Object,
            new Mock<IProductService>().Object, _productPriceHistoryServiceMock.Object,
            new Mock<IBrandService>().Object, pricingServiceMock.Object, taxServiceMock.Object,
            currencyServiceMock.Object, priceFormatterMock.Object, new Mock<IPictureService>().Object,
            new Mock<IDateTimeService>().Object, new Mock<IMediator>().Object, new Mock<LinkGenerator>().Object,
            new Mock<IHttpContextAccessor>().Object, new MediaSettings(), new CatalogSettings());
    }

    private async Task<Web.Models.Catalog.ProductOverviewModel.ProductPriceModel> PriceOf(Product product)
    {
        var result = await _handler.Handle(new GetProductOverview { Products = [product] }, CancellationToken.None);
        return result.Single().ProductPrice;
    }

    [TestMethod]
    public async Task Handle_OldPriceShown_ShowsTheLowestPriceTaxedAndConvertedAsTheOldPrice()
    {
        var product = new Product { Id = "p1", Price = 10, OldPrice = 15 };
        _productPriceHistoryServiceMock.Setup(x => x.GetLowestPrices(It.IsAny<IEnumerable<Product>>(), false))
            .ReturnsAsync(new Dictionary<string, double> { ["p1"] = 9 });

        var price = await PriceOf(product);

        Assert.AreEqual("36.00 EUR", price.OldPrice);
        Assert.AreEqual("21.60 EUR", price.LowestPrice30Days);
        Assert.AreEqual(21.6, price.LowestPrice30DaysValue!.Value, 0.0001);
    }

    [TestMethod]
    public async Task Handle_OwnPriceInTheCurrency_ShowsNoLowestPrice()
    {
        //the history is of the base price only, so it says nothing of a price set for the currency
        var product = new Product { Id = "p1", Price = 10, OldPrice = 15 };
        product.ProductPrices.Add(new ProductPrice { ProductId = "p1", CurrencyCode = "EUR", Price = 8 });
        _productPriceHistoryServiceMock.Setup(x => x.GetLowestPrices(It.IsAny<IEnumerable<Product>>(), false))
            .ReturnsAsync(new Dictionary<string, double> { ["p1"] = 9 });

        var price = await PriceOf(product);

        Assert.IsNotNull(price.OldPrice);
        Assert.IsNull(price.LowestPrice30Days);
        Assert.IsNull(price.LowestPrice30DaysValue);
    }

    [TestMethod]
    public async Task Handle_NoOldPrice_ShowsNoLowestPriceAndReadsNoHistory()
    {
        var product = new Product { Id = "p1", Price = 10 };
        _productPriceHistoryServiceMock.Setup(x => x.GetLowestPrices(It.IsAny<IEnumerable<Product>>(), false))
            .ReturnsAsync(new Dictionary<string, double>());

        var price = await PriceOf(product);

        Assert.IsNull(price.OldPrice);
        Assert.IsNull(price.LowestPrice30Days);
        _productPriceHistoryServiceMock.Verify(x => x.GetLowestPrices(
            It.Is<IEnumerable<Product>>(products => products.Any()), false), Times.Never);
    }

    [TestMethod]
    public async Task Handle_OldPriceEqualToThePrice_ShowsNoLowestPrice()
    {
        //no reduction is shown when the old price is what the product costs anyway
        var product = new Product { Id = "p1", Price = 10, OldPrice = 10 };
        _productPriceHistoryServiceMock.Setup(x => x.GetLowestPrices(It.IsAny<IEnumerable<Product>>(), false))
            .ReturnsAsync(new Dictionary<string, double> { ["p1"] = 9 });

        var price = await PriceOf(product);

        Assert.IsNull(price.OldPrice);
        Assert.IsNull(price.LowestPrice30Days);
    }

    [TestMethod]
    public async Task Handle_PricesHidden_ShowsNoLowestPriceAndReadsNoHistory()
    {
        _permissionServiceMock.Setup(x => x.Authorize(StandardPermission.DisplayPrices, It.IsAny<Customer>()))
            .ReturnsAsync(false);
        var product = new Product { Id = "p1", Price = 10, OldPrice = 15 };

        var price = await PriceOf(product);

        Assert.IsNull(price.LowestPrice30Days);
        _productPriceHistoryServiceMock.Verify(x => x.GetLowestPrices(It.IsAny<IEnumerable<Product>>(), false),
            Times.Never);
    }

    [TestMethod]
    public async Task Handle_SeveralProducts_ReadsTheHistoryOnceForThoseWithAnOldPrice()
    {
        IEnumerable<Product>? asked = null;
        _productPriceHistoryServiceMock.Setup(x => x.GetLowestPrices(It.IsAny<IEnumerable<Product>>(), false))
            .Callback((IEnumerable<Product> products, bool _) => asked = products.ToList())
            .ReturnsAsync(new Dictionary<string, double> { ["p1"] = 9 });

        await _handler.Handle(new GetProductOverview {
            Products = [
                new Product { Id = "p1", Price = 10, OldPrice = 15 }, new Product { Id = "p2", Price = 10 },
                new Product { Id = "p3", Price = 20, OldPrice = 25 }
            ]
        }, CancellationToken.None);

        _productPriceHistoryServiceMock.Verify(x => x.GetLowestPrices(It.IsAny<IEnumerable<Product>>(), false),
            Times.Once);
        CollectionAssert.AreEqual(new[] { "p1", "p3" }, asked!.Select(x => x.Id).ToArray());
    }
}
