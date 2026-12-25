using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Media;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Controllers;
using Grand.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     The sample file of a product is given only where the product itself may be seen
/// </summary>
[TestClass]
public class DownloadControllerSampleTests
{
    private readonly Mock<IAclService> _aclServiceMock = new();
    private readonly DownloadController _controller;
    private readonly Mock<IMediator> _mediatorMock = new();

    public DownloadControllerSampleTests()
    {
        var product = new Product {
            Id = "p1", Published = true, HasSampleDownload = true, SampleDownloadId = "d1"
        };
        var productService = new Mock<IProductService>();
        productService.Setup(x => x.GetProductById("p1", false)).ReturnsAsync(product);
        var downloads = new Mock<IDownloadService>();
        downloads.Setup(x => x.GetDownloadById("d1")).ReturnsAsync(new Download {
            Id = "d1", DownloadBinary = [1, 2], ContentType = "application/pdf", Filename = "sample", Extension = ".pdf"
        });

        var work = new Mock<IWorkContext>();
        work.Setup(x => x.CurrentCustomer).Returns(new Customer { Id = "c1" });
        var store = new Mock<IStoreContext>();
        store.Setup(x => x.CurrentStore).Returns(new Domain.Stores.Store { Id = "s1" });
        var context = new Mock<IContextAccessor>();
        context.Setup(x => x.WorkContext).Returns(work.Object);
        context.Setup(x => x.StoreContext).Returns(store.Object);

        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(true);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(true);
        _mediatorMock.AnswerStorefrontProduct(productService.Object, context.Object, _aclServiceMock.Object,
            new Mock<IPermissionService>().Object, new CatalogSettings());

        _controller = new DownloadController(downloads.Object, productService.Object, new Mock<IOrderService>().Object,
            new Mock<IMerchandiseReturnService>().Object, context.Object,
            new Mock<IRequestTranslationService>().Object, new CustomerSettings(), new Mock<IGroupService>().Object,
            new Mock<IGuestOrderGrantService>().Object) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private Task<IActionResult> Sample()
    {
        return _controller.Sample("p1", _mediatorMock.Object);
    }

    [TestMethod]
    public async Task Sample_VisibleProduct_ReturnsTheFile()
    {
        Assert.IsInstanceOfType<FileContentResult>(await Sample());
    }

    [TestMethod]
    public async Task Sample_ProductLimitedToOtherCustomerGroups_AnswersNotFound()
    {
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(false);

        Assert.IsInstanceOfType<NotFoundResult>(await Sample());
    }

    [TestMethod]
    public async Task Sample_ProductLimitedToOtherStores_AnswersNotFound()
    {
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(false);

        Assert.IsInstanceOfType<NotFoundResult>(await Sample());
    }
}
