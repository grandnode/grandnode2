using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Orders;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Mapper;
using Grand.Mapping;
using Grand.Web.Admin.Controllers;
using Grand.Web.AdminShared.Mapper;
using Grand.Web.AdminShared.Models.Settings;
using Grand.Web.Common.Helpers;
using Grand.Web.Common.Localization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Controllers;

[TestClass]
public class SettingControllerSalesTests
{
    private const string SuccessKey = "grand.notifications.Success";
    private const string ErrorKey = "grand.notifications.Error";

    private readonly SettingController _controller;
    private readonly Mock<ISettingService> _settingService;

    public SettingControllerSalesTests()
    {
        AutoMapperConfig.Init(new MapperConfiguration(cfg => {
            cfg.AddProfile<OrderSettingsProfile>();
            cfg.AddProfile<ShoppingCartSettingsProfile>();
            cfg.AddProfile<LoyaltyPointsSettingsProfile>();
        }));
        _settingService = new Mock<ISettingService>();
        _settingService.Setup(x => x.LoadSetting<OrderSettings>(It.IsAny<string>()))
            .ReturnsAsync(new OrderSettings());
        _settingService.Setup(x => x.LoadSetting<ShoppingCartSettings>(It.IsAny<string>()))
            .ReturnsAsync(new ShoppingCartSettings());
        _settingService.Setup(x => x.LoadSetting<LoyaltyPointsSettings>(It.IsAny<string>()))
            .ReturnsAsync(new LoyaltyPointsSettings());

        var translationService = new Mock<IRequestTranslationService>();
        translationService.Setup(x => x.GetResource(It.IsAny<string>())).Returns((string name) => name);

        var adminStoreService = new Mock<IAdminStoreService>();
        adminStoreService.Setup(x => x.GetActiveStore()).ReturnsAsync("store1");
        var services = new ServiceCollection().AddSingleton(adminStoreService.Object).BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services };
        httpContext.Request.ContentType = "application/x-www-form-urlencoded";
        httpContext.Request.Form = new FormCollection(new Dictionary<string, StringValues>());

        _controller = new SettingController(_settingService.Object, new Mock<IPictureService>().Object,
            translationService.Object, new Mock<IMerchandiseReturnService>().Object,
            new Mock<ILanguageService>().Object, new Mock<ICacheBase>().Object,
            new Mock<IEnumTranslationService>().Object) {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object),
            Url = new Mock<IUrlHelper>().Object
        };
    }

    [TestMethod]
    public async Task Sales_Post_RejectedData_ReportsTheErrorWithoutSuccess()
    {
        _controller.ModelState.AddModelError("OrderSettings.PaymentReminderDaysBefore", "out of range");

        await _controller.Sales(new SalesSettingsModel());

        _settingService.Verify(x => x.SaveSetting(It.IsAny<OrderSettings>(), It.IsAny<string>()), Times.Never);
        CollectionAssert.AreEqual(new[] { "out of range" }, (List<string>)_controller.TempData[ErrorKey]!);
        Assert.IsNull(_controller.TempData[SuccessKey]);
    }

    [TestMethod]
    public async Task Sales_Post_ValidData_SavesAndReportsSuccess()
    {
        await _controller.Sales(new SalesSettingsModel());

        _settingService.Verify(x => x.SaveSetting(It.IsAny<OrderSettings>(), "store1"), Times.Once);
        CollectionAssert.AreEqual(new[] { "Admin.Configuration.Updated" },
            (List<string>)_controller.TempData[SuccessKey]!);
    }
}
