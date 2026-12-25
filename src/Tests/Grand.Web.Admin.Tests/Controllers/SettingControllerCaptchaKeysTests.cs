using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Domain.Directory;
using Grand.Domain.Security;
using Grand.Domain.Seo;
using Grand.Domain.Stores;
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
public class SettingControllerCaptchaKeysTests
{
    private SettingController _controller;
    private Mock<ISettingService> _settingService;

    public SettingControllerCaptchaKeysTests()
    {
        AutoMapperConfig.Init(new MapperConfiguration(cfg => {
            cfg.AddProfile<StoreInformationSettingsProfile>();
            cfg.AddProfile<CommonSettingsProfile>();
            cfg.AddProfile<SeoSettingsProfile>();
            cfg.AddProfile<CaptchaSettingsProfile>();
            cfg.AddProfile<PdfSettingsProfile>();
            cfg.AddProfile<MenuItemSettingsProfile>();
        }));
        _settingService = new Mock<ISettingService>();
        _settingService.Setup(x => x.LoadSetting<StoreInformationSettings>(It.IsAny<string>()))
            .ReturnsAsync(new StoreInformationSettings());
        _settingService.Setup(x => x.LoadSetting<DateTimeSettings>(It.IsAny<string>()))
            .ReturnsAsync(new DateTimeSettings());
        _settingService.Setup(x => x.LoadSetting<CommonSettings>(It.IsAny<string>()))
            .ReturnsAsync(new CommonSettings());
        _settingService.Setup(x => x.LoadSetting<SeoSettings>(It.IsAny<string>()))
            .ReturnsAsync(new SeoSettings());
        _settingService.Setup(x => x.LoadSetting<SecuritySettings>(It.IsAny<string>()))
            .ReturnsAsync(new SecuritySettings());
        _settingService.Setup(x => x.LoadSetting<CaptchaSettings>(It.IsAny<string>()))
            .ReturnsAsync(new CaptchaSettings());
        _settingService.Setup(x => x.LoadSetting<PdfSettings>(It.IsAny<string>()))
            .ReturnsAsync(new PdfSettings());
        _settingService.Setup(x => x.LoadSetting<MenuItemSettings>(It.IsAny<string>()))
            .ReturnsAsync(new MenuItemSettings());

        var adminStoreService = new Mock<IAdminStoreService>();
        adminStoreService.Setup(x => x.GetActiveStore()).ReturnsAsync("store1");
        var services = new ServiceCollection().AddSingleton(adminStoreService.Object).BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services };
        httpContext.Request.ContentType = "application/x-www-form-urlencoded";
        httpContext.Request.Form = new FormCollection(new Dictionary<string, StringValues>());

        _controller = new SettingController(_settingService.Object, new Mock<IPictureService>().Object,
            new Mock<IRequestTranslationService>().Object, new Mock<IMerchandiseReturnService>().Object,
            new Mock<ILanguageService>().Object, new Mock<ICacheBase>().Object,
            new Mock<IEnumTranslationService>().Object) {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object),
            Url = new Mock<IUrlHelper>().Object
        };
    }

    [TestMethod]
    public async Task GeneralCommon_Post_CaptchaEnabledWithoutKeys_DoesNotSaveCaptchaSettings()
    {
        var model = new GeneralCommonSettingsModel();
        model.SecuritySettings.CaptchaEnabled = true;
        model.SecuritySettings.ReCaptchaPublicKey = "public";

        await _controller.GeneralCommon(model);

        _settingService.Verify(x => x.SaveSetting(It.IsAny<CaptchaSettings>(), It.IsAny<string>()), Times.Never);
        _settingService.Verify(x => x.SaveSetting(It.IsAny<PdfSettings>(), It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task GeneralCommon_Post_CaptchaEnabledWithKeys_SavesCaptchaSettingsForTheStore()
    {
        var model = new GeneralCommonSettingsModel();
        model.SecuritySettings.CaptchaEnabled = true;
        model.SecuritySettings.ReCaptchaPublicKey = "public";
        model.SecuritySettings.ReCaptchaPrivateKey = "private";

        await _controller.GeneralCommon(model);

        _settingService.Verify(x => x.SaveSetting(
            It.Is<CaptchaSettings>(s => s.Enabled && s.ReCaptchaPrivateKey == "private"), "store1"),
            Times.Once);
    }
}
