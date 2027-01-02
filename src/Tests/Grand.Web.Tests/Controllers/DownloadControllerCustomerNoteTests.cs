using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Customers;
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
///     The file of a customer note is given only to its customer, and only when the note is shown to them
/// </summary>
[TestClass]
public class DownloadControllerCustomerNoteTests
{
    private readonly DownloadController _controller;
    private readonly Mock<ICustomerNoteService> _customerNoteService = new();
    private readonly CustomerNote _note = new() { Id = "n1", CustomerId = "c1", DownloadId = "d1", DisplayToCustomer = true };

    public DownloadControllerCustomerNoteTests()
    {
        _customerNoteService.Setup(x => x.GetCustomerNote("n1")).ReturnsAsync(_note);

        var downloads = new Mock<IDownloadService>();
        downloads.Setup(x => x.GetDownloadById("d1")).ReturnsAsync(new Download {
            Id = "d1", DownloadBinary = [1, 2], ContentType = "application/pdf", Filename = "note",
            Extension = ".pdf"
        });

        var work = new Mock<IWorkContext>();
        work.Setup(x => x.CurrentCustomer).Returns(new Customer { Id = "c1" });
        var context = new Mock<IContextAccessor>();
        context.Setup(x => x.WorkContext).Returns(work.Object);

        var groupService = new Mock<IGroupService>();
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
        return _controller.GetCustomerNoteFile("n1", _customerNoteService.Object);
    }

    [TestMethod]
    public async Task CustomerNoteFile_OwnNote_File()
    {
        var result = await Download();

        Assert.IsInstanceOfType<FileContentResult>(result);
    }

    [TestMethod]
    public async Task CustomerNoteFile_NoteNotShownToCustomer_NotFound()
    {
        _note.DisplayToCustomer = false;

        var result = await Download();

        Assert.IsInstanceOfType<NotFoundResult>(result);
    }

    [TestMethod]
    public async Task CustomerNoteFile_OtherCustomer_Challenge()
    {
        _note.CustomerId = "c2";

        var result = await Download();

        Assert.IsInstanceOfType<ChallengeResult>(result);
    }
}
