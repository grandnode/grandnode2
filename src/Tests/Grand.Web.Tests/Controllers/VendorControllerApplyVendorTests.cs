using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Seo;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Vendors;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Common.Security.Captcha;
using Grand.Web.Controllers;
using Grand.Web.Models.Vendors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     A customer tied to a vendor submits the application form again: the form says so, and no vendor, slug or
///     e-mail is created
/// </summary>
[TestClass]
public class VendorControllerApplyVendorTests
{
    private readonly Customer _customer = new() { Id = "c1", VendorId = "v1" };
    private readonly VendorController _controller;
    private readonly Mock<ICustomerService> _customers = new();
    private readonly Mock<IVendorMessageProviderService> _messages = new();
    private readonly Mock<ISlugService> _slugs = new();
    private readonly Mock<ISeNameService> _seNames = new();
    private readonly Mock<IVendorService> _vendors = new();

    public VendorControllerApplyVendorTests()
    {
        var work = new Mock<IWorkContext>();
        work.Setup(x => x.CurrentCustomer).Returns(_customer);
        var context = new Mock<IContextAccessor>();
        context.Setup(x => x.WorkContext).Returns(work.Object);
        var translation = new Mock<IRequestTranslationService>();
        translation.Setup(x => x.GetResource("Vendors.ApplyAccount.AlreadyApplied")).Returns("already");

        _controller = new VendorController(context.Object, translation.Object, _customers.Object, _messages.Object,
            _vendors.Object, _slugs.Object, new Mock<IPictureService>().Object, new Mock<ICountryService>().Object,
            new Mock<IMediator>().Object, new LanguageSettings(),
            new VendorSettings { AllowCustomersToApplyForVendorAccount = true }, new CaptchaSettings(),
            new CommonSettings()) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    [TestMethod]
    public async Task ApplyVendorSubmit_CustomerHasVendor_AlreadyAppliedAndNothingCreated()
    {
        var result = await _controller.ApplyVendorSubmit(
            new ApplyVendorModel { Name = "Shop", Email = "shop@example.com" }, _seNames.Object);

        var model = (ApplyVendorModel)((ViewResult)result).Model!;
        Assert.IsTrue(model.DisableFormInput);
        Assert.AreEqual("already", model.Result);
        //no vendor, slug or SEO name, no customer update, no e-mail
        _vendors.VerifyNoOtherCalls();
        _slugs.VerifyNoOtherCalls();
        _seNames.VerifyNoOtherCalls();
        _customers.VerifyNoOtherCalls();
        _messages.VerifyNoOtherCalls();
        Assert.AreEqual("v1", _customer.VendorId);
    }
}
