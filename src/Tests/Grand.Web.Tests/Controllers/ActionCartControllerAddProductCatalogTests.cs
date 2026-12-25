using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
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
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     Adding from a product list checks the cart line's total quantity, and the checked item stands for that line,
///     so the inventory check does not count the line twice
/// </summary>
[TestClass]
public class ActionCartControllerAddProductCatalogTests
{
    private readonly ActionCartController _controller;
    private readonly IList<ShoppingCartItem> _cart = [];
    private readonly Customer _customer = new() { Id = "c1" };
    private readonly Product _product = new() { Id = "p1", Published = true, OrderMinimumQuantity = 1 };
    private ShoppingCartItem? _checkedItem;

    public ActionCartControllerAddProductCatalogTests()
    {
        var store = new Grand.Domain.Stores.Store { Id = "s1" };
        var workContextMock = new Mock<IWorkContext>();
        workContextMock.Setup(x => x.CurrentCustomer).Returns(_customer);
        workContextMock.Setup(x => x.WorkingLanguage).Returns(new Language { Id = "lang1" });
        var storeContextMock = new Mock<IStoreContext>();
        storeContextMock.Setup(x => x.CurrentStore).Returns(store);
        var contextAccessorMock = new Mock<IContextAccessor>();
        contextAccessorMock.Setup(x => x.WorkContext).Returns(workContextMock.Object);
        contextAccessorMock.Setup(x => x.StoreContext).Returns(storeContextMock.Object);

        var productServiceMock = new Mock<IProductService>();
        productServiceMock.Setup(x => x.GetProductById("p1", false)).ReturnsAsync(_product);

        var shoppingCartServiceMock = new Mock<IShoppingCartService>();
        shoppingCartServiceMock
            .Setup(x => x.GetShoppingCart(_customer, "s1", It.IsAny<ShoppingCartType[]>()))
            .ReturnsAsync(_cart);
        shoppingCartServiceMock
            .Setup(x => x.FindShoppingCartItem(_cart, ShoppingCartType.ShoppingCart, "p1", It.IsAny<string?>(),
                It.IsAny<IList<CustomAttribute>?>(), It.IsAny<double?>(), It.IsAny<DateTime?>(),
                It.IsAny<DateTime?>()))
            .ReturnsAsync(() => _cart.FirstOrDefault());

        //a warning ends the action right after the check, so the test reads what was checked
        var shoppingCartValidatorMock = new Mock<IShoppingCartValidator>();
        shoppingCartValidatorMock
            .Setup(x => x.GetShoppingCartItemWarnings(_customer, It.IsAny<ShoppingCartItem>(), _product,
                It.IsAny<ShoppingCartValidatorOptions>(), It.IsAny<Language>()))
            .Callback((Customer _, ShoppingCartItem item, Product _, ShoppingCartValidatorOptions _, Language _) =>
                _checkedItem = item)
            .ReturnsAsync(["warning"]);

        var url = new Mock<IUrlHelper>();
        url.Setup(x => x.RouteUrl(It.IsAny<UrlRouteContext>())).Returns("/p1");

        _controller = new ActionCartController(
            productServiceMock.Object,
            shoppingCartServiceMock.Object,
            contextAccessorMock.Object,
            new Mock<IGroupService>().Object,
            new Mock<IRequestTranslationService>().Object,
            new Mock<ICurrencyService>().Object,
            shoppingCartValidatorMock.Object,
            new Mock<IMediator>().Object,
            new ShoppingCartSettings(),
            new Mock<IProductReservationService>().Object) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
            Url = url.Object
        };
    }

    private Task AddProductCatalog(int quantity)
    {
        return _controller.AddProductCatalog(new ProductCatalogCart {
            ProductId = "p1", ShoppingCartTypeId = ShoppingCartType.ShoppingCart, Quantity = quantity
        });
    }

    [TestMethod]
    public async Task ProductAlreadyInTheCart_ChecksTheLineWithItsTotalQuantity()
    {
        _cart.Add(new ShoppingCartItem {
            Id = "line1", ProductId = "p1", Quantity = 5, ShoppingCartTypeId = ShoppingCartType.ShoppingCart
        });

        await AddProductCatalog(1);

        Assert.IsNotNull(_checkedItem);
        Assert.AreEqual("line1", _checkedItem.Id);
        Assert.AreEqual("p1", _checkedItem.ProductId);
        Assert.AreEqual(6, _checkedItem.Quantity);
    }

    [TestMethod]
    public async Task ProductNotInTheCart_ChecksANewItemOfTheProduct()
    {
        await AddProductCatalog(2);

        Assert.IsNotNull(_checkedItem);
        Assert.AreEqual("p1", _checkedItem.ProductId);
        Assert.AreEqual(2, _checkedItem.Quantity);
        Assert.IsFalse(string.IsNullOrEmpty(_checkedItem.Id));
    }
}
