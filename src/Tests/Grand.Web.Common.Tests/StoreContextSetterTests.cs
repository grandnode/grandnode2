using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Domain.Common;
using Grand.Domain.Stores;
using Grand.SharedKernel.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Common.Tests;

[TestClass]
public class StoreContextSetterTests
{
    private Mock<IStoreService> _storeServiceMock;
    private Mock<ISettingService> _settingServiceMock;
    private StoreContextSetter _setter;

    public StoreContextSetterTests()
    {
        _storeServiceMock = new Mock<IStoreService>();
        _storeServiceMock.Setup(s => s.GetAllStores()).ReturnsAsync(new List<Store>());
        _settingServiceMock = new Mock<ISettingService>();
        _setter = new StoreContextSetter(_storeServiceMock.Object, _settingServiceMock.Object, Mock.Of<IHttpContextAccessor>());
    }

    [TestMethod]
    public async Task InitializeStoreContext_LoadsTheSettingsOfTheStore()
    {
        //the settings injected for the store are resolved without a query only when read here first
        _storeServiceMock.Setup(s => s.GetStoreById("store1")).ReturnsAsync(new Store { Id = "store1" });

        var storeContext = await _setter.InitializeStoreContext("store1");

        Assert.AreEqual("store1", storeContext.CurrentStore.Id);
        _settingServiceMock.Verify(s => s.LoadStoreSettings("store1"), Times.Once);
    }

    [TestMethod]
    public async Task InitializeStoreContext_NoStore_ThrowsAndLoadsNoSettings()
    {
        //a request always has a store; without any there is no store context to build
        await Assert.ThrowsExactlyAsync<Exception>(() => _setter.InitializeStoreContext("missing"));

        _settingServiceMock.Verify(s => s.LoadStoreSettings(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task InitializeStoreContext_SelectionAllowed_StoreCookie_TheSelectedStore() =>
        Assert.AreEqual("store2", await StoreOfRequest("shop1.test", "store2", allowSelection: ["store1"]));

    [TestMethod]
    public async Task InitializeStoreContext_SelectionNotAllowed_StoreCookie_TheStoreOfTheHost() =>
        Assert.AreEqual("store1", await StoreOfRequest("shop1.test", "store2", allowSelection: []));

    [TestMethod]
    public async Task InitializeStoreContext_SelectionAllowedOnlyByTheSelectedStore_TheStoreOfTheHost() =>
        //the store serving the host decides, not the one the cookie names
        Assert.AreEqual("store1", await StoreOfRequest("shop1.test", "store2", allowSelection: ["store2"]));

    [TestMethod]
    public async Task InitializeStoreContext_SelectionNotAllowed_UnknownHost_TheFirstStore() =>
        Assert.AreEqual("store1", await StoreOfRequest("unknown.test", "store2", allowSelection: []));

    [TestMethod]
    public async Task InitializeStoreContext_NoStoreCookie_TheSelectionSettingIsNotRead()
    {
        Assert.AreEqual("store2", await StoreOfRequest("shop2.test", null, allowSelection: []));

        _settingServiceMock.Verify(s => s.LoadSetting<CommonSettings>(It.IsAny<string>()), Times.Never);
    }

    private async Task<string> StoreOfRequest(string host, string? storeCookie, string[] allowSelection)
    {
        Store[] stores = [
            new() { Id = "store1", Domains = [new DomainHost { HostName = "shop1.test" }] },
            new() { Id = "store2", Domains = [new DomainHost { HostName = "shop2.test" }] }
        ];
        _storeServiceMock.Setup(s => s.GetAllStores()).ReturnsAsync(stores.ToList());
        _storeServiceMock.Setup(s => s.GetStoreById(It.IsAny<string>()))
            .ReturnsAsync((string id) => stores.FirstOrDefault(s => s.Id == id));
        _storeServiceMock.Setup(s => s.GetStoreByHost(It.IsAny<string>()))
            .ReturnsAsync((string name) => stores.FirstOrDefault(s => s.ContainsHostValue(name)));
        _settingServiceMock.Setup(s => s.LoadSetting<CommonSettings>(It.IsAny<string>()))
            .ReturnsAsync((string id) => new CommonSettings { AllowToSelectStore = allowSelection.Contains(id) });

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString(host);
        if (storeCookie != null)
            httpContext.Request.Headers.Cookie = $"{CommonHelper.StoreCookieName}={storeCookie}";
        var setter = new StoreContextSetter(_storeServiceMock.Object, _settingServiceMock.Object,
            new HttpContextAccessor { HttpContext = httpContext });

        return (await setter.InitializeStoreContext()).CurrentStore.Id;
    }
}
