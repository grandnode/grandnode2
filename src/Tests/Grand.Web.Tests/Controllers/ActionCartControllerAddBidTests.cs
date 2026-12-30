using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Controllers;
using Grand.Web.Features.Models.ShoppingCart;
using Grand.Web.Models.ShoppingCart;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     A bid is typed in the customer's working currency and kept in the primary store currency
/// </summary>
[TestClass]
public class ActionCartControllerAddBidTests
{
    private readonly Mock<IAuctionService> _auctionServiceMock = new();
    private readonly ActionCartController _controller;
    private readonly Customer _customer = new() { Id = "c1" };
    private readonly Language _language = new() { Id = "en" };

    private readonly Product _product = new() {
        Id = "p1", ProductTypeId = ProductType.Auction, StartPrice = 10,
        AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(1)
    };

    private readonly Grand.Domain.Stores.Store _store = new() { Id = "s1" };
    private readonly Mock<IShoppingCartValidator> _validatorMock = new();

    public ActionCartControllerAddBidTests()
    {
        var workingCurrency = new Currency { Id = "eur", CurrencyCode = "EUR", Rate = 4 };
        var workContextMock = new Mock<IWorkContext>();
        workContextMock.Setup(x => x.CurrentCustomer).Returns(_customer);
        workContextMock.Setup(x => x.WorkingCurrency).Returns(workingCurrency);
        workContextMock.Setup(x => x.WorkingLanguage).Returns(_language);
        var storeContextMock = new Mock<IStoreContext>();
        storeContextMock.Setup(x => x.CurrentStore).Returns(_store);
        var contextAccessorMock = new Mock<IContextAccessor>();
        contextAccessorMock.Setup(x => x.WorkContext).Returns(workContextMock.Object);
        contextAccessorMock.Setup(x => x.StoreContext).Returns(storeContextMock.Object);

        var productServiceMock = new Mock<IProductService>();
        productServiceMock.Setup(x => x.GetProductById("p1", false)).ReturnsAsync(_product);
        var groupServiceMock = new Mock<IGroupService>();
        groupServiceMock.Setup(x => x.IsRegistered(_customer)).ReturnsAsync(true);
        var currencyServiceMock = new Mock<ICurrencyService>();
        currencyServiceMock.Setup(x => x.ConvertToPrimaryStoreCurrency(100, workingCurrency)).ReturnsAsync(25);
        _validatorMock.Setup(x => x.GetStandardWarnings(It.IsAny<Customer>(), It.IsAny<Product>(),
            It.IsAny<ShoppingCartItem>(), It.IsAny<Language>())).ReturnsAsync(new List<string>());
        _validatorMock.Setup(x => x.GetAuctionProductWarning(It.IsAny<double>(), It.IsAny<Product>(),
            It.IsAny<Customer>(), It.IsAny<Language>())).ReturnsAsync(new List<string>());
        var mediatorMock = new Mock<IMediator>();
        mediatorMock.Setup(x => x.Send(It.IsAny<GetAddToCart>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AddToCartModel());

        _controller = new ActionCartController(
            productServiceMock.Object,
            new Mock<IShoppingCartService>().Object,
            contextAccessorMock.Object,
            groupServiceMock.Object,
            new Mock<IRequestTranslationService>().Object,
            currencyServiceMock.Object,
            _validatorMock.Object,
            mediatorMock.Object,
            new ShoppingCartSettings(),
            new Mock<IProductReservationService>().Object) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    [TestMethod]
    public async Task AddBid_ConvertsTheBidToThePrimaryStoreCurrency()
    {
        //Act
        await _controller.AddBid(new AddBidModel { ProductId = "p1", HighestBidValue = "100" },
            _auctionServiceMock.Object);

        //Assert
        _validatorMock.Verify(x => x.GetAuctionProductWarning(25, _product, _customer, _language), Times.Once);
        _auctionServiceMock.Verify(x => x.NewBid(_customer, _product, _store, _language, It.IsAny<string?>(), 25),
            Times.Once);
    }
}
