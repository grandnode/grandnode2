using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Seo;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Mapper;
using Grand.Mapping;
using Grand.Web.AdminShared.Mapper;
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
public class SettingControllerCaptchaKeysTests
{
    private const string StoreId = "storeId";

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
        _settingService.Setup(x => x.LoadSetting<CaptchaSettings>(It.IsAny<string>()))
            .ReturnsAsync(new CaptchaSettings());
        _settingService.Setup(x => x.LoadSetting<PdfSettings>(It.IsAny<string>()))
            .ReturnsAsync(new PdfSettings());
        _settingService.Setup(x => x.LoadSetting<MenuItemSettings>(It.IsAny<string>()))
            .ReturnsAsync(new MenuItemSettings());

        var workContextMock = new Mock<IWorkContext>();
        workContextMock.Setup(w => w.CurrentCustomer).Returns(new Customer { StaffStoreId = StoreId });
        var contextAccessorMock = new Mock<IContextAccessor>();
        contextAccessorMock.Setup(c => c.WorkContext).Returns(workContextMock.Object);

        var httpContext = new DefaultHttpContext();
        httpContext.Request.ContentType = "application/x-www-form-urlencoded";
        httpContext.Request.Form = new FormCollection(new Dictionary<string, StringValues>());

        _controller = new SettingController(_settingService.Object, new Mock<IPictureService>().Object,
            new Mock<IRequestTranslationService>().Object, new Mock<IMerchandiseReturnService>().Object,
            new Mock<ILanguageService>().Object, new Mock<ICacheBase>().Object, contextAccessorMock.Object,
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
        model.SecuritySettings.ReCaptchaPrivateKey = "private";

        await _controller.GeneralCommon(model);

        _settingService.Verify(x => x.SaveSetting(It.IsAny<CaptchaSettings>(), It.IsAny<string>()), Times.Never);
        _settingService.Verify(x => x.SaveSetting(It.IsAny<PdfSettings>(), StoreId), Times.Once);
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
            It.Is<CaptchaSettings>(s => s.Enabled && s.ReCaptchaPublicKey == "public"), StoreId), Times.Once);
    }
}
