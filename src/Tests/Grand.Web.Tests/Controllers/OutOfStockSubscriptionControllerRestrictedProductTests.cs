using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Controllers;
using Grand.Web.Models.Catalog;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     A customer subscribes to the stock of a product it may see only
/// </summary>
[TestClass]
public class OutOfStockSubscriptionControllerRestrictedProductTests
{
    private readonly Mock<IAclService> _aclServiceMock = new();
    private readonly OutOfStockSubscriptionController _controller;
    private readonly Mock<IOutOfStockSubscriptionService> _subscriptionServiceMock = new();

    public OutOfStockSubscriptionControllerRestrictedProductTests()
    {
        var customer = new Customer { Id = "c1" };
        var product = new Product {
            Id = "p1", Published = true, ManageInventoryMethodId = ManageInventoryMethod.ManageStock,
            BackorderModeId = BackorderMode.NoBackorders, AllowOutOfStockSubscriptions = true
        };
        var productService = new Mock<IProductService>();
        productService.Setup(x => x.GetProductById("p1", false)).ReturnsAsync(product);

        var work = new Mock<IWorkContext>();
        work.Setup(x => x.CurrentCustomer).Returns(customer);
        var store = new Mock<IStoreContext>();
        store.Setup(x => x.CurrentStore).Returns(new Domain.Stores.Store { Id = "s1" });
        var context = new Mock<IContextAccessor>();
        context.Setup(x => x.WorkContext).Returns(work.Object);
        context.Setup(x => x.StoreContext).Returns(store.Object);
        var groups = new Mock<IGroupService>();
        groups.Setup(x => x.IsRegistered(customer)).ReturnsAsync(true);

        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(true);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(true);
        var mediatorMock = new Mock<IMediator>();
        mediatorMock.AnswerStorefrontProduct(productService.Object, context.Object, _aclServiceMock.Object,
            new Mock<IPermissionService>().Object, new CatalogSettings());

        _controller = new OutOfStockSubscriptionController(productService.Object, context.Object, groups.Object,
            new Mock<IRequestTranslationService>().Object, _subscriptionServiceMock.Object,
            new Mock<IProductAttributeFormatter>().Object, new Mock<IStockQuantityService>().Object,
            mediatorMock.Object, new CustomerSettings(), new ShoppingCartSettings()) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private Task<IActionResult> SubscribePopup()
    {
        return _controller.SubscribePopup(new ProductModel { ProductId = "p1" });
    }

    private Task<IActionResult> SubscribeButton()
    {
        return _controller.SubscribeButton("p1", null);
    }

    [TestMethod]
    public async Task SubscribeButton_VisibleProduct_LooksUpTheSubscription()
    {
        Assert.IsInstanceOfType<ContentResult>(await SubscribeButton());
        _subscriptionServiceMock.Verify(x => x.FindSubscription("c1", "p1", null, "s1", It.IsAny<string>()),
            Times.Once);
    }

    [TestMethod]
    public async Task SubscribeButton_ProductLimitedToOtherCustomerGroups_AnswersNotFound()
    {
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(false);

        Assert.IsInstanceOfType<NotFoundResult>(await SubscribeButton());
        _subscriptionServiceMock.Verify(
            x => x.FindSubscription(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IList<CustomAttribute>?>(),
                It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task SubscribeButton_ProductLimitedToOtherStores_AnswersNotFound()
    {
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(false);

        Assert.IsInstanceOfType<NotFoundResult>(await SubscribeButton());
    }

    [TestMethod]
    public async Task SubscribePopup_VisibleProduct_Subscribes()
    {
        Assert.IsInstanceOfType<JsonResult>(await SubscribePopup());
        _subscriptionServiceMock.Verify(x => x.InsertSubscription(It.IsAny<OutOfStockSubscription>()), Times.Once);
    }

    [TestMethod]
    public async Task SubscribePopup_ProductLimitedToOtherCustomerGroups_AnswersNotFound()
    {
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(false);

        Assert.IsInstanceOfType<NotFoundResult>(await SubscribePopup());
        _subscriptionServiceMock.Verify(x => x.InsertSubscription(It.IsAny<OutOfStockSubscription>()), Times.Never);
    }

    [TestMethod]
    public async Task SubscribePopup_ProductLimitedToOtherStores_AnswersNotFound()
    {
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(false);

        Assert.IsInstanceOfType<NotFoundResult>(await SubscribePopup());
        _subscriptionServiceMock.Verify(x => x.InsertSubscription(It.IsAny<OutOfStockSubscription>()), Times.Never);
    }
}
