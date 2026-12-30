using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Media;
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
    private readonly Mock<IDownloadService> _downloadServiceMock = new();
    private readonly Mock<IMediator> _mediatorMock = new();
    private readonly Mock<IProductService> _productServiceMock = new();
    private readonly Mock<IProductReviewService> _productReviewServiceMock = new();
    private readonly Mock<IStockQuantityService> _stockServiceMock = new();

    private readonly Product _product = new() {
        Id = "p1", Published = true, VisibleIndividually = true, AllowCustomerReviews = true,
        RelatedProducts = { new RelatedProduct { ProductId2 = "p2" } },
        ProductAttributeMappings = {
            new ProductAttributeMapping { Id = "a1", AttributeControlTypeId = AttributeControlType.FileUpload }
        }
    };

    private readonly ProductReview _productReview = new() { Id = "r1", ProductId = "p1", CustomerId = "c2" };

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

        _productServiceMock.Setup(x => x.GetProductById("p1", false)).ReturnsAsync(_product);
        _productReviewServiceMock.Setup(x => x.GetProductReviewById("r1")).ReturnsAsync(_productReview);
        var translationMock = new Mock<IRequestTranslationService>();
        translationMock.Setup(x => x.GetResource(It.IsAny<string>())).Returns("resource");
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(true);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(true);
        var catalogSettings = new CatalogSettings { EmailAFriendEnabled = true, AskQuestionOnProduct = true };
        var permissionService = new Mock<IPermissionService>().Object;
        _mediatorMock.AnswerStorefrontProduct(_productServiceMock.Object, contextAccessorMock.Object,
            _aclServiceMock.Object, permissionService, catalogSettings);

        _controller = new ProductController(
            _productServiceMock.Object,
            contextAccessorMock.Object,
            translationMock.Object,
            new Mock<IRecentlyViewedProductsService>().Object,
            permissionService,
            _mediatorMock.Object,
            catalogSettings,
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
    [DataRow("group")]
    [DataRow("store")]
    public async Task UploadFileProductAttribute_RestrictedProduct_AnswersLikeMissingAndStoresNothing(
        string restriction)
    {
        GivenRestriction(restriction);
        var file = new FormFile(new MemoryStream([1]), 0, 1, "file", "a.pdf");

        var result = await _controller.UploadFileProductAttribute("a1", "p1", file, _downloadServiceMock.Object);

        var value = (result as JsonResult)?.Value;
        Assert.IsNotNull(value);
        Assert.AreEqual(false, value.GetType().GetProperty("success")!.GetValue(value));
        Assert.IsNull(value.GetType().GetProperty("message"));
        _downloadServiceMock.Verify(x => x.InsertDownload(It.IsAny<Download>()), Times.Never);
    }

    [TestMethod]
    [DataRow("group")]
    [DataRow("store")]
    public async Task RelatedProducts_RestrictedProduct_ListsNone(string restriction)
    {
        GivenRestriction(restriction);

        await _controller.RelatedProducts("p1", null);

        _productServiceMock.Verify(
            x => x.GetProductsByIds(It.Is<string[]>(ids => ids.Length == 0), It.IsAny<CatalogAccess>()), Times.Once);
    }

    [TestMethod]
    [DataRow("group")]
    [DataRow("store")]
    public async Task SetProductReviewHelpfulness_RestrictedProduct_AnswersNotFoundAndRecordsNoVote(
        string restriction)
    {
        GivenRestriction(restriction);

        var result = await SetProductReviewHelpfulness();

        Assert.IsInstanceOfType<NotFoundResult>(result);
        _productReviewServiceMock.Verify(x => x.UpdateProductReview(It.IsAny<ProductReview>()), Times.Never);
    }

    private Task<IActionResult> SetProductReviewHelpfulness()
    {
        return _controller.SetProductReviewHelpfulness("r1", "p1", true, new Mock<ICustomerService>().Object,
            new Mock<IGroupService>().Object, _productReviewServiceMock.Object);
    }

    [TestMethod]
    public async Task UploadFileProductAttribute_VisibleProduct_ChecksTheFile()
    {
        var result = await _controller.UploadFileProductAttribute("a1", "p1", null!, _downloadServiceMock.Object);

        var value = (result as JsonResult)?.Value;
        Assert.IsNotNull(value);
        Assert.AreEqual("No file uploaded", value.GetType().GetProperty("message")!.GetValue(value));
    }

    [TestMethod]
    public async Task RelatedProducts_VisibleProduct_ListsItsRelatedProducts()
    {
        await _controller.RelatedProducts("p1", null);

        _productServiceMock.Verify(
            x => x.GetProductsByIds(It.Is<string[]>(ids => ids.SequenceEqual(new[] { "p2" })),
                It.IsAny<CatalogAccess>()), Times.Once);
    }

    [TestMethod]
    public async Task SetProductReviewHelpfulness_VisibleProduct_RecordsTheVote()
    {
        var result = await SetProductReviewHelpfulness();

        Assert.IsInstanceOfType<JsonResult>(result);
        _productReviewServiceMock.Verify(x => x.UpdateProductReview(_productReview), Times.AtLeastOnce);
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
