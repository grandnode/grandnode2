using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Infrastructure.Caching;
using Grand.Web.AdminShared.Models.Settings;
using Grand.Web.Common.Localization;
using Grand.Web.Store.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Primitives;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Store.Tests.Controllers;

[TestClass]
public class SettingControllerRejectedDataTests
{
    private const string SuccessKey = "grand.notifications.Success";
    private const string ErrorKey = "grand.notifications.Error";

    private readonly Mock<ISettingService> _settingService = new();
    private readonly Mock<IPictureService> _pictureService = new();
    private readonly Mock<ICacheBase> _cacheBase = new();
    private readonly SettingController _controller;

    public SettingControllerRejectedDataTests()
    {
        var workContext = new Mock<IWorkContext>();
        workContext.Setup(x => x.CurrentCustomer).Returns(new Customer { StaffStoreId = "storeId" });
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(x => x.WorkContext).Returns(workContext.Object);

        var httpContext = new DefaultHttpContext();
        httpContext.Request.ContentType = "application/x-www-form-urlencoded";
        httpContext.Request.Form = new FormCollection(new Dictionary<string, StringValues>());

        _controller = new SettingController(_settingService.Object, _pictureService.Object,
            new Mock<IRequestTranslationService>().Object, new Mock<IMerchandiseReturnService>().Object,
            new Mock<ILanguageService>().Object, _cacheBase.Object, contextAccessor.Object,
            new Mock<IEnumTranslationService>().Object) {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object),
            Url = new Mock<IUrlHelper>().Object
        };
    }

    [TestMethod]
    [DataRow("Content")]
    [DataRow("Catalog")]
    [DataRow("Media")]
    [DataRow("Customer")]
    [DataRow("GeneralCommon")]
    public async Task Post_RejectedData_SavesNothingAndReportsTheError(string action)
    {
        //what model binding leaves behind for an emptied number field
        _controller.ModelState.AddModelError("Field", "The value '' is invalid.");

        var result = action switch {
            "Content" => await _controller.Content(new ContentSettingsModel()),
            "Catalog" => await _controller.Catalog(new CatalogSettingsModel()),
            "Media" => await _controller.Media(new MediaSettingsModel()),
            "Customer" => await _controller.Customer(new CustomerSettingsModel()),
            "GeneralCommon" => await _controller.GeneralCommon(new GeneralCommonSettingsModel()),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };

        Assert.AreEqual(action, ((RedirectToActionResult)result).ActionName);
        Assert.IsEmpty(_settingService.Invocations);
        _pictureService.Verify(x => x.ClearThumbs(), Times.Never);
        _cacheBase.Verify(x => x.Clear(It.IsAny<bool>()), Times.Never);
        CollectionAssert.AreEqual(new[] { "The value '' is invalid." },
            (List<string>)_controller.TempData[ErrorKey]!);
        Assert.IsNull(_controller.TempData[SuccessKey]);
    }
}
