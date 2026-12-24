using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Seo;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Vendors;
using Grand.Infrastructure;
using Grand.Infrastructure.Mapper;
using Grand.Mapping;
using Grand.Web.Common.Localization;
using Grand.Web.Vendor.Controllers;
using Grand.Web.Vendor.Mapper;
using Grand.Web.Vendor.Models.Vendor;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Moq;
using System.Linq.Expressions;

namespace Grand.Web.Vendor.Tests.Controllers;

[TestClass]
public class VendorInfoControllerTests
{
    private const string VendorId = "vendor-1";

    private readonly Mock<IVendorService> _vendorService = new();
    private readonly Mock<ISeNameService> _seNameService = new();
    private readonly VendorInfoController _controller;

    public VendorInfoControllerTests()
    {
        AutoMapperConfig.Init(new MapperConfiguration(cfg =>
        {
            cfg.AddProfile<VendorProfile>();
            cfg.AddProfile<AddressProfile>();
        }));

        var vendor = new Domain.Vendors.Vendor { Id = VendorId, Name = "Vendor", SeName = "vendor" };
        _vendorService.Setup(x => x.GetVendorById(VendorId)).ReturnsAsync(vendor);
        _seNameService.Setup(x => x.TranslationSeNameProperties(It.IsAny<IList<VendorLocalizedModel>>(),
                It.IsAny<Domain.Vendors.Vendor>(), It.IsAny<Expression<Func<VendorLocalizedModel, string?>>>()))
            .ReturnsAsync(new List<TranslationEntity>());

        var workContext = new Mock<IWorkContext>();
        workContext.Setup(x => x.CurrentVendor).Returns(vendor);
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(x => x.WorkContext).Returns(workContext.Object);
        var translationService = new Mock<IRequestTranslationService>();
        translationService.Setup(x => x.GetResource(It.IsAny<string>())).Returns("msg");

        var httpContext = new DefaultHttpContext();
        _controller = new VendorInfoController(translationService.Object, _vendorService.Object,
            Mock.Of<ILanguageService>(), contextAccessor.Object, Mock.Of<ICountryService>(),
            new VendorSettings { AllowVendorsToEditInfo = true }, _seNameService.Object) {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>())
        };
    }

    [TestMethod]
    [DataRow("Posted Name")]
    [DataRow("")]
    [DataRow(null)]
    public async Task Edit_SavesTheValidatedSeName(string? postedSeName)
    {
        _seNameService.Setup(x => x.ValidateSeName(It.IsAny<Domain.Vendors.Vendor>(), postedSeName, "Vendor", true))
            .ReturnsAsync("validated-name");

        //the entity is mutable, so the value is read at the moment of each call
        string? updated = null, saved = null;
        _vendorService.Setup(x => x.UpdateVendor(It.IsAny<Domain.Vendors.Vendor>()))
            .Callback<Domain.Vendors.Vendor>(v => updated = v.SeName).Returns(Task.CompletedTask);
        _seNameService.Setup(x => x.SaveSeName(It.IsAny<Domain.Vendors.Vendor>()))
            .Callback<Domain.Vendors.Vendor>(v => saved = v.SeName).Returns(Task.CompletedTask);

        var result = await _controller.Edit(new VendorModel { Id = VendorId, Name = "Vendor", SeName = postedSeName });

        Assert.IsInstanceOfType<RedirectToActionResult>(result);
        Assert.AreEqual("validated-name", updated);
        Assert.AreEqual("validated-name", saved);
    }
}
