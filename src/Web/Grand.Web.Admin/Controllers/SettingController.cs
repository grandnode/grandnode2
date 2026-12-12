using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Admin;
using Grand.Domain.Blogs;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Documents;
using Grand.Domain.Knowledgebase;
using Grand.Domain.Localization;
using Grand.Domain.Media;
using Grand.Domain.News;
using Grand.Domain.Orders;
using Grand.Domain.Permissions;
using Grand.Domain.PushNotifications;
using Grand.Domain.Security;
using Grand.Domain.Seo;
using Grand.Domain.Stores;
using Grand.Domain.Vendors;
using Grand.Infrastructure.Caching;
using Grand.SharedKernel.Extensions;
using Grand.Web.AdminShared.Extensions;
using Grand.Web.AdminShared.Extensions.Mapping;
using Grand.Web.AdminShared.Extensions.Mapping.Settings;
using Grand.Web.AdminShared.Models.Settings;
using Grand.Web.Common.DataSource;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Localization;
using Grand.Web.Common.Security.Authorization;
using Grand.Web.Common.Security.Captcha;
using Grand.Web.Common.Themes;
using Grand.Mediator;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.Text.Json;
using OperatingSystem = Grand.Infrastructure.OperatingSystem;

namespace Grand.Web.Admin.Controllers;

