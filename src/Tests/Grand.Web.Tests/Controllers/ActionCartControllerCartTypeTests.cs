using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Controllers;
using Grand.Web.Models.ShoppingCart;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     The cart type comes from the client. Only the types a customer fills are accepted: an auction item is added
///     by the task which ends the auction, never by a post
/// </summary>
[TestClass]
public class ActionCartControllerCartTypeTests
{
    private readonly ActionCartController _controller;
    private readonly ShoppingCartSettings _settings = new();
    private readonly Mock<IShoppingCartService> _shoppingCartServiceMock = new();

    public ActionCartControllerCartTypeTests()
    {
        var workContextMock = new Mock<IWorkContext>();
        workContextMock.Setup(x => x.CurrentCustomer).Returns(new Customer { Id = "c1" });
        workContextMock.Setup(x => x.WorkingLanguage).Returns(new Language { Id = "lang1" });
        var storeContextMock = new Mock<IStoreContext>();
        storeContextMock.Setup(x => x.CurrentStore).Returns(new Grand.Domain.Stores.Store { Id = "s1" });
        var contextAccessorMock = new Mock<IContextAccessor>();
        contextAccessorMock.Setup(x => x.WorkContext).Returns(workContextMock.Object);
        contextAccessorMock.Setup(x => x.StoreContext).Returns(storeContextMock.Object);

        var productServiceMock = new Mock<IProductService>();
        productServiceMock.Setup(x => x.GetProductById("p1", false))
            .ReturnsAsync(new Product { Id = "p1", Published = true, OrderMinimumQuantity = 1 });

        var shoppingCartValidatorMock = new Mock<IShoppingCartValidator>();
        shoppingCartValidatorMock
            .Setup(x => x.GetShoppingCartItemWarnings(It.IsAny<Customer>(), It.IsAny<ShoppingCartItem>(),
                It.IsAny<Product>(), It.IsAny<ShoppingCartValidatorOptions>(), It.IsAny<Language>()))
            .ReturnsAsync([]);
        _shoppingCartServiceMock
            .Setup(x => x.GetShoppingCart(It.IsAny<Customer>(), "s1", It.IsAny<ShoppingCartType[]>()))
            .ReturnsAsync([]);
        //a warning ends the action right after the service call, which is all these tests look at
        _shoppingCartServiceMock.SetReturnsDefault(
            Task.FromResult<(IList<string> warnings, ShoppingCartItem? shoppingCartItem)>((["warning"], null)));

        _controller = new ActionCartController(
            productServiceMock.Object,
            _shoppingCartServiceMock.Object,
            contextAccessorMock.Object,
            new Mock<IGroupService>().Object,
            new Mock<IRequestTranslationService>().Object,
            new Mock<ICurrencyService>().Object,
            shoppingCartValidatorMock.Object,
            new Mock<IMediator>().Object,
            _settings,
            new Mock<IProductReservationService>().Object) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
            Url = new Mock<IUrlHelper>().Object
        };
    }

    private int AddToCartCalls =>
        _shoppingCartServiceMock.Invocations.Count(x => x.Method.Name == nameof(IShoppingCartService.AddToCart));

    private Task AddFromCatalog(ShoppingCartType type) =>
        _controller.AddProductCatalog(new ProductCatalogCart {
            ProductId = "p1", ShoppingCartTypeId = type, Quantity = 1
        });

    private Task AddFromDetails(ShoppingCartType type) =>
        _controller.AddProductDetails(new ProductDetailsCart {
            ProductId = "p1", ShoppingCartTypeId = type, EnteredQuantity = 1
        });

    [TestMethod]
    [DataRow(ShoppingCartType.Auctions)]
    [DataRow(ShoppingCartType.OnHoldCart)]
    [DataRow((ShoppingCartType)99)]
    public async Task AddProductCatalog_TypeNotOpenToCustomers_AddsNothing(ShoppingCartType type)
    {
        await AddFromCatalog(type);

        Assert.AreEqual(0, AddToCartCalls);
    }

    [TestMethod]
    [DataRow(ShoppingCartType.Auctions)]
    [DataRow(ShoppingCartType.OnHoldCart)]
    [DataRow((ShoppingCartType)99)]
    public async Task AddProductDetails_TypeNotOpenToCustomers_AddsNothing(ShoppingCartType type)
    {
        await AddFromDetails(type);

        Assert.AreEqual(0, AddToCartCalls);
    }

    [TestMethod]
    [DataRow(ShoppingCartType.ShoppingCart, false)]
    [DataRow(ShoppingCartType.Wishlist, false)]
    [DataRow(ShoppingCartType.OnHoldCart, true)]
    public async Task TypeOpenToCustomers_ReachesTheCart(ShoppingCartType type, bool allowOnHoldCart)
    {
        _settings.AllowOnHoldCart = allowOnHoldCart;

        await AddFromCatalog(type);
        await AddFromDetails(type);

        Assert.AreEqual(2, AddToCartCalls);
    }
}
