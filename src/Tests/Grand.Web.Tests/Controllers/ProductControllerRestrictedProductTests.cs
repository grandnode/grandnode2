using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Commands.Models.Products;
using Grand.Web.Common.Localization;
using Grand.Web.Common.RequestCustomerResolvers;
using Grand.Web.Controllers;
using Grand.Web.Features.Models.Products;
using Grand.Web.Models.Catalog;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     The endpoints that take a product's id answer a product limited to another customer group or store the way
///     they answer a missing one, and tell nothing of it
/// </summary>
[TestClass]
public class ProductControllerRestrictedProductTests
{
    private readonly Mock<IAclService> _aclServiceMock = new();
    private readonly ProductController _controller;
    private readonly Mock<IMediator> _mediatorMock = new();
    private readonly Mock<IStockQuantityService> _stockServiceMock = new();

    private readonly Product _product = new() {
        Id = "p1", Published = true, VisibleIndividually = true, AllowCustomerReviews = true
    };

    public ProductControllerRestrictedProductTests()
    {
        var customer = new Customer { Id = "c1" };
        var workContextMock = new Mock<IWorkContext>();
        workContextMock.Setup(x => x.CurrentCustomer).Returns(customer);
        workContextMock.Setup(x => x.WorkingLanguage).Returns(new Language { Id = "l1" });
        var storeContextMock = new Mock<IStoreContext>();
        storeContextMock.Setup(x => x.CurrentStore).Returns(new Domain.Stores.Store { Id = "s1" });
        var contextAccessorMock = new Mock<IContextAccessor>();
        contextAccessorMock.Setup(x => x.WorkContext).Returns(workContextMock.Object);
        contextAccessorMock.Setup(x => x.StoreContext).Returns(storeContextMock.Object);

        var productServiceMock = new Mock<IProductService>();
        productServiceMock.Setup(x => x.GetProductById("p1", false)).ReturnsAsync(_product);
        var translationMock = new Mock<IRequestTranslationService>();
        translationMock.Setup(x => x.GetResource(It.IsAny<string>())).Returns("resource");
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(true);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(true);

        _controller = new ProductController(
            productServiceMock.Object,
            contextAccessorMock.Object,
            translationMock.Object,
            new Mock<IRecentlyViewedProductsService>().Object,
            _aclServiceMock.Object,
            new Mock<IPermissionService>().Object,
            _mediatorMock.Object,
            new CatalogSettings { EmailAFriendEnabled = true, AskQuestionOnProduct = true },
            new CaptchaSettings(),
            new Mock<IGuestCustomerPersistence>().Object,
            new Mock<ILogger<ProductController>>().Object) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private void GivenRestriction(string restriction)
    {
        if (restriction == "group")
            _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(false);
        else
            _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(false);
    }

    [TestMethod]
    [DataRow("group")]
    [DataRow("store")]
    public async Task ProductDetails_AttributeChange_RestrictedProduct_AnswersLikeMissingAndPricesNothing(
        string restriction)
    {
        GivenRestriction(restriction);

        var result = await _controller.ProductDetails_AttributeChange(new ProductModel { ProductId = "p1" });

        var json = result.Result as JsonResult;
        Assert.IsNotNull(json);
        Assert.AreEqual("", json.Value);
        _mediatorMock.Verify(
            x => x.Send(It.IsAny<GetProductDetailsAttributeChange>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    [DataRow("group")]
    [DataRow("store")]
    public async Task ProductDetails_WarehouseChange_RestrictedProduct_AnswersLikeMissingAndReadsNoStock(
        string restriction)
    {
        GivenRestriction(restriction);

        var result = await _controller.ProductDetails_WarehouseChange(new ProductModel { ProductId = "p1" },
            _stockServiceMock.Object);

        var json = result as JsonResult;
        Assert.IsNotNull(json);
        Assert.AreEqual("", json.Value);
        _stockServiceMock.Verify(
            x => x.GetStockStatus(It.IsAny<Product>(), It.IsAny<string?>(), It.IsAny<IList<CustomAttribute>>()),
            Times.Never);
    }

    [TestMethod]
    [DataRow("group")]
    [DataRow("store")]
    public async Task ProductEmailAFriend_RestrictedProduct_SendsNothing(string restriction)
    {
        GivenRestriction(restriction);

        var result = await _controller.ProductEmailAFriend(new ProductEmailAFriendModel { ProductId = "p1" });

        Assert.AreEqual("", (result as ContentResult)?.Content);
        _mediatorMock.Verify(
            x => x.Send(It.IsAny<SendProductEmailAFriendMessageCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    [DataRow("group")]
    [DataRow("store")]
    public async Task AskQuestionOnProduct_RestrictedProduct_SendsNothing(string restriction)
    {
        GivenRestriction(restriction);

        var result = await _controller.AskQuestionOnProduct(new ProductAskQuestionSimpleModel { Id = "p1" });

        var value = (result as JsonResult)?.Value;
        Assert.IsNotNull(value);
        Assert.AreEqual("Product not found", value.GetType().GetProperty("message")!.GetValue(value));
        _mediatorMock.Verify(
            x => x.Send(It.IsAny<SendProductAskQuestionMessageCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    [DataRow("group")]
    [DataRow("store")]
    public async Task ProductReviews_RestrictedProduct_AddsNoReview(string restriction)
    {
        GivenRestriction(restriction);

        var result = await _controller.ProductReviews(new ProductReviewsModel { ProductId = "p1" });

        Assert.AreEqual("", (result as ContentResult)?.Content);
        _mediatorMock.Verify(x => x.Send(It.IsAny<InsertProductReviewCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ProductEmailAFriend_VisibleProduct_Sends()
    {
        var result = await _controller.ProductEmailAFriend(new ProductEmailAFriendModel { ProductId = "p1" });

        Assert.IsInstanceOfType<JsonResult>(result);
        _mediatorMock.Verify(
            x => x.Send(It.IsAny<SendProductEmailAFriendMessageCommand>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task ProductDetails_AttributeChange_VisibleProduct_ReturnsPrice()
    {
        _mediatorMock.Setup(x => x.Send(It.IsAny<GetProductDetailsAttributeChange>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductDetailsAttributeChangeModel());

        var result = await _controller.ProductDetails_AttributeChange(new ProductModel { ProductId = "p1" });

        Assert.AreNotEqual("", (result.Result as JsonResult)?.Value);
    }
}
