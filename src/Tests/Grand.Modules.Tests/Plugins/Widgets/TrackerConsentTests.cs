using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Cms;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Domain.Customers;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Web.Common.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Widgets.FacebookPixel;
using Widgets.FacebookPixel.Components;
using Widgets.GoogleAnalytics;
using Widgets.GoogleAnalytics.Components;

namespace Grand.Modules.Tests.Plugins.Widgets;

[TestClass]
public class TrackerConsentTests
{
    private readonly Mock<IContextAccessor> _contextAccessor = new();
    private readonly Mock<ICookiePreference> _cookiePreference = new();

    public TrackerConsentTests()
    {
        _contextAccessor.Setup(x => x.WorkContext.CurrentCustomer).Returns(new Customer());
        _contextAccessor.Setup(x => x.StoreContext.CurrentStore).Returns(new Store { Id = "s1" });
    }

    //the visitor's stored choice wins over everything; without one, Global Privacy Control means no tracker,
    //otherwise the configured default state decides
    [TestMethod]
    [DataRow(true, true, false, true)]
    [DataRow(false, false, true, false)]
    [DataRow(null, true, true, false)]
    [DataRow(null, false, true, true)]
    [DataRow(null, false, false, false)]
    public async Task GoogleAnalytics_LoadsOnlyWithConsent(bool? storedChoice, bool globalPrivacyControl,
        bool defaultState, bool loaded)
    {
        SetupStoredChoice(GoogleAnalyticDefaults.ConsentCookieSystemName, storedChoice);
        var component = new WidgetsGoogleAnalyticsViewComponent(_contextAccessor.Object,
            NullLogger<WidgetsGoogleAnalyticsViewComponent>.Instance,
            new GoogleAnalyticsEcommerceSettings { ConsentDefaultState = defaultState, TrackingScript = "<script></script>" },
            _cookiePreference.Object, new Mock<IOrderService>().Object, new Mock<ICountryService>().Object,
            new Mock<IProductService>().Object, new Mock<ICategoryService>().Object) {
            ViewComponentContext = CreateContext(globalPrivacyControl)
        };
        var routeData = new RouteData();
        routeData.Values["controller"] = "Home";
        routeData.Values["action"] = "Index";
        var url = new Mock<IUrlHelper>();
        url.Setup(x => x.ActionContext).Returns(new ActionContext { RouteData = routeData });
        component.Url = url.Object;

        var result = await component.InvokeAsync("body_end_html_tag_before");

        AssertLoaded(loaded, result);
    }

    [TestMethod]
    [DataRow(true, true, false, true)]
    [DataRow(false, false, true, false)]
    [DataRow(null, true, true, false)]
    [DataRow(null, false, true, true)]
    [DataRow(null, false, false, false)]
    public async Task FacebookPixel_LoadsOnlyWithConsent(bool? storedChoice, bool globalPrivacyControl,
        bool defaultState, bool loaded)
    {
        SetupStoredChoice(FacebookPixelDefaults.ConsentCookieSystemName, storedChoice);
        var component = new WidgetsFacebookPixelViewComponent(_contextAccessor.Object, new Mock<IOrderService>().Object,
            _cookiePreference.Object,
            new FacebookPixelSettings { ConsentDefaultState = defaultState, PixelScript = "<script></script>" }) {
            ViewComponentContext = CreateContext(globalPrivacyControl)
        };

        var result = await component.InvokeAsync(FacebookPixelDefaults.Page);

        AssertLoaded(loaded, result);
    }

    private void SetupStoredChoice(string consentCookie, bool? storedChoice)
    {
        _cookiePreference.Setup(x => x.IsEnable(It.IsAny<Customer>(), It.IsAny<Store>(), consentCookie))
            .ReturnsAsync(storedChoice);
    }

    private static ViewComponentContext CreateContext(bool globalPrivacyControl)
    {
        var httpContext = new DefaultHttpContext();
        if (globalPrivacyControl)
            httpContext.Request.Headers[GlobalPrivacyControlExtensions.HeaderName] = "1";

        return new ViewComponentContext { ViewContext = new ViewContext { HttpContext = httpContext } };
    }

    private static void AssertLoaded(bool loaded, IViewComponentResult result)
    {
        if (loaded)
            Assert.IsInstanceOfType<ViewViewComponentResult>(result);
        else
            Assert.IsInstanceOfType<ContentViewComponentResult>(result);
    }
}