[PermissionAuthorize(PermissionSystemName.Settings)]
public class SettingController(
    ISettingService settingService,
    IPictureService pictureService,
    IRequestTranslationService translationService,
    IMerchandiseReturnService merchandiseReturnService,
    ILanguageService languageService,
    ICacheBase cacheBase,
    IEnumTranslationService enumTranslationService)
    : BaseAdminController
{
    #region Utilities

    protected async Task ClearCache()
    {
        await cacheBase.Clear();
    }

    public async Task<IActionResult> Content()
    {
        //load settings for a chosen store scope
        var storeScope = await GetActiveStore();
        var blogSettings = await settingService.LoadSetting<BlogSettings>(storeScope);
        var newsSettings = await settingService.LoadSetting<NewsSettings>(storeScope);
        var knowledgebaseSettings = await settingService.LoadSetting<KnowledgebaseSettings>(storeScope);
        var model = new ContentSettingsModel {
            BlogSettings = blogSettings.ToModel(),
            NewsSettings = newsSettings.ToModel(),
            KnowledgebaseSettings = knowledgebaseSettings.ToModel(),
            ActiveStore = storeScope
        };

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Content(ContentSettingsModel model)
    {
        var storeScope = await GetActiveStore();
        //blog
        var blogSettings = await settingService.LoadSetting<BlogSettings>(storeScope);
        blogSettings = model.BlogSettings.ToEntity(blogSettings);
        await settingService.SaveSetting(blogSettings, storeScope);

        //news
        var newsSettings = await settingService.LoadSetting<NewsSettings>(storeScope);
        newsSettings = model.NewsSettings.ToEntity(newsSettings);
        await settingService.SaveSetting(newsSettings, storeScope);

        //knowledgebase
        var knowledgeBaseSettings = await settingService.LoadSetting<KnowledgebaseSettings>(storeScope);
        knowledgeBaseSettings = model.KnowledgebaseSettings.ToEntity(knowledgeBaseSettings);
        await settingService.SaveSetting(knowledgeBaseSettings, storeScope);

        //selected tab
        await SaveSelectedTabIndex();

        //now clear cache
        await ClearCache();

        Success(translationService.GetResource("Admin.Configuration.Updated"));
        return RedirectToAction("Content");
    }

    public async Task<IActionResult> Vendor()
    {
        //load settings for a chosen store scope
        var storeScope = await GetActiveStore();
        var vendorSettings = await settingService.LoadSetting<VendorSettings>(storeScope);
        var model = vendorSettings.ToModel();

        model.ActiveStore = storeScope;

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Vendor(VendorSettingsModel model)
    {
        //load settings for a chosen store scope
        var storeScope = await GetActiveStore();
        var vendorSettings = await settingService.LoadSetting<VendorSettings>(storeScope);
        vendorSettings = model.ToEntity(vendorSettings);

        await settingService.SaveSetting(vendorSettings, storeScope);

        //now clear cache
        await ClearCache();

        Success(translationService.GetResource("Admin.Configuration.Updated"));
        return RedirectToAction("Vendor");
    }

    public async Task<IActionResult> Catalog()
    {
        //load settings for a chosen store scope
        var storeScope = await GetActiveStore();
        var catalogSettings = await settingService.LoadSetting<CatalogSettings>(storeScope);
        var model = catalogSettings.ToModel();
        model.ActiveStore = storeScope;

        //system-wide, whatever store scope the page shows
        var inventorySettings = await settingService.LoadSetting<InventorySettings>();
        model.Inventory = new CatalogSettingsModel.InventorySettingsModel {
            StockChangesOnlyThroughDocuments = inventorySettings.StockChangesOnlyThroughDocuments,
            ReceiptNumberPrefix = inventorySettings.ReceiptNumberPrefix,
            TransferNumberPrefix = inventorySettings.TransferNumberPrefix,
            AdjustmentNumberPrefix = inventorySettings.AdjustmentNumberPrefix,
            StockCountNumberPrefix = inventorySettings.StockCountNumberPrefix,
            ReturnReceiptNumberPrefix = inventorySettings.ReturnReceiptNumberPrefix,
            AssignmentNumberPrefix = inventorySettings.AssignmentNumberPrefix,
            ExpiryWarningDays = inventorySettings.ExpiryWarningDays
        };
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Catalog(CatalogSettingsModel model)
    {
        //load settings for a chosen store scope
        var storeScope = await GetActiveStore();
        var catalogSettings = await settingService.LoadSetting<CatalogSettings>(storeScope);
        catalogSettings = model.ToEntity(catalogSettings);

        await settingService.SaveSetting(catalogSettings, storeScope);

        //system-wide, whatever store scope the page shows: a store-scoped row would never be read
        var inventorySettings = await settingService.LoadSetting<InventorySettings>();
        inventorySettings.StockChangesOnlyThroughDocuments = model.Inventory.StockChangesOnlyThroughDocuments;
        inventorySettings.ReceiptNumberPrefix = model.Inventory.ReceiptNumberPrefix ?? "";
        inventorySettings.TransferNumberPrefix = model.Inventory.TransferNumberPrefix ?? "";
        inventorySettings.AdjustmentNumberPrefix = model.Inventory.AdjustmentNumberPrefix ?? "";
        inventorySettings.StockCountNumberPrefix = model.Inventory.StockCountNumberPrefix ?? "";
        inventorySettings.ReturnReceiptNumberPrefix = model.Inventory.ReturnReceiptNumberPrefix ?? "";
        inventorySettings.AssignmentNumberPrefix = model.Inventory.AssignmentNumberPrefix ?? "";
        inventorySettings.ExpiryWarningDays = Math.Max(0, model.Inventory.ExpiryWarningDays);
        await settingService.SaveSetting(inventorySettings, "");

        //now clear cache
        await ClearCache();

        Success(translationService.GetResource("Admin.Configuration.Updated"));

        //selected tab
        await SaveSelectedTabIndex();

        return RedirectToAction("Catalog");
    }

    #region Sort options

    [HttpPost]
    public async Task<IActionResult> SortOptionsList(DataSourceRequest command)
    {
        var storeScope = await GetActiveStore();
        var catalogSettings = await settingService.LoadSetting<CatalogSettings>(storeScope);
        var model = new List<SortOptionModel>();
        foreach (int option in Enum.GetValues(typeof(ProductSortingEnum)))
            model.Add(new SortOptionModel {
                Id = option,
                Name = enumTranslationService.GetTranslationEnum((ProductSortingEnum)option),
                IsActive = !catalogSettings.ProductSortingEnumDisabled.Contains(option),
                DisplayOrder = catalogSettings.ProductSortingEnumDisplayOrder.TryGetValue(option, out var value)
                    ? value
                    : option
            });
        var gridModel = new DataSourceResult {
            Data = model.OrderBy(option => option.DisplayOrder),
            Total = model.Count
        };
        return Json(gridModel);
    }

    [HttpPost]
    public async Task<IActionResult> SortOptionUpdate(SortOptionModel model)
    {
        var storeScope = await GetActiveStore();
        var catalogSettings = await settingService.LoadSetting<CatalogSettings>(storeScope);

        catalogSettings.ProductSortingEnumDisplayOrder[model.Id] = model.DisplayOrder;
        switch (model.IsActive)
        {
            case true when catalogSettings.ProductSortingEnumDisabled.Contains(model.Id):
                catalogSettings.ProductSortingEnumDisabled.Remove(model.Id);
                break;
            case false when !catalogSettings.ProductSortingEnumDisabled.Contains(model.Id):
                catalogSettings.ProductSortingEnumDisabled.Add(model.Id);
                break;
        }

        await settingService.SaveSetting(catalogSettings, storeScope);

        await ClearCache();

        return new JsonResult("");
    }

    #endregion

    public async Task<IActionResult> Sales([FromServices] IOrderStatusService orderStatusService, [FromServices] ICurrencyService currencyService)
    {
        //load settings for a chosen store scope
        var storeScope = await GetActiveStore();
        var loyaltyPointsSettings = await settingService.LoadSetting<LoyaltyPointsSettings>(storeScope);
        var orderSettings = await settingService.LoadSetting<OrderSettings>(storeScope);
        var shoppingCartSettings = await settingService.LoadSetting<ShoppingCartSettings>(storeScope);

        var model = new SalesSettingsModel {
            LoyaltyPointsSettings = loyaltyPointsSettings.ToModel(),
            OrderSettings = orderSettings.ToModel(),
            ShoppingCartSettings = shoppingCartSettings.ToModel(),
            ActiveStore = storeScope
        };

        var currencySettings = await settingService.LoadSetting<CurrencySettings>();
        var currency = await currencyService.GetCurrencyById(currencySettings.PrimaryStoreCurrencyId);

        //loyal
        model.LoyaltyPointsSettings.PrimaryStoreCurrencyCode = currency?.CurrencyCode;
        //order statuses
        var status = await orderStatusService.GetAll();
        model.LoyaltyPointsSettings.PointsForPurchases_Awarded_OrderStatuses = status
            .Select(x => new SelectListItem { Value = x.StatusId.ToString(), Text = x.Name }).ToList();

        //orders
        model.OrderSettings.PrimaryStoreCurrencyCode = currency?.CurrencyCode;

        //gift voucher activation
        model.OrderSettings.GiftVouchers_Activated_OrderStatuses = status
            .Select(x => new SelectListItem { Value = x.StatusId.ToString(), Text = x.Name }).ToList();
        model.OrderSettings.GiftVouchers_Activated_OrderStatuses.Insert(0,
            new SelectListItem { Text = "---", Value = "0" });

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Sales(SalesSettingsModel model)
    {
        var storeScope = await GetActiveStore();

        if (ModelState.IsValid)
        {
            var loyaltyPointsSettings = await settingService.LoadSetting<LoyaltyPointsSettings>(storeScope);
            loyaltyPointsSettings = model.LoyaltyPointsSettings.ToEntity(loyaltyPointsSettings);
            await settingService.SaveSetting(loyaltyPointsSettings, storeScope);

            var shoppingCartSettings = await settingService.LoadSetting<ShoppingCartSettings>(storeScope);
            shoppingCartSettings = model.ShoppingCartSettings.ToEntity(shoppingCartSettings);
            await settingService.SaveSetting(shoppingCartSettings, storeScope);

            var orderSettings = await settingService.LoadSetting<OrderSettings>(storeScope);
            orderSettings = model.OrderSettings.ToEntity(orderSettings);

            await settingService.SaveSetting(orderSettings, storeScope);

            //now clear cache
            await ClearCache();
        }
        else
        {
            //If we got this far, something failed, redisplay form
            foreach (var modelState in ModelState.Values)
                foreach (var error in modelState.Errors)
                    Error(error.ErrorMessage);
        }

        //selected tab
        await SaveSelectedTabIndex();

        //now clear cache
        await ClearCache();

        Success(translationService.GetResource("Admin.Configuration.Updated"));
        return RedirectToAction("Sales");
    }

    #region Merchandise return reasons

    public async Task<IActionResult> MerchandiseReturnReasonList()
    {
        //select second tab
        const int customerFormFieldIndex = 1;
        await SaveSelectedTabIndex(customerFormFieldIndex);
        return RedirectToAction("Sales", "Setting");
    }

    [HttpPost]
    public async Task<IActionResult> MerchandiseReturnReasonList(DataSourceRequest command)
    {
        var storeId = await GetActiveStore();
        var reasons = await merchandiseReturnService.GetAllMerchandiseReturnReasons(storeId);
        var gridModel = new DataSourceResult {
            Data = reasons.Select(x => x.ToModel()),
            Total = reasons.Count
        };
        return Json(gridModel);
    }

    //create
    public async Task<IActionResult> MerchandiseReturnReasonCreate()
    {
        var storeId = await GetActiveStore();
        var model = new MerchandiseReturnReasonModel {
            Stores = !string.IsNullOrEmpty(storeId) ? [storeId] : []
        };
        //locales
        await AddLocales(languageService, model.Locales);
        return View(model);
    }

    [HttpPost]
    [ArgumentNameFilter(KeyName = "save-continue", Argument = "continueEditing")]
    public async Task<IActionResult> MerchandiseReturnReasonCreate(MerchandiseReturnReasonModel model,
        bool continueEditing)
    {
        if (ModelState.IsValid)
        {
            var rrr = model.ToEntity();
            await merchandiseReturnService.InsertMerchandiseReturnReason(rrr);

            Success(translationService.GetResource("Admin.Settings.Order.MerchandiseReturnReasons.Added"));
            return continueEditing
                ? RedirectToAction("MerchandiseReturnReasonEdit", new { id = rrr.Id })
                : RedirectToAction("MerchandiseReturnReasonList");
        }

        //If we got this far, something failed, redisplay form
        return View(model);
    }

    //edit
    public async Task<IActionResult> MerchandiseReturnReasonEdit(string id)
    {
        var rrr = await merchandiseReturnService.GetMerchandiseReturnReasonById(id);
        if (rrr == null)
            //No reason found with the specified id
            return RedirectToAction("MerchandiseReturnReasonList");

        var model = rrr.ToModel();
        //locales
        await AddLocales(languageService, model.Locales, (locale, languageId) =>
        {
            locale.Name = rrr.GetTranslation(x => x.Name, languageId, false);
        });
        return View(model);
    }

    [HttpPost]
    [ArgumentNameFilter(KeyName = "save-continue", Argument = "continueEditing")]
    public async Task<IActionResult> MerchandiseReturnReasonEdit(MerchandiseReturnReasonModel model,
        bool continueEditing)
    {
        var rrr = await merchandiseReturnService.GetMerchandiseReturnReasonById(model.Id);
        if (rrr == null)
            //No reason found with the specified id
            return RedirectToAction("MerchandiseReturnReasonList");

        if (ModelState.IsValid)
        {
            rrr = model.ToEntity(rrr);
            await merchandiseReturnService.UpdateMerchandiseReturnReason(rrr);

            Success(translationService.GetResource("Admin.Settings.Order.MerchandiseReturnReasons.Updated"));
            if (continueEditing)
            {
                //selected tab
                await SaveSelectedTabIndex();

                return RedirectToAction("MerchandiseReturnReasonEdit", new { id = rrr.Id });
            }

            return RedirectToAction("MerchandiseReturnReasonList");
        }

        //If we got this far, something failed, redisplay form
        return View(model);
    }

    //delete
    [HttpPost]
    public async Task<IActionResult> MerchandiseReturnReasonDelete(string id)
    {
        var rrr = await merchandiseReturnService.GetMerchandiseReturnReasonById(id)
            ?? throw new ArgumentException("No merchandise return reason found with the specified id");
        await merchandiseReturnService.DeleteMerchandiseReturnReason(rrr);

        Success(translationService.GetResource("Admin.Settings.Order.MerchandiseReturnReasons.Deleted"));
        return RedirectToAction("MerchandiseReturnReasonList");
    }

    #endregion

    #region Merchandise return actions

    public async Task<IActionResult> MerchandiseReturnActionList()
    {
        //select second tab
        const int customerFormFieldIndex = 1;
        await SaveSelectedTabIndex(customerFormFieldIndex);
        return RedirectToAction("Sales", "Setting");
    }

    [HttpPost]
    public async Task<IActionResult> MerchandiseReturnActionList(DataSourceRequest command)
    {
        var storeId = await GetActiveStore();
        var actions = await merchandiseReturnService.GetAllMerchandiseReturnActions(storeId);
        var gridModel = new DataSourceResult {
            Data = actions.Select(x => x.ToModel()),
            Total = actions.Count
        };
        return Json(gridModel);
    }

    //create
    public async Task<IActionResult> MerchandiseReturnActionCreate()
    {
        var storeId = await GetActiveStore();
        var model = new MerchandiseReturnActionModel {
            Stores = !string.IsNullOrEmpty(storeId) ? [storeId] : []
        };
        //locales
        await AddLocales(languageService, model.Locales);
        return View(model);
    }

    [HttpPost]
    [ArgumentNameFilter(KeyName = "save-continue", Argument = "continueEditing")]
    public async Task<IActionResult> MerchandiseReturnActionCreate(MerchandiseReturnActionModel model,
        bool continueEditing)
    {
        if (ModelState.IsValid)
        {
            var rra = model.ToEntity();
            await merchandiseReturnService.InsertMerchandiseReturnAction(rra);

            //now clear cache
            await ClearCache();

            Success(translationService.GetResource("Admin.Settings.Order.MerchandiseReturnActions.Added"));
            return continueEditing
                ? RedirectToAction("MerchandiseReturnActionEdit", new { id = rra.Id })
                : RedirectToAction("MerchandiseReturnActionList");
        }

        //If we got this far, something failed, redisplay form
        return View(model);
    }

    //edit
    public async Task<IActionResult> MerchandiseReturnActionEdit(string id)
    {
        var rra = await merchandiseReturnService.GetMerchandiseReturnActionById(id);
        if (rra == null)
            //No action found with the specified id
            return RedirectToAction("MerchandiseReturnActionList");

        var model = rra.ToModel();
        //locales
        await AddLocales(languageService, model.Locales, (locale, languageId) =>
        {
            locale.Name = rra.GetTranslation(x => x.Name, languageId, false);
        });
        return View(model);
    }

    [HttpPost]
    [ArgumentNameFilter(KeyName = "save-continue", Argument = "continueEditing")]
    public async Task<IActionResult> MerchandiseReturnActionEdit(MerchandiseReturnActionModel model,
        bool continueEditing)
    {
        var rra = await merchandiseReturnService.GetMerchandiseReturnActionById(model.Id);
        if (rra == null)
            //No action found with the specified id
            return RedirectToAction("MerchandiseReturnActionList");

        if (ModelState.IsValid)
        {
            rra = model.ToEntity(rra);
            await merchandiseReturnService.UpdateMerchandiseReturnAction(rra);

            Success(translationService.GetResource("Admin.Settings.Order.MerchandiseReturnActions.Updated"));
            if (continueEditing)
            {
                //selected tab
                await SaveSelectedTabIndex();

                return RedirectToAction("MerchandiseReturnActionEdit", new { id = rra.Id });
            }

            return RedirectToAction("MerchandiseReturnActionList");
        }

        //If we got this far, something failed, redisplay form
        return View(model);
    }

    //delete
    [HttpPost]
    public async Task<IActionResult> MerchandiseReturnActionDelete(string id)
    {
        var rra = await merchandiseReturnService.GetMerchandiseReturnActionById(id)
            ?? throw new ArgumentException("No merchandise return action found with the specified id");
        await merchandiseReturnService.DeleteMerchandiseReturnAction(rra);

        Success(translationService.GetResource("Admin.Settings.Order.MerchandiseReturnActions.Deleted"));
        return RedirectToAction("MerchandiseReturnActionList");
    }

    #endregion

    public async Task<IActionResult> Media()
    {
        //load settings for a chosen store scope
        var storeScope = await GetActiveStore();
        var mediaSettings = await settingService.LoadSetting<MediaSettings>(storeScope);
        var model = mediaSettings.ToModel();
        model.ActiveStore = storeScope;

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Media(MediaSettingsModel model)
    {
        //load settings for a chosen store scope
        var storeScope = await GetActiveStore();

        var mediaSettings = await settingService.LoadSetting<MediaSettings>(storeScope);
        mediaSettings = model.ToEntity(mediaSettings);

        await settingService.SaveSetting(mediaSettings, storeScope);

        //now clear cache
        await ClearCache();

        //clear old Thumbs
        await pictureService.ClearThumbs();
        Success(translationService.GetResource("Admin.Configuration.Updated"));
        return RedirectToAction("Media");
    }

    public async Task<IActionResult> Customer()
    {
        var storeScope = await GetActiveStore();
        var customerSettings = await settingService.LoadSetting<CustomerSettings>(storeScope);
        var addressSettings = await settingService.LoadSetting<AddressSettings>(storeScope);

        //merge settings
        var model = new CustomerSettingsModel {
            CustomerSettings = customerSettings.ToModel(),
            AddressSettings = addressSettings.ToModel()
        };

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Customer(CustomerSettingsModel model)
    {
        var storeScope = await GetActiveStore();
        var customerSettings = await settingService.LoadSetting<CustomerSettings>(storeScope);
        var addressSettings = await settingService.LoadSetting<AddressSettings>(storeScope);

        customerSettings = model.CustomerSettings.ToEntity(customerSettings);
        await settingService.SaveSetting(customerSettings, storeScope);

        addressSettings = model.AddressSettings.ToEntity(addressSettings);
        await settingService.SaveSetting(addressSettings, storeScope);

        //now clear cache
        await ClearCache();

        Success(translationService.GetResource("Admin.Configuration.Updated"));

        //selected tab
        await SaveSelectedTabIndex();

        return RedirectToAction("Customer");
    }

    public async Task<IActionResult> GeneralCommon([FromServices] IEnumerable<IThemeView> themes, [FromServices] IDateTimeService dateTimeService)
    {
        var model = new GeneralCommonSettingsModel();
        var storeScope = await GetActiveStore();
        model.ActiveStore = storeScope;
        //datettime settings
        var dateTimeSettings = await settingService.LoadSetting<DateTimeSettings>(storeScope);
        model.DateTimeSettings.AvailableTimeZones = dateTimeService.GetStoreTimeZoneOptions(
            dateTimeSettings.DefaultStoreTimeZoneId,
            translationService.GetResource("Admin.Settings.GeneralCommon.DefaultStoreTimeZone.Server"));
        model.DateTimeSettings.DefaultStoreTimeZoneId =
            model.DateTimeSettings.AvailableTimeZones.First(x => x.Selected).Value;

        //store information
        var storeInformationSettings = await settingService.LoadSetting<StoreInformationSettings>(storeScope);
        model.StoreInformationSettings = storeInformationSettings.ToModel();

        model.StoreInformationSettings.AvailableStoreThemes =
            themes.Where(x => x.AreaName == "").Select(x =>
                new GeneralCommonSettingsModel.StoreInformationSettingsModel.ThemeConfigurationModel {
                    ThemeName = x.ThemeName,
                    ThemeTitle = x.ThemeInfo.Title,
                    PreviewImageUrl = x.ThemeInfo.PreviewImageUrl,
                    PreviewText = x.ThemeInfo.PreviewText,
                    SupportRtl = x.ThemeInfo.SupportRtl,
                    Selected = x.ThemeName == storeInformationSettings.DefaultStoreTheme
                }).ToList();

        //common
        var commonSettings = await settingService.LoadSetting<CommonSettings>(storeScope);
        model.CommonSettings = commonSettings.ToModel();

        //seo settings
        var seoSettings = await settingService.LoadSetting<SeoSettings>(storeScope);
        model.SeoSettings = seoSettings.ToModel();

        //security settings
        var securitySettings = await settingService.LoadSetting<SecuritySettings>(storeScope);
        //captcha settings
        var captchaSettings = await settingService.LoadSetting<CaptchaSettings>(storeScope);
        model.SecuritySettings = captchaSettings.ToModel();

        if (securitySettings.AdminAreaAllowedIpAddresses != null)
            for (var i = 0; i < securitySettings.AdminAreaAllowedIpAddresses.Count; i++)
            {
                model.SecuritySettings.AdminAreaAllowedIpAddresses += securitySettings.AdminAreaAllowedIpAddresses[i];
                if (i != securitySettings.AdminAreaAllowedIpAddresses.Count - 1)
                    model.SecuritySettings.AdminAreaAllowedIpAddresses += ",";
            }

        model.SecuritySettings.AvailableReCaptchaVersions = enumTranslationService.ToSelectList(GoogleReCaptchaVersion.V2, false).ToList();

        //PDF settings
        var pdfSettings = await settingService.LoadSetting<PdfSettings>(storeScope);
        model.PdfSettings = pdfSettings.ToModel();

        //display menu settings
        var displayMenuItemSettings = await settingService.LoadSetting<MenuItemSettings>(storeScope);
        model.DisplayMenuSettings = displayMenuItemSettings.ToModel();

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> GeneralCommon(GeneralCommonSettingsModel model)
    {
        //load settings for a chosen store scope
        var storeScope = await GetActiveStore();

        //store information settings
        var storeInformationSettings = await settingService.LoadSetting<StoreInformationSettings>(storeScope);
        storeInformationSettings = model.StoreInformationSettings.ToEntity(storeInformationSettings);
        await settingService.SaveSetting(storeInformationSettings, storeScope);

        //datetime settings
        var dateTimeSettings = await settingService.LoadSetting<DateTimeSettings>(storeScope);
        dateTimeSettings.DefaultStoreTimeZoneId = model.DateTimeSettings.DefaultStoreTimeZoneId;
        await settingService.SaveSetting(dateTimeSettings, storeScope);

        //common settings
        var commonSettings = await settingService.LoadSetting<CommonSettings>(storeScope);
        commonSettings = model.CommonSettings.ToEntity(commonSettings);
        await settingService.SaveSetting(commonSettings, storeScope);

        //seo settings
        var seoSettings = await settingService.LoadSetting<SeoSettings>(storeScope);
        seoSettings = model.SeoSettings.ToEntity(seoSettings);
        await settingService.SaveSetting(seoSettings, storeScope);

        //security settings
        var securitySettings = await settingService.LoadSetting<SecuritySettings>(storeScope);

        var allowedIpAddresses = (model.SecuritySettings.AdminAreaAllowedIpAddresses ?? "")
            .Split([','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        //a list without the address the admin saves from would shut them out of the admin panel at once: keep the old one
        var currentIp = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (allowedIpAddresses.Count > 0 && !allowedIpAddresses.Contains(currentIp, StringComparer.OrdinalIgnoreCase))
            Error(string.Format(translationService.GetResource("Admin.Settings.GeneralCommon.AdminAreaAllowedIpAddresses.WithoutOwn"), currentIp));
        else
            securitySettings.AdminAreaAllowedIpAddresses = allowedIpAddresses;

        await settingService.SaveSetting(securitySettings);

        //captcha settings
        var captchaSettings = await settingService.LoadSetting<CaptchaSettings>(storeScope);
        captchaSettings = model.SecuritySettings.ToEntity(captchaSettings);
        if (captchaSettings.Enabled &&
            (string.IsNullOrWhiteSpace(captchaSettings.ReCaptchaPublicKey) ||
             string.IsNullOrWhiteSpace(captchaSettings.ReCaptchaPrivateKey)))
            //a captcha without its keys would reject every form it protects, the login included: keep the old one
            Error("Captcha is enabled but the appropriate keys are not entered");
        else
            await settingService.SaveSetting(captchaSettings, storeScope);

        //PDF settings
        var pdfSettings = await settingService.LoadSetting<PdfSettings>(storeScope);
        pdfSettings = model.PdfSettings.ToEntity(pdfSettings);
        await settingService.SaveSetting(pdfSettings, storeScope);

        //menu item settings
        var displayMenuItemSettings = await settingService.LoadSetting<MenuItemSettings>(storeScope);
        displayMenuItemSettings = model.DisplayMenuSettings.ToEntity(displayMenuItemSettings);
        await settingService.SaveSetting(displayMenuItemSettings, storeScope);

        //now clear cache
        await ClearCache();

        Success(translationService.GetResource("Admin.Configuration.Updated"));

        //selected tab
        await SaveSelectedTabIndex();

        return RedirectToAction("GeneralCommon");
    }

    public async Task<IActionResult> PushNotifications()
    {
        var storeScope = await GetActiveStore();
        var settings = await settingService.LoadSetting<PushNotificationsSettings>(storeScope);
        var model = settings.ToModel();

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> PushNotifications(PushNotificationsSettingsModel model,
        [FromServices] IMediaFileStore mediaFileStore)
    {
        var storeScope = await GetActiveStore();
        var settings = await settingService.LoadSetting<PushNotificationsSettings>(storeScope);
        settings = model.ToEntity(settings);

        await settingService.SaveSetting(settings);

        //now clear cache
        await ClearCache();

        //save to file
        await SavePushNotificationsToFile(model);

        Success(translationService.GetResource("Admin.Configuration.Updated"));
        return await PushNotifications();

        async Task SavePushNotificationsToFile(PushNotificationsSettingsModel model)
        {
            const string fileName = "firebase-messaging-sw.js";

            //read from the media path, or the template shipped in wwwroot the first time
            if (await mediaFileStore.GetFileInfo(fileName) == null)
                throw new ArgumentNullException($"{fileName} not exist");

            var lines = (await mediaFileStore.ReadAllText(fileName)).Split(["\r\n", "\n"], StringSplitOptions.None);
            lines = UpdateFileLines(lines, model);
            await mediaFileStore.WriteAllText(fileName, string.Join(Environment.NewLine, lines));
        }
    }

    private static string[] UpdateFileLines(string[] lines, PushNotificationsSettingsModel model)
    {
        for (var i = 0; i < lines.Length; i++)
        {
            if (IsKeyLine(lines[i], "apiKey")) lines[i] = $"apiKey: {JsString(model.PushApiKey)},";
            if (IsKeyLine(lines[i], "authDomain")) lines[i] = $"authDomain: {JsString(model.AuthDomain)},";
            if (IsKeyLine(lines[i], "databaseURL")) lines[i] = $"databaseURL: {JsString(model.DatabaseUrl)},";
            if (IsKeyLine(lines[i], "projectId")) lines[i] = $"projectId: {JsString(model.ProjectId)},";
            if (IsKeyLine(lines[i], "storageBucket")) lines[i] = $"storageBucket: {JsString(model.StorageBucket)},";
            if (IsKeyLine(lines[i], "messagingSenderId")) lines[i] = $"messagingSenderId: {JsString(model.SenderId)},";
            if (IsKeyLine(lines[i], "appId")) lines[i] = $"appId: {JsString(model.AppId)},";
        }
        return lines;
    }

    //the line of the template that sets the key, not any line whose value mentions it
    private static bool IsKeyLine(string line, string key) => line.TrimStart().StartsWith(key + ":", StringComparison.Ordinal);

    //a JavaScript string literal: a quote, a backslash or a line break typed in a setting must not end it
    private static string JsString(string? value) => JsonSerializer.Serialize(value ?? "");

    public async Task<IActionResult> AdminSearch()
    {
        var settings = await settingService.LoadSetting<AdminSearchSettings>();
        var model = settings.ToModel();
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> AdminSearch(AdminSearchSettingsModel model)
    {
        var settings = await settingService.LoadSetting<AdminSearchSettings>();
        settings = model.ToEntity(settings);
        await settingService.SaveSetting(settings);

        //now clear cache
        await ClearCache();

        Success(translationService.GetResource("Admin.Configuration.Updated"));
        return await AdminSearch();
    }

    #region System settings

    public async Task<IActionResult> SystemSetting([FromServices] IMediator mediator)
    {
        var settings = await settingService.LoadSetting<SystemSettings>();

        var model = new SystemSettingsModel {
            //order ident
            OrderIdent = await mediator.Send(new MaxOrderNumberCommand()),
            //system settings
            DaysToCancelUnpaidOrder = settings.DaysToCancelUnpaidOrder,
            DeleteGuestTaskOlderThanMinutes = settings.DeleteGuestTaskOlderThanMinutes
        };

        //storage settings
        var storagesettings = await settingService.LoadSetting<StorageSettings>();
        model.PicturesStoredIntoDatabase = storagesettings.PictureStoreInDb;

        //area admin settings
        var adminsettings = await settingService.LoadSetting<AdminAreaSettings>();
        model.DefaultGridPageSize = adminsettings.DefaultGridPageSize;
        model.GridPageSizes = adminsettings.GridPageSizes;
        model.UseIsoDateTimeConverterInJson = adminsettings.UseIsoDateTimeConverterInJson;
        model.HideStoreColumn = adminsettings.HideStoreColumn;

        //language settings 
        var langsettings = await settingService.LoadSetting<LanguageSettings>();
        model.IgnoreRtlPropertyForAdminArea = langsettings.IgnoreRtlPropertyForAdminArea;
        model.AutomaticallyDetectLanguage = langsettings.AutomaticallyDetectLanguage;
        model.DefaultAdminLanguageId = langsettings.DefaultAdminLanguageId;

        //others
        var docsettings = await settingService.LoadSetting<DocumentSettings>();
        model.DocumentPageSizeSettings = docsettings.PageSize;

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> SystemSetting([FromServices] IMediator mediator, SystemSettingsModel model)
    {
        //system 
        var settings = await settingService.LoadSetting<SystemSettings>();
        settings.DaysToCancelUnpaidOrder = model.DaysToCancelUnpaidOrder;
        settings.DeleteGuestTaskOlderThanMinutes = model.DeleteGuestTaskOlderThanMinutes;
        await settingService.SaveSetting(settings);

        //order ident
        if (model.OrderIdent is > 0) await mediator.Send(new MaxOrderNumberCommand { OrderNumber = model.OrderIdent });

        //admin area
        var adminAreaSettings = await settingService.LoadSetting<AdminAreaSettings>();
        adminAreaSettings.DefaultGridPageSize = model.DefaultGridPageSize;
        adminAreaSettings.GridPageSizes = model.GridPageSizes;
        adminAreaSettings.UseIsoDateTimeConverterInJson = model.UseIsoDateTimeConverterInJson;
        adminAreaSettings.HideStoreColumn = model.HideStoreColumn;
        await settingService.SaveSetting(adminAreaSettings);

        //language settings 
        var langsettings = await settingService.LoadSetting<LanguageSettings>();
        langsettings.IgnoreRtlPropertyForAdminArea = model.IgnoreRtlPropertyForAdminArea;
        langsettings.AutomaticallyDetectLanguage = model.AutomaticallyDetectLanguage;
        langsettings.DefaultAdminLanguageId = model.DefaultAdminLanguageId;
        await settingService.SaveSetting(langsettings);

        //doc settings 
        var docsettings = await settingService.LoadSetting<DocumentSettings>();
        docsettings.PageSize = model.DocumentPageSizeSettings;
        await settingService.SaveSetting(docsettings);

        //now clear cache
        await ClearCache();

        Success(translationService.GetResource("Admin.Configuration.Updated"));

        return RedirectToAction("SystemSetting");
    }

    [HttpPost]
    public async Task<IActionResult> ChangePictureStorage()
    {
        var storageSettings = await settingService.LoadSetting<StorageSettings>();
        var storeIdDb = !storageSettings.PictureStoreInDb;
        storageSettings.PictureStoreInDb = storeIdDb;

        //save the new setting value
        await settingService.SaveSetting(storageSettings);

        //save picture
        await SavePictureStorage(storeIdDb);

        //now clear cache
        await ClearCache();

        Success(translationService.GetResource("Admin.Configuration.Updated"));
        return RedirectToAction("SystemSetting");
    }

    private async Task SavePictureStorage(bool storeIdDb)
    {
        var pageIndex = 0;
        const int pageSize = 100;
        while (true)
        {
            var pictures = await pictureService.GetPictures(pageIndex, pageSize);
            pageIndex++;
            if (!pictures.Any())
                break;

            foreach (var picture in pictures)
            {
                var pictureBinary = await pictureService.LoadPictureBinary(picture, !storeIdDb);
                if (storeIdDb)
                {
                    await pictureService.DeletePictureOnFileSystem(picture);
                }
                else
                {
                    //now on file system
                    if (pictureBinary != null)
                        await pictureService.SavePictureInFile(picture.Id, pictureBinary, picture.MimeType);
                }

                picture.PictureBinary = storeIdDb ? pictureBinary : [];
                picture.IsNew = true;

                await pictureService.UpdatePicture(picture);
            }
        }
    }

    #endregion

    #endregion
}