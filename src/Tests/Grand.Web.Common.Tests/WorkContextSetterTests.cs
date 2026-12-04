using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Localization;
using Grand.Domain.Stores;
using Grand.Domain.Tax;
using Grand.Infrastructure.Configuration;
using Grand.Web.Common.Security.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Common.Tests;

[TestClass]
public class WorkContextSetterTests
{
    private Mock<IStoreService> _storeServiceMock;
    private TestableWorkContextSetter _setter;

    public WorkContextSetterTests()
    {
        _storeServiceMock = new Mock<IStoreService>();
        _storeServiceMock.Setup(s => s.GetStoreById("store-a")).ReturnsAsync(new Store { Id = "store-a", Shortcut = "A" });
        _storeServiceMock.Setup(s => s.GetStoreById("store-b")).ReturnsAsync(new Store { Id = "store-b", Shortcut = "B" });

        _setter = new TestableWorkContextSetter(
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IGrandAuthenticationService>(),
            Mock.Of<ICurrencyService>(),
            Mock.Of<ICustomerService>(),
            Mock.Of<ILanguageService>(),
            _storeServiceMock.Object,
            Mock.Of<IAclService>(),
            Mock.Of<IVendorService>(),
            new TaxSettings(),
            new AppConfig(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<WorkContextSetter>.Instance);
    }

    [TestMethod]
    public async Task GetStoreManager_StaffStoreWithoutRegistrationStore_ReturnsStaffStore()
    {
        //an account created by the admin: no registration store, but assigned to manage store-a
        var customer = new Customer { StaffStoreId = "store-a", StoreId = "" };

        var store = await _setter.GetStoreManagerForTest(customer);

        Assert.IsNotNull(store);
        Assert.AreEqual("store-a", store.Id);
    }

    [TestMethod]
    public async Task GetStoreManager_StaffStoreDiffersFromRegistrationStore_ReturnsStaffStore()
    {
        var customer = new Customer { StaffStoreId = "store-a", StoreId = "store-b" };

        var store = await _setter.GetStoreManagerForTest(customer);

        Assert.IsNotNull(store);
        Assert.AreEqual("store-a", store.Id);
    }

    [TestMethod]
    public async Task GetStoreManager_NoStaffStore_ReturnsNull()
    {
        //a regular customer registered in a store does not manage it
        var customer = new Customer { StaffStoreId = "", StoreId = "store-b" };

        var store = await _setter.GetStoreManagerForTest(customer);

        Assert.IsNull(store);
    }

    [TestMethod]
    public async Task GetStoreManager_StaffStoreNotFound_ReturnsNull()
    {
        var customer = new Customer { StaffStoreId = "deleted-store" };

        var store = await _setter.GetStoreManagerForTest(customer);

        Assert.IsNull(store);
    }

    [TestMethod]
    public async Task GetStoreManager_NullCustomer_ReturnsNull()
    {
        var store = await _setter.GetStoreManagerForTest(null!);

        Assert.IsNull(store);
        _storeServiceMock.Verify(s => s.GetStoreById(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task InitializeWorkContext_ReadsTheTranslationsOfTheWorkingLanguageAhead()
    {
        //a background task: no request, the system customer
        var customerService = new Mock<ICustomerService>();
        customerService.Setup(c => c.GetCustomerBySystemName(SystemCustomerNames.BackgroundTask))
            .ReturnsAsync(new Customer { Id = "task", IsSystemAccount = true });
        var languageService = new Mock<ILanguageService>();
        languageService.Setup(l => l.GetAllLanguages(It.IsAny<bool>(), It.IsAny<string>()))
            .ReturnsAsync([new Language { Id = "pl" }]);
        var currencyService = new Mock<ICurrencyService>();
        currencyService.Setup(c => c.GetAllCurrencies(It.IsAny<bool>(), "store-a")).ReturnsAsync([new Currency()]);
        var translationService = new Mock<ITranslationService>();
        var setter = new WorkContextSetter(Mock.Of<IHttpContextAccessor>(), Mock.Of<IGrandAuthenticationService>(),
            currencyService.Object, customerService.Object, languageService.Object, translationService.Object,
            _storeServiceMock.Object, Mock.Of<IAclService>(), Mock.Of<IVendorService>(), new TaxSettings(),
            new AppConfig(), new ServiceCollection().BuildServiceProvider(), NullLogger<WorkContextSetter>.Instance);

        var workContext = await setter.InitializeWorkContext("store-a");

        Assert.AreEqual("pl", workContext.WorkingLanguage.Id);
        translationService.Verify(t => t.LoadLanguageResources("pl"), Times.Once);
    }

    private class TestableWorkContextSetter(
        IHttpContextAccessor httpContextAccessor,
        IGrandAuthenticationService authenticationService,
        ICurrencyService currencyService,
        ICustomerService customerService,
        ILanguageService languageService,
        IStoreService storeService,
        IAclService aclService,
        IVendorService vendorService,
        TaxSettings taxSettings,
        AppConfig config,
        IServiceProvider serviceProvider,
        ILogger<WorkContextSetter> logger)
        : WorkContextSetter(httpContextAccessor, authenticationService, currencyService, customerService,
            languageService, Mock.Of<ITranslationService>(), storeService, aclService, vendorService, taxSettings, config,
            serviceProvider, logger)
    {
        public Task<Store?> GetStoreManagerForTest(Customer customer) => GetStoreManager(customer);
    }
}
