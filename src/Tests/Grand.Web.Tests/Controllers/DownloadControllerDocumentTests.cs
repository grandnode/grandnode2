using Grand.Business.Common.Services.Security;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Marketing.Documents;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Customers;
using Grand.Domain.Documents;
using Grand.Domain.Media;
using Grand.Domain.Orders;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Web.Common.Localization;
using Grand.Web.Common.Security.Authentication;
using Grand.Web.Controllers;
using Grand.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     The file of a document is given only to the customer it belongs to, in a store and to customer groups the
///     document is not limited away from
/// </summary>
[TestClass]
public class DownloadControllerDocumentTests
{
    private readonly Customer _customer = new() { Id = "c1", Groups = { "registered" } };
    private DownloadController _controller;
    private Document _document;
    private Mock<IDocumentService> _documentService;
    private bool _registered = true;

    public DownloadControllerDocumentTests()
    {
        _document = new Document
            { Id = "doc1", Name = "invoice", Number = "1", CustomerId = "c1", Published = true, DownloadId = "d1" };
        _documentService = new Mock<IDocumentService>();
        _documentService.Setup(x => x.GetById("doc1")).ReturnsAsync(() => _document);

        var downloads = new Mock<IDownloadService>();
        downloads.Setup(x => x.GetDownloadById("d1")).ReturnsAsync(new Download {
            Id = "d1", DownloadBinary = [1, 2], ContentType = "application/pdf", Filename = "invoice",
            Extension = ".pdf"
        });

        var work = new Mock<IWorkContext>();
        work.Setup(x => x.CurrentCustomer).Returns(_customer);
        var store = new Mock<IStoreContext>();
        store.Setup(x => x.CurrentStore).Returns(new Domain.Stores.Store { Id = "s1" });
        var context = new Mock<IContextAccessor>();
        context.Setup(x => x.WorkContext).Returns(work.Object);
        context.Setup(x => x.StoreContext).Returns(store.Object);

        var groupService = new Mock<IGroupService>();
        groupService.Setup(x => x.IsRegistered(_customer)).ReturnsAsync(() => _registered);
        _controller = new DownloadController(downloads.Object, new Mock<IProductService>().Object,
            new Mock<IOrderService>().Object, new Mock<IMerchandiseReturnService>().Object, context.Object,
            new Mock<IRequestTranslationService>().Object, new CustomerSettings(), groupService.Object,
            new GuestOrderGrantService(new Mock<IHttpContextAccessor>().Object, new EphemeralDataProtectionProvider(),
                new CookieOptionsFactory(new SecurityConfig(), new HttpContextAccessor()), new OrderSettings(),
                new Mock<ICustomerService>().Object, groupService.Object)) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private Task<IActionResult> Download()
    {
        return _controller.GetDocumentFile("doc1", _documentService.Object,
            new AclService(new AccessControlConfig()));
    }

    [TestMethod]
    public async Task DocumentFile_OwnDocument_File()
    {
        var result = await Download();

        Assert.IsInstanceOfType<FileContentResult>(result);
    }

    [TestMethod]
    public async Task DocumentFile_OtherCustomer_NotFound()
    {
        _document.CustomerId = "c2";

        var result = await Download();

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task DocumentFile_Guest_Challenge()
    {
        _registered = false;

        var result = await Download();

        Assert.IsInstanceOfType<ChallengeResult>(result);
    }

    [TestMethod]
    public async Task DocumentFile_Unpublished_NotFound()
    {
        _document.Published = false;

        var result = await Download();

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task DocumentFile_LimitedToOtherStore_NotFound()
    {
        _document.LimitedToStores = true;
        _document.Stores = ["s2"];

        var result = await Download();

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task DocumentFile_LimitedToOtherCustomerGroup_NotFound()
    {
        _document.LimitedToGroups = true;
        _document.CustomerGroups = ["vip"];

        var result = await Download();

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task DocumentFile_LimitedToCustomerGroupAndStoreOfTheCustomer_File()
    {
        _document.LimitedToGroups = true;
        _document.CustomerGroups = ["registered"];
        _document.LimitedToStores = true;
        _document.Stores = ["s1"];

        var result = await Download();

        Assert.IsInstanceOfType<FileContentResult>(result);
    }
}
