using Grand.Business.Core.Interfaces.Catalog.Inventory;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Enums.Checkout;
using Grand.Business.Core.Interfaces.Common.Addresses;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Localization;
using Grand.Domain.Media;
using Grand.Domain.Orders;
using Grand.Domain.Permissions;
using Grand.Domain.Shipping;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Orders;
using Grand.Web.AdminShared.Services;
using Grand.Web.Common.Localization;
using Grand.Web.Common.Security.Authorization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Controllers;

[TestClass]
public class MerchandiseReturnViewModelServiceTests
{
    [TestMethod]
    public void InterfaceExposesRenamedMethod()
    {
        // Compile-time assertion: fails to build if PrepareReturnReqestListModel still exists
        // instead of PrepareReturnRequestListModel (spec §2.4 typo fix).
        IMerchandiseReturnViewModelService service = null!;
        Func<Task<MerchandiseReturnListModel>> _ = () => service.PrepareReturnRequestListModel();
    }

    [TestMethod]
    public async Task PrepareReturnRequestListModel_FiltersAllStatusesAtFirst()
    {
        var (service, _) = BuildForList();

        var model = await service.PrepareReturnRequestListModel();

        Assert.AreEqual(-1, model.SearchMerchandiseReturnStatusId);
        Assert.AreEqual("-1", model.MerchandiseReturnStatus[0].Value);
        Assert.AreEqual("-1", model.MerchandiseReturnStatus.Single(x => x.Selected).Value);
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_ScopesEmailLookupToCurrentStore()
    {
        var customerServiceMock = new Mock<ICustomerService>();
        customerServiceMock
            .Setup(c => c.GetCustomerByEmail("test@example.com", "store-1"))
            .ReturnsAsync(new Customer { Id = "customer-1" });

        var storeContextMock = new Mock<IStoreContext>();
        storeContextMock.Setup(s => s.CurrentStore).Returns(new Grand.Domain.Stores.Store { Id = "store-1" });
        var contextAccessorMock = new Mock<IContextAccessor> { DefaultValue = DefaultValue.Mock };
        contextAccessorMock.Setup(c => c.StoreContext).Returns(storeContextMock.Object);

        var service = Build(customerServiceMock.Object, contextAccessorMock.Object);

        var model = new MerchandiseReturnListModel { SearchCustomerEmail = "Test@Example.com" };
        await service.PrepareMerchandiseReturnModel(model, 1, 10);

        // ToLowerInvariant() is kept (spec §2.4: AdminShared's existing lower-casing survives;
        // Vendor's omission of it was the drift, not the other way around).
        customerServiceMock.Verify(c => c.GetCustomerByEmail("test@example.com", "store-1"), Times.Once);
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_ForwardsScopeDefaultStoreIdAndVendorIdToService()
    {
        // Regression test for coverage gap noted in Task 4: verify that scope.DefaultStoreId
        // and scope.DefaultVendorId actually reach IMerchandiseReturnService.SearchMerchandiseReturns
        // with the exact values (not just It.IsAny).
        var merchandiseReturnServiceMock = new Mock<IMerchandiseReturnService>();
        // Method signature: SearchMerchandiseReturns(storeId, customerId, orderItemId, vendorId, ownerId, rs, pageIndex, pageSize, createdFromUtc, createdToUtc)
        merchandiseReturnServiceMock
            .Setup(m => m.SearchMerchandiseReturns(
                "store-42", It.IsAny<string>(), It.IsAny<string>(), "vendor-99", It.IsAny<string>(),
                It.IsAny<MerchandiseReturnStatus?>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new PagedList<MerchandiseReturn>());

        var contextAccessorMock = new Mock<IContextAccessor> { DefaultValue = DefaultValue.Mock };
        var scopeMock = new Mock<IAdminDataScope<MerchandiseReturn>>();
        scopeMock.Setup(s => s.DefaultStoreId).Returns("store-42");
        scopeMock.Setup(s => s.DefaultVendorId).Returns("vendor-99");

        var service = BuildWithCustomMocks(
            merchandiseReturnServiceMock.Object,
            contextAccessorMock.Object,
            scopeMock.Object);

        var model = new MerchandiseReturnListModel();
        await service.PrepareMerchandiseReturnModel(model, 1, 10);

        // Verify exact call with scope values, not It.IsAny
        merchandiseReturnServiceMock.Verify(m => m.SearchMerchandiseReturns(
            "store-42", It.IsAny<string>(), It.IsAny<string>(), "vendor-99", It.IsAny<string>(),
            It.IsAny<MerchandiseReturnStatus?>(), 0, 10,
            It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<bool>()), Times.Once);
    }

    // --- List filters ----------------------------------------------------------------------------

    private sealed class ListMocks
    {
        public Mock<IMerchandiseReturnService> MerchandiseReturns { get; } = new();
        public Mock<IOrderService> Orders { get; } = new();
        public Mock<IVendorService> Vendors { get; } = new();
        public Mock<IReturnShippingService> ReturnShipping { get; } = new();
        public Mock<IAdminDataScope<MerchandiseReturn>> Scope { get; } = new();
        public Customer CurrentCustomer { get; } = new();
    }

    private static (MerchandiseReturnViewModelService service, ListMocks mocks) BuildForList()
    {
        var mocks = new ListMocks();
        mocks.MerchandiseReturns
            .Setup(m => m.SearchMerchandiseReturns(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus?>(), It.IsAny<int>(),
                It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new PagedList<MerchandiseReturn>());
        mocks.MerchandiseReturns.Setup(m => m.GetAllMerchandiseReturnReasons(It.IsAny<string>()))
            .ReturnsAsync(new List<MerchandiseReturnReason>());
        mocks.Vendors.Setup(v => v.GetAllVendors(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<bool>()))
            .ReturnsAsync(new PagedList<Grand.Domain.Vendors.Vendor>(
                [new Grand.Domain.Vendors.Vendor { Id = "v1", Name = "Acme" }], 0, int.MaxValue));
        mocks.ReturnShipping.Setup(r => r.LoadAllProviders(It.IsAny<Customer>(), It.IsAny<string>()))
            .Returns(new List<IReturnShippingProvider>());
        var dateTimeService = new Mock<IDateTimeService>();
        dateTimeService.Setup(d => d.CurrentTimeZone).Returns(TimeZoneInfo.Utc);
        var workContext = new Mock<IWorkContext>();
        workContext.Setup(x => x.WorkingLanguage).Returns(new Language { Id = "en" });
        workContext.Setup(x => x.CurrentCustomer).Returns(mocks.CurrentCustomer);
        var contextAccessor = new Mock<IContextAccessor> { DefaultValue = DefaultValue.Mock };
        contextAccessor.Setup(x => x.WorkContext).Returns(workContext.Object);
        var enumTranslation = new Mock<IEnumTranslationService>();
        enumTranslation.Setup(x => x.ToSelectList(It.IsAny<MerchandiseReturnStatus>(), It.IsAny<bool>(),
                It.IsAny<int[]>()))
            .Returns(new SelectList(new List<SelectListItem>()));

        var service = new MerchandiseReturnViewModelService(
            mocks.Orders.Object,
            new Mock<IProductService>().Object,
            new Mock<ICustomerService>().Object,
            dateTimeService.Object,
            new Mock<IRequestTranslationService>().Object,
            new Mock<IMerchandiseReturnMessageProviderService>().Object,
            mocks.MerchandiseReturns.Object,
            new Mock<IPriceFormatter>().Object,
            new AddressSettings(),
            new Mock<ICountryService>().Object,
            new Mock<IAddressAttributeService>().Object,
            new Mock<IAddressAttributeParser>().Object,
            new Mock<IDownloadService>().Object,
            new OrderSettings(),
            enumTranslation.Object,
            contextAccessor.Object,
            mocks.Scope.Object,
            new Mock<IMerchandiseReturnWorkflowService>().Object,
            new Mock<IMerchandiseReturnLabelService>().Object,
            mocks.ReturnShipping.Object,
            new Mock<ICurrencyService>().Object,
            new Mock<IInventoryDocumentService>().Object,
            new Mock<IWarehouseService>().Object,
            new Mock<IAdminDataScope<Warehouse>>().Object,
            new Mock<IRequestPermissionService>().Object,
            new Mock<IPermissionService>().Object,
            new Mock<IMerchandiseReturnRefundService>().Object,
            mocks.Vendors.Object,
            new Mock<ILogger<MerchandiseReturnViewModelService>>().Object);
        return (service, mocks);
    }

    private static void VerifySearch(ListMocks mocks, string? storeId = null, string? vendorId = null,
        string? orderId = null, bool? openOnly = null, Func<DateTime?, bool>? createdTo = null)
    {
        mocks.MerchandiseReturns.Verify(m => m.SearchMerchandiseReturns(
            It.Is<string>(x => storeId == null || x == storeId), It.IsAny<string>(), It.IsAny<string>(),
            It.Is<string>(x => vendorId == null || x == vendorId),
            It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus?>(), It.IsAny<int>(), It.IsAny<int>(),
            It.IsAny<DateTime?>(), It.Is<DateTime?>(x => createdTo == null || createdTo(x)),
            It.Is<string>(x => orderId == null || x == orderId), It.IsAny<string>(), It.IsAny<string>(),
            It.Is<bool>(x => openOnly == null || x == openOnly)), Times.Once);
    }

    [TestMethod]
    public async Task List_OrderNumber_SearchesItsOrder()
    {
        var (service, mocks) = BuildForList();
        mocks.Orders.Setup(o => o.GetOrderByNumber(1005)).ReturnsAsync(new Order { Id = "o1005" });

        await service.PrepareMerchandiseReturnModel(new MerchandiseReturnListModel { SearchOrderNumber = 1005 }, 1, 10);

        VerifySearch(mocks, orderId: "o1005");
    }

    [TestMethod]
    public async Task List_UnknownOrderNumber_NoRows()
    {
        var (service, mocks) = BuildForList();

        var (rows, total) = await service.PrepareMerchandiseReturnModel(
            new MerchandiseReturnListModel { SearchOrderNumber = 1005 }, 1, 10);

        Assert.AreEqual(0, rows.Count);
        Assert.AreEqual(0, total);
        mocks.MerchandiseReturns.Verify(m => m.SearchMerchandiseReturns(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus?>(),
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
    }

    [TestMethod]
    public async Task List_VendorScope_PostedVendorIgnored()
    {
        var (service, mocks) = BuildForList();
        mocks.Scope.Setup(s => s.DefaultVendorId).Returns("v1");

        await service.PrepareMerchandiseReturnModel(new MerchandiseReturnListModel { SearchVendorId = "v2" }, 1, 10);

        VerifySearch(mocks, vendorId: "v1");
    }

    //a sales employee sees the returns of their own orders, as in the order list
    [TestMethod]
    public async Task List_SalesEmployee_TheirReturnsOnly()
    {
        var (service, mocks) = BuildForList();
        mocks.CurrentCustomer.SeId = "se-1";

        await service.PrepareMerchandiseReturnModel(new MerchandiseReturnListModel(), 1, 10);

        mocks.MerchandiseReturns.Verify(m => m.SearchMerchandiseReturns(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus?>(),
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(), "se-1"), Times.Once);
    }

    [TestMethod]
    public async Task List_ContractWithdrawalOnly_PassedToTheSearch()
    {
        var (service, mocks) = BuildForList();

        await service.PrepareMerchandiseReturnModel(new MerchandiseReturnListModel { ContractWithdrawalOnly = true }, 1,
            10);

        mocks.MerchandiseReturns.Verify(m => m.SearchMerchandiseReturns(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus?>(),
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>(), true), Times.Once);
    }

    [TestMethod]
    public async Task List_StoreScope_StoreForced()
    {
        var (service, mocks) = BuildForList();
        mocks.Scope.Setup(s => s.DefaultStoreId).Returns("s1");

        await service.PrepareMerchandiseReturnModel(new MerchandiseReturnListModel { SearchVendorId = "v2" }, 1, 10);

        VerifySearch(mocks, storeId: "s1", vendorId: "v2");
    }

    [TestMethod]
    public async Task List_OpenLongerThan_OpenOnlyAndCreatedTo()
    {
        var (service, mocks) = BuildForList();
        var expected = DateTime.UtcNow.AddDays(-10);

        await service.PrepareMerchandiseReturnModel(new MerchandiseReturnListModel { OpenLongerThanDays = 10 }, 1, 10);

        VerifySearch(mocks, openOnly: true,
            createdTo: x => x.HasValue && Math.Abs((x.Value - expected).TotalMinutes) < 1);
    }

    [TestMethod]
    public async Task List_OpenLongerThan_AboveCap_ClampedToAYear()
    {
        var (service, mocks) = BuildForList();
        var expected = DateTime.UtcNow.AddDays(-365);

        await service.PrepareMerchandiseReturnModel(
            new MerchandiseReturnListModel { OpenLongerThanDays = 1000000 }, 1, 10);

        VerifySearch(mocks, openOnly: true,
            createdTo: x => x.HasValue && Math.Abs((x.Value - expected).TotalMinutes) < 1);
    }

    [TestMethod]
    public async Task PrepareListModel_VendorScope_NoVendors()
    {
        var (service, mocks) = BuildForList();
        mocks.Scope.Setup(s => s.DefaultVendorId).Returns("v1");

        var model = await service.PrepareReturnRequestListModel();

        Assert.AreEqual(0, model.AvailableVendors.Count);
    }

    [TestMethod]
    public async Task PrepareListModel_AdminScope_VendorsAfterAll()
    {
        var (service, _) = BuildForList();

        var model = await service.PrepareReturnRequestListModel();

        CollectionAssert.AreEqual(new[] { "", "v1" }, model.AvailableVendors.Select(x => x.Value).ToArray());
    }

    private static MerchandiseReturnViewModelService Build(ICustomerService customerService,
        IContextAccessor contextAccessor, IDownloadService? downloadService = null,
        IMerchandiseReturnService? merchandiseReturnService = null)
    {
        var orderServiceMock = new Mock<IOrderService>();
        var productServiceMock = new Mock<IProductService>();
        var dateTimeServiceMock = new Mock<IDateTimeService>();
        dateTimeServiceMock.Setup(d => d.CurrentTimeZone).Returns(TimeZoneInfo.Utc);
        var translationServiceMock = new Mock<IRequestTranslationService>();
        var merchandiseReturnMessageProviderServiceMock = new Mock<IMerchandiseReturnMessageProviderService>();
        var merchandiseReturnServiceMock = new Mock<IMerchandiseReturnService>();
        merchandiseReturnServiceMock
            .Setup(m => m.SearchMerchandiseReturns(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus?>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new PagedList<MerchandiseReturn>());
        var priceFormatterMock = new Mock<IPriceFormatter>();
        var addressSettings = new AddressSettings();
        var countryServiceMock = new Mock<ICountryService>();
        var addressAttributeServiceMock = new Mock<IAddressAttributeService>();
        var addressAttributeParserMock = new Mock<IAddressAttributeParser>();
        var downloadServiceMock = new Mock<IDownloadService>();
        var orderSettings = new OrderSettings();
        var enumTranslationServiceMock = new Mock<IEnumTranslationService>();
        var scopeMock = new Mock<IAdminDataScope<MerchandiseReturn>>();
        scopeMock.Setup(s => s.DefaultStoreId).Returns((string?)null);
        scopeMock.Setup(s => s.DefaultVendorId).Returns((string?)null);

        return new MerchandiseReturnViewModelService(
            orderServiceMock.Object,
            productServiceMock.Object,
            customerService,
            dateTimeServiceMock.Object,
            translationServiceMock.Object,
            merchandiseReturnMessageProviderServiceMock.Object,
            merchandiseReturnService ?? merchandiseReturnServiceMock.Object,
            priceFormatterMock.Object,
            addressSettings,
            countryServiceMock.Object,
            addressAttributeServiceMock.Object,
            addressAttributeParserMock.Object,
            downloadService ?? downloadServiceMock.Object,
            orderSettings,
            enumTranslationServiceMock.Object,
            contextAccessor,
            scopeMock.Object,
            new Mock<IMerchandiseReturnWorkflowService>().Object,
            new Mock<IMerchandiseReturnLabelService>().Object,
            new Mock<IReturnShippingService>().Object,
            new Mock<ICurrencyService>().Object,
            new Mock<IInventoryDocumentService>().Object,
            new Mock<IWarehouseService>().Object,
            new Mock<IAdminDataScope<Warehouse>>().Object,
            new Mock<IRequestPermissionService>().Object,
            new Mock<IPermissionService>().Object,
            new Mock<IMerchandiseReturnRefundService>().Object,
            new Mock<IVendorService>().Object,
            new Mock<ILogger<MerchandiseReturnViewModelService>>().Object);
    }

    private static MerchandiseReturnViewModelService BuildWithCustomMocks(
        IMerchandiseReturnService merchandiseReturnService,
        IContextAccessor contextAccessor,
        IAdminDataScope<MerchandiseReturn> scope)
    {
        var orderServiceMock = new Mock<IOrderService>();
        var productServiceMock = new Mock<IProductService>();
        var customerServiceMock = new Mock<ICustomerService>();
        var dateTimeServiceMock = new Mock<IDateTimeService>();
        dateTimeServiceMock.Setup(d => d.CurrentTimeZone).Returns(TimeZoneInfo.Utc);
        var translationServiceMock = new Mock<IRequestTranslationService>();
        var merchandiseReturnMessageProviderServiceMock = new Mock<IMerchandiseReturnMessageProviderService>();
        var priceFormatterMock = new Mock<IPriceFormatter>();
        var addressSettings = new AddressSettings();
        var countryServiceMock = new Mock<ICountryService>();
        var addressAttributeServiceMock = new Mock<IAddressAttributeService>();
        var addressAttributeParserMock = new Mock<IAddressAttributeParser>();
        var downloadServiceMock = new Mock<IDownloadService>();
        var orderSettings = new OrderSettings();
        var enumTranslationServiceMock = new Mock<IEnumTranslationService>();

        return new MerchandiseReturnViewModelService(
            orderServiceMock.Object,
            productServiceMock.Object,
            customerServiceMock.Object,
            dateTimeServiceMock.Object,
            translationServiceMock.Object,
            merchandiseReturnMessageProviderServiceMock.Object,
            merchandiseReturnService,
            priceFormatterMock.Object,
            addressSettings,
            countryServiceMock.Object,
            addressAttributeServiceMock.Object,
            addressAttributeParserMock.Object,
            downloadServiceMock.Object,
            orderSettings,
            enumTranslationServiceMock.Object,
            contextAccessor,
            scope,
            new Mock<IMerchandiseReturnWorkflowService>().Object,
            new Mock<IMerchandiseReturnLabelService>().Object,
            new Mock<IReturnShippingService>().Object,
            new Mock<ICurrencyService>().Object,
            new Mock<IInventoryDocumentService>().Object,
            new Mock<IWarehouseService>().Object,
            new Mock<IAdminDataScope<Warehouse>>().Object,
            new Mock<IRequestPermissionService>().Object,
            new Mock<IPermissionService>().Object,
            new Mock<IMerchandiseReturnRefundService>().Object,
            new Mock<IVendorService>().Object,
            new Mock<ILogger<MerchandiseReturnViewModelService>>().Object);
    }

    private static (MerchandiseReturnViewModelService service, Mock<IMerchandiseReturnWorkflowService> workflow)
        BuildForUpdate(bool canMarkReceived = false, string? vendorId = null, bool orderDeleted = false)
    {
        //the edit form's pickup address lists the countries and the address attributes
        var countryServiceMock = new Mock<ICountryService>();
        countryServiceMock.Setup(x => x.GetAllCountries(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new List<Country>());
        var addressAttributeServiceMock = new Mock<IAddressAttributeService>();
        addressAttributeServiceMock.Setup(x => x.GetAllAddressAttributes()).ReturnsAsync(new List<AddressAttribute>());
        addressAttributeServiceMock.Setup(x => x.GetAllAddressAttributes(It.IsAny<string>()))
            .ReturnsAsync(new List<AddressAttribute>());
        var orderServiceMock = new Mock<IOrderService>();
        var order = new Order { Id = "o1" };
        order.OrderItems.Add(new OrderItem { Id = "oi1", ProductId = "p1" });
        orderServiceMock.Setup(x => x.GetOrderById("o1")).ReturnsAsync(orderDeleted ? null : order);
        var productServiceMock = new Mock<IProductService>();
        var scopeMock = new Mock<IAdminDataScope<MerchandiseReturn>>();
        scopeMock.Setup(x => x.DefaultVendorId).Returns(vendorId);
        var enumTranslationServiceMock = new Mock<IEnumTranslationService>();
        enumTranslationServiceMock.Setup(x => x.GetTranslationEnum(MerchandiseReturnStatus.Accepted))
            .Returns("Accepted (translated)");
        enumTranslationServiceMock.Setup(x => x.ToSelectList(MerchandiseReturnStatus.Pending, false, null))
            .Returns(new Microsoft.AspNetCore.Mvc.Rendering.SelectList(
                new[] { new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem { Text = "Pending", Value = "0" } },
                "Value", "Text"));
        var workContext = new Mock<IWorkContext>();
        //the staff member the status change is noted for
        workContext.Setup(x => x.CurrentCustomer).Returns(new Customer { Id = "staff", Email = "john@shop.com" });
        var contextAccessor = new Mock<IContextAccessor> { DefaultValue = DefaultValue.Mock };
        contextAccessor.Setup(x => x.WorkContext).Returns(workContext.Object);
        var workflowMock = new Mock<IMerchandiseReturnWorkflowService>();
        workflowMock.Setup(x => x.Update(It.IsAny<string>(), It.IsAny<Action<MerchandiseReturn>>()))
            .ReturnsAsync((string?)null);
        //the rule every staff surface shares lives in the workflow service and is tested there: here only its answer
        workflowMock.Setup(x => x.CanMarkReceived(It.IsAny<MerchandiseReturn>(), It.IsAny<Order>()))
            .ReturnsAsync(canMarkReceived);
        var labelServiceMock = new Mock<IMerchandiseReturnLabelService>();
        var returnShippingServiceMock = new Mock<IReturnShippingService>();
        var currencyServiceMock = new Mock<ICurrencyService>();

        var service = new MerchandiseReturnViewModelService(
            orderServiceMock.Object,
            productServiceMock.Object,
            new Mock<ICustomerService>().Object,
            new Mock<IDateTimeService>().Object,
            new Mock<IRequestTranslationService>().Object,
            new Mock<IMerchandiseReturnMessageProviderService>().Object,
            new Mock<IMerchandiseReturnService>().Object,
            new Mock<IPriceFormatter>().Object,
            new AddressSettings(),
            countryServiceMock.Object,
            addressAttributeServiceMock.Object,
            new Mock<IAddressAttributeParser>().Object,
            new Mock<IDownloadService>().Object,
            new OrderSettings(),
            enumTranslationServiceMock.Object,
            contextAccessor.Object,
            scopeMock.Object,
            workflowMock.Object,
            labelServiceMock.Object,
            returnShippingServiceMock.Object,
            currencyServiceMock.Object,
            new Mock<IInventoryDocumentService>().Object,
            new Mock<IWarehouseService>().Object,
            new Mock<IAdminDataScope<Warehouse>>().Object,
            new Mock<IRequestPermissionService>().Object,
            new Mock<IPermissionService>().Object,
            new Mock<IMerchandiseReturnRefundService>().Object,
            new Mock<IVendorService>().Object,
            new Mock<ILogger<MerchandiseReturnViewModelService>>().Object);
        return (service, workflowMock);
    }

    private static MerchandiseReturn StoredReturn(MerchandiseReturnStatus status)
    {
        var merchandiseReturn = new MerchandiseReturn { Id = "r1", OrderId = "o1", MerchandiseReturnStatus = status };
        merchandiseReturn.MerchandiseReturnItems.Add(new MerchandiseReturnItem { OrderItemId = "oi1", Quantity = 1 });
        return merchandiseReturn;
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_WithChangeStatusTo_SavesFieldsThenChangesStatus()
    {
        //Arrange - the status button posts the whole form: what was typed is saved before the status changes
        var (service, workflow) = BuildForUpdate();
        var sequence = new MockSequence();
        workflow.InSequence(sequence).Setup(x => x.Update("r1", It.IsAny<Action<MerchandiseReturn>>()))
            .ReturnsAsync((string?)null);
        workflow.InSequence(sequence).Setup(x => x.ChangeStatus("r1", MerchandiseReturnStatus.Rejected, "why", It.IsAny<string>()))
            .ReturnsAsync((string?)null);

        //Act
        var result = await service.UpdateMerchandiseReturnModel(StoredReturn(MerchandiseReturnStatus.Pending),
            new MerchandiseReturnModel {
                Id = "r1", ChangeStatusTo = (int)MerchandiseReturnStatus.Rejected, ChangeStatusNote = "why"
            }, []);

        //Assert
        Assert.IsNull(result.Error);
        workflow.Verify(x => x.Update("r1", It.IsAny<Action<MerchandiseReturn>>()), Times.Once);
        workflow.Verify(x => x.ChangeStatus("r1", MerchandiseReturnStatus.Rejected, "why", It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_ReasonTypedThenOtherButton_SendsNoNote()
    {
        //Arrange - the reason box was opened and typed in, then Accept was pressed: the reason is not the customer's
        var (service, workflow) = BuildForUpdate();

        //Act
        await service.UpdateMerchandiseReturnModel(StoredReturn(MerchandiseReturnStatus.Pending),
            new MerchandiseReturnModel {
                Id = "r1", ChangeStatusTo = (int)MerchandiseReturnStatus.Accepted, ChangeStatusNote = "damaged by you"
            }, []);

        //Assert
        workflow.Verify(x => x.ChangeStatus("r1", MerchandiseReturnStatus.Accepted, null, It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_StatusChange_NamesTheStaffMember()
    {
        var (service, workflow) = BuildForUpdate();

        await service.UpdateMerchandiseReturnModel(StoredReturn(MerchandiseReturnStatus.Pending),
            new MerchandiseReturnModel { Id = "r1", ChangeStatusTo = (int)MerchandiseReturnStatus.Accepted }, []);

        workflow.Verify(x => x.ChangeStatus("r1", MerchandiseReturnStatus.Accepted, null, "john@shop.com"),
            Times.Once);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_AppliesTheFormFields()
    {
        //Arrange
        var (service, workflow) = BuildForUpdate();
        Action<MerchandiseReturn>? apply = null;
        workflow.Setup(x => x.Update("r1", It.IsAny<Action<MerchandiseReturn>>()))
            .Callback<string, Action<MerchandiseReturn>>((_, a) => apply = a)
            .ReturnsAsync((string?)null);

        //Act
        await service.UpdateMerchandiseReturnModel(StoredReturn(MerchandiseReturnStatus.Pending),
            new MerchandiseReturnModel {
                Id = "r1", StaffNotes = "notes", CustomerComments = "comments", ExternalId = "ext"
            }, []);
        var stored = StoredReturn(MerchandiseReturnStatus.Pending);
        Assert.IsNotNull(apply);
        apply(stored);

        //Assert
        Assert.AreEqual("notes", stored.StaffNotes);
        Assert.AreEqual("comments", stored.CustomerComments);
        Assert.AreEqual("ext", stored.ExternalId);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_WithoutChangeStatusTo_NeverChangesStatus()
    {
        var (service, workflow) = BuildForUpdate();

        var result = await service.UpdateMerchandiseReturnModel(StoredReturn(MerchandiseReturnStatus.Pending),
            new MerchandiseReturnModel { Id = "r1" }, []);

        Assert.IsNull(result.Error);
        workflow.Verify(x => x.ChangeStatus(It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus>(),
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_StatusChangeRefused_ReturnsItsError()
    {
        var (service, workflow) = BuildForUpdate();
        workflow.Setup(x => x.ChangeStatus("r1", MerchandiseReturnStatus.Completed, null, It.IsAny<string>()))
            .ReturnsAsync(MerchandiseReturnErrors.StatusChangeNotAllowed);

        var result = await service.UpdateMerchandiseReturnModel(StoredReturn(MerchandiseReturnStatus.Pending),
            new MerchandiseReturnModel { Id = "r1", ChangeStatusTo = (int)MerchandiseReturnStatus.Completed }, []);

        Assert.AreEqual(MerchandiseReturnErrors.StatusChangeNotAllowed, result.Error);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_SaveRefused_DoesNotChangeStatus()
    {
        var (service, workflow) = BuildForUpdate();
        workflow.Setup(x => x.Update("r1", It.IsAny<Action<MerchandiseReturn>>()))
            .ReturnsAsync(MerchandiseReturnErrors.Busy);

        var result = await service.UpdateMerchandiseReturnModel(StoredReturn(MerchandiseReturnStatus.Pending),
            new MerchandiseReturnModel { Id = "r1", ChangeStatusTo = (int)MerchandiseReturnStatus.Accepted }, []);

        Assert.AreEqual(MerchandiseReturnErrors.Busy, result.Error);
        workflow.Verify(x => x.ChangeStatus(It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus>(),
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_FillsNextStatusesFromStoredStatus()
    {
        var (service, _) = BuildForUpdate();

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(),
            StoredReturn(MerchandiseReturnStatus.Accepted), true);

        //received comes only from a posted return receipt: no button offers it
        CollectionAssert.AreEqual(new[] { 40, 20, 30 }, model.NextStatuses.ToArray());
        Assert.AreEqual("Accepted (translated)", model.MerchandiseReturnStatusStr);
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_Pending_DoesNotOfferReceived()
    {
        var (service, _) = BuildForUpdate();

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(),
            StoredReturn(MerchandiseReturnStatus.Pending), true);

        CollectionAssert.AreEqual(new[] { 10, 20, 30 }, model.NextStatuses.ToArray());
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_PostedReceived_RefusedAndNothingSaved()
    {
        //a crafted post: the panel does not offer it, the goods of a product tracking stock come back through a
        //return receipt
        var (service, workflow) = BuildForUpdate();

        var result = await service.UpdateMerchandiseReturnModel(StoredReturn(MerchandiseReturnStatus.Accepted),
            new MerchandiseReturnModel { Id = "r1", ChangeStatusTo = (int)MerchandiseReturnStatus.Received }, []);

        Assert.AreEqual(MerchandiseReturnErrors.StatusChangeNotAllowed, result.Error);
        workflow.Verify(x => x.Update(It.IsAny<string>(), It.IsAny<Action<MerchandiseReturn>>()), Times.Never);
        workflow.Verify(x => x.ChangeStatus(It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus>(),
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_EditPage_NoPostedReceipt_DoesNotOfferReceived()
    {
        var (service, _) = BuildForUpdate();

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(),
            StoredReturn(MerchandiseReturnStatus.Accepted), false);

        CollectionAssert.AreEqual(new[] { 40, 20, 30 }, model.NextStatuses.ToArray());
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_EditPage_RuleAllowsReceived_OffersReceived_WithTheLoadedOrder()
    {
        //a posted receipt the return was not marked received by, or goods no receipt can take in
        var (service, workflow) = BuildForUpdate(canMarkReceived: true);

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(),
            StoredReturn(MerchandiseReturnStatus.Accepted), false);

        CollectionAssert.AreEqual(new[] { 15, 40, 20, 30 }, model.NextStatuses.ToArray());
        //the order the page loaded is handed over, not read again
        workflow.Verify(x => x.CanMarkReceived(It.IsAny<MerchandiseReturn>(), It.Is<Order>(o => o.Id == "o1")),
            Times.Once);
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_EditPage_VendorPanel_OffersReceived()
    {
        //the vendor panel has no inventory documents to post a receipt with
        var (service, _) = BuildForUpdate(vendorId: "v1");

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(),
            StoredReturn(MerchandiseReturnStatus.Accepted), false);

        CollectionAssert.AreEqual(new[] { 15, 40, 20, 30 }, model.NextStatuses.ToArray());
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_EditPage_OrderDeleted_RendersTheReturn()
    {
        var (service, _) = BuildForUpdate(orderDeleted: true);

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(),
            StoredReturn(MerchandiseReturnStatus.Accepted), false);

        Assert.AreEqual("r1", model.Id);
        Assert.AreEqual("o1", model.OrderId);
        Assert.AreEqual(1, model.Quantity);
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_EditPage_OrderItemDeleted_RendersTheReturn()
    {
        var (service, _) = BuildForUpdate();
        var merchandiseReturn = StoredReturn(MerchandiseReturnStatus.Accepted);
        merchandiseReturn.MerchandiseReturnItems.Add(new MerchandiseReturnItem { OrderItemId = "gone", Quantity = 2 });

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(), merchandiseReturn, false);

        Assert.AreEqual(3, model.Quantity);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_PostedReceived_VendorPanel_ChangesStatus()
    {
        //the vendor panel has no inventory documents to post a receipt with
        var (service, workflow) = BuildForUpdate(vendorId: "v1");

        var result = await service.UpdateMerchandiseReturnModel(StoredReturn(MerchandiseReturnStatus.Accepted),
            new MerchandiseReturnModel { Id = "r1", ChangeStatusTo = (int)MerchandiseReturnStatus.Received }, []);

        Assert.IsNull(result.Error);
        workflow.Verify(x => x.ChangeStatus("r1", MerchandiseReturnStatus.Received, null, "john@shop.com", null, true),
            Times.Once);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_PostedReceived_RuleAllowsIt_ChangesStatus()
    {
        var (service, workflow) = BuildForUpdate(canMarkReceived: true);

        var result = await service.UpdateMerchandiseReturnModel(StoredReturn(MerchandiseReturnStatus.Accepted),
            new MerchandiseReturnModel { Id = "r1", ChangeStatusTo = (int)MerchandiseReturnStatus.Received }, []);

        Assert.IsNull(result.Error);
        workflow.Verify(x => x.ChangeStatus("r1", MerchandiseReturnStatus.Received, null, "john@shop.com"),
            Times.Once);
    }

    // --- Return receipts -------------------------------------------------------------------------

    private sealed class ReturnReceiptMocks
    {
        public Mock<IInventoryDocumentService> Documents { get; } = new();
        public Mock<IWarehouseService> Warehouses { get; } = new();
        public Mock<IAdminDataScope<Warehouse>> WarehouseScope { get; } = new();
        public Mock<IRequestPermissionService> Permissions { get; } = new();
        public Mock<IProductService> Products { get; } = new();
        public Mock<IMerchandiseReturnService> MerchandiseReturns { get; } = new();
        public Mock<IOrderService> Orders { get; } = new();
    }

    private static (MerchandiseReturnViewModelService service, ReturnReceiptMocks mocks) BuildForReturnReceipts(
        MerchandiseReturnReceipts receipts)
    {
        var mocks = new ReturnReceiptMocks();
        mocks.Documents.Setup(x => x.GetReturnReceipts("r1")).ReturnsAsync(receipts);
        mocks.Permissions.Setup(x => x.Authorize(PermissionSystemName.InventoryDocuments)).ReturnsAsync(true);
        var enumTranslation = new Mock<IEnumTranslationService>();
        enumTranslation.Setup(x => x.GetTranslationEnum(It.IsAny<InventoryDocumentStatus>()))
            .Returns<InventoryDocumentStatus>(status => status.ToString());
        var translation = new Mock<IRequestTranslationService>();
        translation.Setup(x => x.GetResource(It.IsAny<string>())).Returns<string>(key => key);
        mocks.Warehouses.Setup(x => x.GetAllWarehouses(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<Warehouse>());
        var workContext = new Mock<IWorkContext>();
        workContext.Setup(x => x.WorkingCurrency).Returns(new Currency());
        var contextAccessor = new Mock<IContextAccessor> { DefaultValue = DefaultValue.Mock };
        contextAccessor.Setup(x => x.WorkContext).Returns(workContext.Object);

        var service = new MerchandiseReturnViewModelService(
            mocks.Orders.Object,
            mocks.Products.Object,
            new Mock<ICustomerService>().Object,
            new Mock<IDateTimeService>().Object,
            translation.Object,
            new Mock<IMerchandiseReturnMessageProviderService>().Object,
            mocks.MerchandiseReturns.Object,
            new Mock<IPriceFormatter>().Object,
            new AddressSettings(),
            new Mock<ICountryService>().Object,
            new Mock<IAddressAttributeService>().Object,
            new Mock<IAddressAttributeParser>().Object,
            new Mock<IDownloadService>().Object,
            new OrderSettings(),
            enumTranslation.Object,
            contextAccessor.Object,
            new Mock<IAdminDataScope<MerchandiseReturn>>().Object,
            new Mock<IMerchandiseReturnWorkflowService>().Object,
            new Mock<IMerchandiseReturnLabelService>().Object,
            new Mock<IReturnShippingService>().Object,
            new Mock<ICurrencyService>().Object,
            mocks.Documents.Object,
            mocks.Warehouses.Object,
            mocks.WarehouseScope.Object,
            mocks.Permissions.Object,
            new Mock<IPermissionService>().Object,
            new Mock<IMerchandiseReturnRefundService>().Object,
            new Mock<IVendorService>().Object,
            new Mock<ILogger<MerchandiseReturnViewModelService>>().Object);
        return (service, mocks);
    }

    [TestMethod]
    public async Task PrepareReturnReceipts_QuantityLeft_OffersReceiveToStock()
    {
        var (service, _) = BuildForReturnReceipts(new MerchandiseReturnReceipts([], true, [], []));
        var model = new MerchandiseReturnModel { Id = "r1" };

        await service.PrepareReturnReceipts(model, new MerchandiseReturn());

        Assert.IsTrue(model.CanReceiveToStock);
        Assert.AreEqual(0, model.ReturnReceipts.Count);
    }

    [TestMethod]
    public async Task PrepareReturnReceipts_AllOnReceipts_ListsThemWithoutReceiveToStock()
    {
        var (service, mocks) = BuildForReturnReceipts(new MerchandiseReturnReceipts([
            new ReturnReceiptSummary("d1", "PZZ/2026/0001", InventoryDocumentStatus.Posted, "", "w1"),
            new ReturnReceiptSummary("d2", "PZZ/2026/0002", InventoryDocumentStatus.Draft, "", "")
        ], false, [], []));
        var warehouse = new Warehouse { Id = "w1" };
        mocks.Warehouses.Setup(x => x.GetWarehouseById("w1")).ReturnsAsync(warehouse);
        mocks.WarehouseScope.Setup(x => x.HasAccess(warehouse)).ReturnsAsync(true);
        var model = new MerchandiseReturnModel { Id = "r1" };

        await service.PrepareReturnReceipts(model, new MerchandiseReturn());

        Assert.IsFalse(model.CanReceiveToStock);
        Assert.AreEqual(2, model.ReturnReceipts.Count);
        Assert.AreEqual("d1", model.ReturnReceipts[0].Id);
        Assert.AreEqual("PZZ/2026/0001", model.ReturnReceipts[0].Number);
        Assert.AreEqual("Posted", model.ReturnReceipts[0].Status);
        Assert.IsTrue(model.ReturnReceipts[0].CanOpen);
        //a draft naming no warehouse yet opens, as the inventory document panel allows it
        Assert.AreEqual("Draft", model.ReturnReceipts[1].Status);
        Assert.IsTrue(model.ReturnReceipts[1].CanOpen);
    }

    [TestMethod]
    public async Task PrepareReturnReceipts_StorePanel_ReceiptOfAnotherStoreOrWarehouse_NotOpened()
    {
        var (service, mocks) = BuildForReturnReceipts(new MerchandiseReturnReceipts([
            new ReturnReceiptSummary("d1", "PZZ/2026/0001", InventoryDocumentStatus.Posted, "s2", "w2"),
            new ReturnReceiptSummary("d2", "PZZ/2026/0002", InventoryDocumentStatus.Posted, "s1", "shared"),
            new ReturnReceiptSummary("d3", "PZZ/2026/0003", InventoryDocumentStatus.Posted, "s1", "w1")
        ], false, [], []));
        mocks.WarehouseScope.Setup(x => x.GetDefaultStoreIdAsync()).ReturnsAsync("s1");
        var own = new Warehouse { Id = "w1", StoreId = "s1" };
        var shared = new Warehouse { Id = "shared", StoreId = "" };
        mocks.Warehouses.Setup(x => x.GetWarehouseById("w1")).ReturnsAsync(own);
        mocks.Warehouses.Setup(x => x.GetWarehouseById("shared")).ReturnsAsync(shared);
        mocks.WarehouseScope.Setup(x => x.HasAccess(own)).ReturnsAsync(true);
        mocks.WarehouseScope.Setup(x => x.HasAccess(shared)).ReturnsAsync(false);
        var model = new MerchandiseReturnModel { Id = "r1" };

        await service.PrepareReturnReceipts(model, new MerchandiseReturn());

        //every receipt is named, only the panel's own is a link
        CollectionAssert.AreEqual(new[] { false, false, true },
            model.ReturnReceipts.Select(x => x.CanOpen).ToArray());
    }

    [TestMethod]
    public async Task PrepareReturnReceipts_NoInventoryDocumentsPermission_NoButtonAndNoLinks()
    {
        var (service, mocks) = BuildForReturnReceipts(new MerchandiseReturnReceipts([
            new ReturnReceiptSummary("d1", "PZZ/2026/0001", InventoryDocumentStatus.Draft, "", "")
        ], true, [], []));
        mocks.Permissions.Setup(x => x.Authorize(PermissionSystemName.InventoryDocuments)).ReturnsAsync(false);
        var model = new MerchandiseReturnModel { Id = "r1" };

        await service.PrepareReturnReceipts(model, new MerchandiseReturn());

        Assert.IsFalse(model.CanReceiveToStock);
        //the receipt is still named, as plain text
        Assert.AreEqual("PZZ/2026/0001", model.ReturnReceipts.Single().Number);
        Assert.IsFalse(model.ReturnReceipts.Single().CanOpen);
    }

    private static void Usable(ReturnReceiptMocks mocks, params Warehouse[] warehouses)
    {
        mocks.Warehouses.Setup(x => x.GetAllWarehouses(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<Warehouse>(warehouses, 0, int.MaxValue));
        foreach (var warehouse in warehouses)
        {
            mocks.Warehouses.Setup(x => x.GetWarehouseById(warehouse.Id)).ReturnsAsync(warehouse);
            mocks.WarehouseScope.Setup(x => x.HasAccess(warehouse)).ReturnsAsync(warehouse.StoreId != "other");
        }
    }

    private static MerchandiseReturn DroppedOffAt(string warehouseId) => new() {
        Id = "r1",
        ReturnShipping = new MerchandiseReturnShipping {
            DropOffPoint = new ReturnDropOffPoint { WarehouseId = warehouseId }
        }
    };

    [TestMethod]
    public async Task PrepareReturnReceipts_DropOffWarehouseUsable_Preselected()
    {
        var (service, mocks) = BuildForReturnReceipts(new MerchandiseReturnReceipts([], true,
            [new ReturnReceiptLeft("item1", "p1", 2)], []));
        Usable(mocks, new Warehouse { Id = "w1", Name = "Main" }, new Warehouse { Id = "w2", Name = "Counter" });
        mocks.Products.Setup(x => x.GetProductByIdIncludeArch("p1"))
            .ReturnsAsync(new Product { Id = "p1", Name = "Mug", Sku = "MUG-1" });
        var model = new MerchandiseReturnModel { Id = "r1" };

        await service.PrepareReturnReceipts(model, DroppedOffAt("w2"));

        Assert.AreEqual("w2", model.ReceiveToStockWarehouseId);
        //the select is posted as inspection.WarehouseId, not bound to the model: the item carries the choice
        Assert.AreEqual("w2", model.AvailableReceiveToStockWarehouses.Single(x => x.Selected).Value);
        CollectionAssert.AreEqual(new[] { "", "w1", "w2" },
            model.AvailableReceiveToStockWarehouses.Select(x => x.Value).ToArray());
        var line = model.ReceiveToStockLines.Single();
        Assert.AreEqual("item1", line.ReturnItemId);
        Assert.AreEqual("p1", line.ProductId);
        Assert.AreEqual("Mug", line.ProductName);
        Assert.AreEqual("MUG-1", line.ProductSku);
        Assert.AreEqual(2, line.QuantityLeft);
    }

    [TestMethod]
    public async Task PrepareReturnReceipts_DropOffWarehouseNotUsable_AsSoldOption()
    {
        var (service, mocks) = BuildForReturnReceipts(new MerchandiseReturnReceipts([], true,
            [new ReturnReceiptLeft("item1", "p1", 2)], []));
        Usable(mocks, new Warehouse { Id = "w1" }, new Warehouse { Id = "w3", StoreId = "other" });
        var model = new MerchandiseReturnModel { Id = "r1" };

        await service.PrepareReturnReceipts(model, DroppedOffAt("w3"));

        Assert.AreEqual("", model.ReceiveToStockWarehouseId);
        Assert.AreEqual("", model.AvailableReceiveToStockWarehouses.Single(x => x.Selected).Value);
        CollectionAssert.AreEqual(new[] { "", "w1" },
            model.AvailableReceiveToStockWarehouses.Select(x => x.Value).ToArray());
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnItemModel_InspectedFromPostedReceipts()
    {
        var (service, mocks) = BuildForReturnReceipts(new MerchandiseReturnReceipts([], false, [],
            [new ReturnItemInspected("item1", 1, 1)]));
        var order = new Order {
            OrderItems = {
                new OrderItem { Id = "oi1", ProductId = "p1" }, new OrderItem { Id = "oi2", ProductId = "p1" }
            }
        };
        mocks.Orders.Setup(x => x.GetOrderById(order.Id)).ReturnsAsync(order);
        mocks.Products.Setup(x => x.GetProductByIdIncludeArch("p1")).ReturnsAsync(new Product { Id = "p1" });
        mocks.MerchandiseReturns.Setup(x => x.GetMerchandiseReturnById("r1")).ReturnsAsync(new MerchandiseReturn {
            Id = "r1", OrderId = order.Id,
            MerchandiseReturnItems = {
                new MerchandiseReturnItem { Id = "item1", OrderItemId = "oi1", Quantity = 2 },
                new MerchandiseReturnItem { Id = "item2", OrderItemId = "oi2", Quantity = 1 }
            }
        });

        var items = await service.PrepareMerchandiseReturnItemModel("r1");

        Assert.AreEqual(1, items[0].Restocked);
        Assert.AreEqual(1, items[0].Scrapped);
        Assert.IsNull(items[1].Restocked);
        Assert.IsNull(items[1].Scrapped);
    }

    [TestMethod]
    public async Task DeleteMerchandiseReturn_DeletesThroughTheWorkflow()
    {
        var (service, workflow) = BuildForUpdate();
        workflow.Setup(x => x.Delete("r1")).ReturnsAsync(MerchandiseReturnErrors.Busy);

        var error = await service.DeleteMerchandiseReturn(StoredReturn(MerchandiseReturnStatus.Rejected));

        Assert.AreEqual(MerchandiseReturnErrors.Busy, error);
        workflow.Verify(x => x.Delete("r1"), Times.Once);
    }

    // --- Return method card ----------------------------------------------------------------------

    private sealed class ReturnShippingMocks
    {
        public Mock<IPriceFormatter> PriceFormatter { get; } = new();
        public Mock<IRequestTranslationService> Translation { get; } = new();
        public Mock<IReturnShippingService> ReturnShipping { get; } = new();
        public Mock<ICurrencyService> Currency { get; } = new();
        public Mock<IMerchandiseReturnLabelService> LabelService { get; } = new();
        public Mock<IMerchandiseReturnWorkflowService> Workflow { get; } = new();
        public Mock<IShipmentTracker> Tracker { get; } = new();
        public Currency OrderCurrency { get; } = new() { CurrencyCode = "EUR" };
    }

    private static (MerchandiseReturnViewModelService service, ReturnShippingMocks mocks) BuildForReturnShipping()
    {
        var mocks = new ReturnShippingMocks();
        var orderServiceMock = new Mock<IOrderService>();
        orderServiceMock.Setup(x => x.GetOrderById("o1"))
            .ReturnsAsync(new Order { Id = "o1", CustomerCurrencyCode = "EUR" });
        var workContext = new Mock<IWorkContext>();
        var contextAccessor = new Mock<IContextAccessor> { DefaultValue = DefaultValue.Mock };
        contextAccessor.Setup(x => x.WorkContext).Returns(workContext.Object);
        var scopeMock = new Mock<IAdminDataScope<MerchandiseReturn>>();
        scopeMock.Setup(s => s.ResourceKeyPrefix).Returns("Vendor");
        mocks.Currency.Setup(x => x.GetCurrencyByCode("EUR")).ReturnsAsync(mocks.OrderCurrency);
        mocks.Translation.Setup(x => x.GetResource(It.IsAny<string>())).Returns<string>(key => key);
        var provider = new Mock<IReturnShippingProvider>();
        provider.Setup(x => x.FriendlyName).Returns("Carrier");
        provider.Setup(x => x.ShipmentTracker).Returns(mocks.Tracker.Object);
        mocks.ReturnShipping.Setup(x => x.LoadProviderBySystemName("ReturnShipping.Carrier")).Returns(provider.Object);
        mocks.Workflow.Setup(x => x.Update(It.IsAny<string>(), It.IsAny<Action<MerchandiseReturn>>()))
            .ReturnsAsync((string?)null);

        //the edit form's pickup address lists the countries and the address attributes
        var countryServiceMock = new Mock<ICountryService>();
        countryServiceMock.Setup(x => x.GetAllCountries(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new List<Country>());
        var addressAttributeServiceMock = new Mock<IAddressAttributeService>();
        addressAttributeServiceMock.Setup(x => x.GetAllAddressAttributes()).ReturnsAsync(new List<AddressAttribute>());
        addressAttributeServiceMock.Setup(x => x.GetAllAddressAttributes(It.IsAny<string>()))
            .ReturnsAsync(new List<AddressAttribute>());

        var service = new MerchandiseReturnViewModelService(
            orderServiceMock.Object,
            new Mock<IProductService>().Object,
            new Mock<ICustomerService>().Object,
            new Mock<IDateTimeService>().Object,
            mocks.Translation.Object,
            new Mock<IMerchandiseReturnMessageProviderService>().Object,
            new Mock<IMerchandiseReturnService>().Object,
            mocks.PriceFormatter.Object,
            new AddressSettings(),
            countryServiceMock.Object,
            addressAttributeServiceMock.Object,
            new Mock<IAddressAttributeParser>().Object,
            new Mock<IDownloadService>().Object,
            new OrderSettings(),
            new Mock<IEnumTranslationService>().Object,
            contextAccessor.Object,
            scopeMock.Object,
            mocks.Workflow.Object,
            mocks.LabelService.Object,
            mocks.ReturnShipping.Object,
            mocks.Currency.Object,
            new Mock<IInventoryDocumentService>().Object,
            new Mock<IWarehouseService>().Object,
            new Mock<IAdminDataScope<Warehouse>>().Object,
            new Mock<IRequestPermissionService>().Object,
            new Mock<IPermissionService>().Object,
            new Mock<IMerchandiseReturnRefundService>().Object,
            new Mock<IVendorService>().Object,
            new Mock<ILogger<MerchandiseReturnViewModelService>>().Object);
        return (service, mocks);
    }

    private static MerchandiseReturn ReturnWithShipping(ReturnLabelStatus labelStatus,
        MerchandiseReturnStatus status = MerchandiseReturnStatus.Pending)
    {
        return new MerchandiseReturn {
            Id = "r1", OrderId = "o1", MerchandiseReturnStatus = status,
            ReturnShipping = new MerchandiseReturnShipping {
                ProviderSystemName = "ReturnShipping.Carrier", OptionName = "Parcel locker",
                Cost = 10, CurrencyRate = 4.5, LabelStatus = labelStatus, LabelDownloadId = "d1",
                LabelError = "carrier down", TrackingNumber = "T1", ReturnCode = "RC",
                DropOffPoint = new ReturnDropOffPoint {
                    Name = "Locker 7",
                    Address = new Address { Address1 = "Main 1", ZipPostalCode = "00-001", City = "Town" }
                }
            }
        };
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_ReturnShipping_FillsTheCard()
    {
        var (service, mocks) = BuildForReturnShipping();
        mocks.PriceFormatter.Setup(x => x.FormatPrice(45, mocks.OrderCurrency)).Returns("45,00 EUR");
        mocks.Tracker.Setup(x => x.GetShipmentEvents("T1"))
            .ReturnsAsync(new List<ShipmentStatusEvent> { new() { EventName = "Posted", Location = "Town" } });

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(),
            ReturnWithShipping(ReturnLabelStatus.Created), false);

        var card = model.ReturnShipping;
        Assert.IsNotNull(card);
        Assert.AreEqual("Carrier", card.MethodName);
        Assert.AreEqual("Parcel locker", card.OptionName);
        //the cost in the order's currency, at the order's rate
        Assert.AreEqual("45,00 EUR", card.Cost);
        Assert.AreEqual("Locker 7, Main 1, 00-001 Town", card.DropOffPoint);
        Assert.AreEqual("T1", card.TrackingNumber);
        Assert.AreEqual("T1", card.ShownTrackingNumber);
        Assert.IsTrue(card.HasLabel);
        Assert.IsFalse(card.CanRetryLabel);
        Assert.AreEqual("Vendor.Orders.MerchandiseReturns.ReturnShipping.LabelStatus.Created", card.LabelStatus);
        Assert.AreEqual("carrier down", card.LabelError);
        Assert.AreEqual("Posted", card.TrackingEvents.Single().EventName);
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_ReturnShippingFree_CostShownFree()
    {
        var (service, _) = BuildForReturnShipping();
        var merchandiseReturn = ReturnWithShipping(ReturnLabelStatus.Created);
        Assert.IsNotNull(merchandiseReturn.ReturnShipping);
        merchandiseReturn.ReturnShipping.Cost = 0;

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(), merchandiseReturn,
            false);

        Assert.IsNotNull(model.ReturnShipping);
        Assert.AreEqual("Vendor.Orders.MerchandiseReturns.ReturnShipping.Free", model.ReturnShipping.Cost);
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_NoReturnMethod_NoCard()
    {
        var (service, _) = BuildForReturnShipping();

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(),
            new MerchandiseReturn { Id = "r1", OrderId = "o1" }, false);

        Assert.IsNull(model.ReturnShipping);
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_ListRow_AsksNoCarrier()
    {
        var (service, mocks) = BuildForReturnShipping();

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(),
            ReturnWithShipping(ReturnLabelStatus.Created), true);

        Assert.IsNull(model.ReturnShipping);
        mocks.Tracker.Verify(x => x.GetShipmentEvents(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task PrepareMerchandiseReturnModel_TrackerThrows_KeepsThePageWithoutEvents()
    {
        var (service, mocks) = BuildForReturnShipping();
        mocks.Tracker.Setup(x => x.GetShipmentEvents("T1")).ThrowsAsync(new HttpRequestException("down"));

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(),
            ReturnWithShipping(ReturnLabelStatus.Failed), false);

        Assert.IsNotNull(model.ReturnShipping);
        Assert.AreEqual(0, model.ReturnShipping.TrackingEvents.Count);
        Assert.IsTrue(model.ReturnShipping.CanRetryLabel);
        Assert.IsFalse(model.ReturnShipping.HasLabel);
    }

    [TestMethod]
    [DataRow(MerchandiseReturnStatus.Rejected)]
    [DataRow(MerchandiseReturnStatus.Cancelled)]
    [DataRow(MerchandiseReturnStatus.Received)]
    [DataRow(MerchandiseReturnStatus.Completed)]
    public async Task PrepareMerchandiseReturnModel_FailedLabelOfReturnNotWaitingForTheGoods_CannotRetry(
        MerchandiseReturnStatus status)
    {
        var (service, _) = BuildForReturnShipping();

        var model = await service.PrepareMerchandiseReturnModel(new MerchandiseReturnModel(),
            ReturnWithShipping(ReturnLabelStatus.Failed, status), false);

        Assert.IsNotNull(model.ReturnShipping);
        Assert.IsFalse(model.ReturnShipping.CanRetryLabel);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_TrackingNumberSaveRefused_DoesNotChangeStatus()
    {
        var (service, mocks) = BuildForReturnShipping();
        mocks.LabelService.Setup(x => x.UpdateShipping("r1", It.IsAny<Action<MerchandiseReturnShipping>>(),
            It.IsAny<Func<MerchandiseReturn, bool>>())).ReturnsAsync(MerchandiseReturnErrors.Busy);

        var result = await service.UpdateMerchandiseReturnModel(ReturnWithShipping(ReturnLabelStatus.Created),
            new MerchandiseReturnModel {
                Id = "r1", ChangeStatusTo = (int)MerchandiseReturnStatus.Completed,
                ReturnShipping = new MerchandiseReturnModel.ReturnShippingModel {
                    TrackingNumber = "T2", ShownTrackingNumber = "T1"
                }
            }, []);

        Assert.AreEqual(MerchandiseReturnErrors.Busy, result.Error);
        mocks.Workflow.Verify(x => x.ChangeStatus(It.IsAny<string>(), It.IsAny<MerchandiseReturnStatus>(),
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task UpdateMerchandiseReturnModel_TrackingNumberCleared_SavedAsNone()
    {
        var (service, mocks) = BuildForReturnShipping();
        Action<MerchandiseReturnShipping>? apply = null;
        mocks.LabelService.Setup(x => x.UpdateShipping("r1", It.IsAny<Action<MerchandiseReturnShipping>>(),
                It.IsAny<Func<MerchandiseReturn, bool>>()))
            .Callback<string, Action<MerchandiseReturnShipping>, Func<MerchandiseReturn, bool>>((_, a, _) => apply = a)
            .ReturnsAsync((string?)null);

        await service.UpdateMerchandiseReturnModel(ReturnWithShipping(ReturnLabelStatus.Created),
            new MerchandiseReturnModel {
                Id = "r1",
                ReturnShipping = new MerchandiseReturnModel.ReturnShippingModel {
                    TrackingNumber = "  ", ShownTrackingNumber = "T1"
                }
            }, []);

        var shipping = new MerchandiseReturnShipping { TrackingNumber = "T1" };
        Assert.IsNotNull(apply);
        apply(shipping);
        Assert.IsNull(shipping.TrackingNumber);
    }

    // --- Refund ----------------------------------------------------------------------------------

    private sealed class RefundMocks
    {
        public Mock<IMerchandiseReturnRefundService> Refunds { get; } = new();
        public Mock<IPermissionService> Permissions { get; } = new();
        public Mock<IPriceFormatter> PriceFormatter { get; } = new();
        public Mock<IRequestTranslationService> Translation { get; } = new();
    }

    private static (MerchandiseReturnViewModelService service, RefundMocks mocks) BuildForRefund()
    {
        var mocks = new RefundMocks();
        var orderServiceMock = new Mock<IOrderService>();
        orderServiceMock.Setup(x => x.GetOrderById("o1"))
            .ReturnsAsync(new Order { Id = "o1", CustomerCurrencyCode = "EUR" });
        var currencyMock = new Mock<ICurrencyService>();
        currencyMock.Setup(x => x.GetCurrencyByCode("EUR")).ReturnsAsync(new Currency { CurrencyCode = "EUR" });
        var workContext = new Mock<IWorkContext>();
        workContext.Setup(x => x.CurrentCustomer).Returns(new Customer { Email = "john@shop.com" });
        var contextAccessor = new Mock<IContextAccessor> { DefaultValue = DefaultValue.Mock };
        contextAccessor.Setup(x => x.WorkContext).Returns(workContext.Object);
        var scopeMock = new Mock<IAdminDataScope<MerchandiseReturn>>();
        scopeMock.Setup(s => s.ResourceKeyPrefix).Returns("Admin");
        mocks.Permissions.Setup(x => x.AuthorizeAction(PermissionSystemName.PaymentTransactions,
            PermissionActionName.Edit, It.IsAny<Customer>())).ReturnsAsync(true);
        mocks.PriceFormatter.Setup(x => x.FormatPrice(It.IsAny<double>(), It.IsAny<Currency>()))
            .Returns<double, Currency>((value, currency) => $"{value:0.00} {currency.CurrencyCode}");
        mocks.Translation.Setup(x => x.GetResource(It.IsAny<string>())).Returns<string>(key => key);

        var service = new MerchandiseReturnViewModelService(
            orderServiceMock.Object,
            new Mock<IProductService>().Object,
            new Mock<ICustomerService>().Object,
            new Mock<IDateTimeService>().Object,
            mocks.Translation.Object,
            new Mock<IMerchandiseReturnMessageProviderService>().Object,
            new Mock<IMerchandiseReturnService>().Object,
            mocks.PriceFormatter.Object,
            new AddressSettings(),
            new Mock<ICountryService>().Object,
            new Mock<IAddressAttributeService>().Object,
            new Mock<IAddressAttributeParser>().Object,
            new Mock<IDownloadService>().Object,
            new OrderSettings(),
            new Mock<IEnumTranslationService>().Object,
            contextAccessor.Object,
            scopeMock.Object,
            new Mock<IMerchandiseReturnWorkflowService>().Object,
            new Mock<IMerchandiseReturnLabelService>().Object,
            new Mock<IReturnShippingService>().Object,
            currencyMock.Object,
            new Mock<IInventoryDocumentService>().Object,
            new Mock<IWarehouseService>().Object,
            new Mock<IAdminDataScope<Warehouse>>().Object,
            new Mock<IRequestPermissionService>().Object,
            mocks.Permissions.Object,
            mocks.Refunds.Object,
            new Mock<IVendorService>().Object,
            new Mock<ILogger<MerchandiseReturnViewModelService>>().Object);
        return (service, mocks);
    }

    private static MerchandiseReturn ReceivedReturn()
    {
        return new MerchandiseReturn
            { Id = "r1", OrderId = "o1", MerchandiseReturnStatus = MerchandiseReturnStatus.Received };
    }

    [TestMethod]
    public async Task PrepareRefund_Received_ShowsTheQuote_WithTheFullAmountToRefund()
    {
        var (service, mocks) = BuildForRefund();
        mocks.Refunds.Setup(x => x.GetQuote(It.Is<MerchandiseReturn>(r => r.Id == "r1"), It.IsAny<Order>()))
            .ReturnsAsync(new MerchandiseReturnRefundQuote {
                ItemsAmount = 200, ReturnShippingCost = 5, Amount = 195, MaxAmount = 195, CurrencyCode = "EUR",
                CanRefundOnline = false, CanRefundOffline = true
            });
        var model = new MerchandiseReturnModel();

        await service.PrepareRefund(model, ReceivedReturn(), true);

        Assert.IsNotNull(model.Refund);
        Assert.IsFalse(model.Refund.Started);
        Assert.AreEqual("200.00 EUR", model.Refund.ItemsAmount);
        Assert.AreEqual("5.00 EUR", model.Refund.ReturnShippingCost);
        Assert.AreEqual("195.00 EUR", model.Refund.Amount);
        Assert.AreEqual("195.00 EUR", model.Refund.MaxAmount);
        Assert.AreEqual(195, model.RefundAmount);
        Assert.IsFalse(model.Refund.CanRefundOnline);
        Assert.IsTrue(model.Refund.CanRefundOffline);
        Assert.IsNull(model.Refund.Error);
    }

    [TestMethod]
    public async Task PrepareRefund_QuoteWithError_ShowsItTranslated_OffersNoButton()
    {
        var (service, mocks) = BuildForRefund();
        mocks.Refunds.Setup(x => x.GetQuote(It.Is<MerchandiseReturn>(r => r.Id == "r1"), It.IsAny<Order>()))
            .ReturnsAsync(new MerchandiseReturnRefundQuote {
                Error = MerchandiseReturnErrors.NothingToRefund, CanRefundOnline = true, CanRefundOffline = true
            });
        var model = new MerchandiseReturnModel();

        await service.PrepareRefund(model, ReceivedReturn(), true);

        Assert.IsNotNull(model.Refund);
        Assert.AreEqual("Admin." + MerchandiseReturnErrors.NothingToRefund, model.Refund.Error);
        Assert.IsFalse(model.Refund.CanRefundOnline);
        Assert.IsFalse(model.Refund.CanRefundOffline);
    }

    [TestMethod]
    public async Task PrepareRefund_WithoutTheEditActionOnPaymentTransactions_ShowsNothing()
    {
        var (service, mocks) = BuildForRefund();
        mocks.Permissions.Setup(x => x.AuthorizeAction(PermissionSystemName.PaymentTransactions,
            PermissionActionName.Edit, It.IsAny<Customer>())).ReturnsAsync(false);
        var model = new MerchandiseReturnModel();

        await service.PrepareRefund(model, ReceivedReturn(), true);

        Assert.IsNull(model.Refund);
        mocks.Refunds.Verify(x => x.GetQuote(It.IsAny<MerchandiseReturn>(), It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task PrepareRefund_RefundMade_ShownInAPanelThatRefunds_WithWhoMadeIt()
    {
        var (service, _) = BuildForRefund();
        var merchandiseReturn = ReceivedReturn();
        merchandiseReturn.MerchandiseReturnStatus = MerchandiseReturnStatus.Completed;
        merchandiseReturn.Refund = new MerchandiseReturnRefund {
            Amount = 150, RefundedBy = "john@shop.com", RefundedOnUtc = DateTime.UtcNow
        };
        var model = new MerchandiseReturnModel();

        await service.PrepareRefund(model, merchandiseReturn, true);

        Assert.IsNotNull(model.Refund);
        Assert.AreEqual("john@shop.com", model.Refund.RefundedBy);
    }

    [TestMethod]
    public async Task PrepareRefund_RefundMade_ShownInAPanelThatDoesNotRefund_WithoutWhoMadeIt()
    {
        var (service, mocks) = BuildForRefund();
        var merchandiseReturn = ReceivedReturn();
        merchandiseReturn.MerchandiseReturnStatus = MerchandiseReturnStatus.Completed;
        merchandiseReturn.Refund = new MerchandiseReturnRefund {
            ItemsAmount = 200, ReturnShippingCost = 5, Amount = 150, Offline = true, RefundedBy = "john@shop.com",
            RefundedOnUtc = DateTime.UtcNow
        };
        var model = new MerchandiseReturnModel();

        await service.PrepareRefund(model, merchandiseReturn, false);

        Assert.IsNotNull(model.Refund);
        Assert.IsTrue(model.Refund.Started);
        Assert.AreEqual("150.00 EUR", model.Refund.Amount);
        Assert.IsTrue(model.Refund.Offline);
        Assert.IsNull(model.Refund.RefundedBy);
        mocks.Refunds.Verify(x => x.GetQuote(It.IsAny<MerchandiseReturn>(), It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task RefundMerchandiseReturn_WithoutTheEditActionOnPaymentTransactions_RefundsNothing()
    {
        var (service, mocks) = BuildForRefund();
        mocks.Permissions.Setup(x => x.AuthorizeAction(PermissionSystemName.PaymentTransactions,
            PermissionActionName.Edit, It.IsAny<Customer>())).ReturnsAsync(false);

        var error = await service.RefundMerchandiseReturn(ReceivedReturn(), 100, true);

        Assert.AreEqual(MerchandiseReturnErrors.RefundNotAllowed, error);
        mocks.Refunds.Verify(x => x.Refund(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<bool>(),
            It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task RefundMerchandiseReturn_NamesTheStaffMember()
    {
        var (service, mocks) = BuildForRefund();

        await service.RefundMerchandiseReturn(ReceivedReturn(), 100, true);

        mocks.Refunds.Verify(x => x.Refund("r1", 100, true, "john@shop.com"), Times.Once);
    }

    private static MerchandiseReturn AwaitingCheck()
    {
        var merchandiseReturn = ReceivedReturn();
        merchandiseReturn.Refund = new MerchandiseReturnRefund
            { Amount = 150, OutcomeUnknown = true, CreatedOnUtc = DateTime.UtcNow };
        return merchandiseReturn;
    }

    [TestMethod]
    public async Task PrepareRefund_AwaitingCheck_OffersTheCheck_InAPanelThatRefunds()
    {
        var (service, _) = BuildForRefund();
        var model = new MerchandiseReturnModel();

        await service.PrepareRefund(model, AwaitingCheck(), true);

        Assert.IsNotNull(model.Refund);
        Assert.IsTrue(model.Refund.Started);
        Assert.IsTrue(model.Refund.AwaitsCheck);
    }

    [TestMethod]
    public async Task PrepareRefund_AwaitingCheck_NotOffered_InAPanelThatDoesNotRefund_OrWithoutTheEditAction()
    {
        var (service, mocks) = BuildForRefund();
        var vendorModel = new MerchandiseReturnModel();
        await service.PrepareRefund(vendorModel, AwaitingCheck(), false);
        mocks.Permissions.Setup(x => x.AuthorizeAction(PermissionSystemName.PaymentTransactions,
            PermissionActionName.Edit, It.IsAny<Customer>())).ReturnsAsync(false);
        var model = new MerchandiseReturnModel();

        await service.PrepareRefund(model, AwaitingCheck(), true);

        Assert.IsNotNull(vendorModel.Refund);
        Assert.IsFalse(vendorModel.Refund.AwaitsCheck);
        Assert.IsNotNull(model.Refund);
        Assert.IsTrue(model.Refund.Started);
        Assert.IsFalse(model.Refund.AwaitsCheck);
    }

    [TestMethod]
    public async Task PrepareRefund_UnderWayAndStillRunning_OffersNoCheck()
    {
        var (service, _) = BuildForRefund();
        var merchandiseReturn = ReceivedReturn();
        merchandiseReturn.Refund = new MerchandiseReturnRefund { Amount = 150, CreatedOnUtc = DateTime.UtcNow };
        var model = new MerchandiseReturnModel();

        await service.PrepareRefund(model, merchandiseReturn, true);

        Assert.IsNotNull(model.Refund);
        Assert.IsFalse(model.Refund.AwaitsCheck);
    }

    [TestMethod]
    public async Task ResolveRefund_WithoutTheEditActionOnPaymentTransactions_RecordsNothing()
    {
        var (service, mocks) = BuildForRefund();
        mocks.Permissions.Setup(x => x.AuthorizeAction(PermissionSystemName.PaymentTransactions,
            PermissionActionName.Edit, It.IsAny<Customer>())).ReturnsAsync(false);

        var error = await service.ResolveRefund(AwaitingCheck(), true);

        Assert.AreEqual(MerchandiseReturnErrors.RefundNotAllowed, error);
        mocks.Refunds.Verify(x => x.ResolveRefund(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ResolveRefund_NamesTheStaffMember()
    {
        var (service, mocks) = BuildForRefund();

        await service.ResolveRefund(AwaitingCheck(), false);

        mocks.Refunds.Verify(x => x.ResolveRefund("r1", false, "john@shop.com"), Times.Once);
    }

    [TestMethod]
    [DataRow(DownloadType.MerchandiseReturn, "mr1", true)]
    [DataRow(DownloadType.MerchandiseReturn, "mr2", false)]
    [DataRow(DownloadType.Order, "mr1", false)]
    public async Task InsertMerchandiseReturnNote_SavesOnlyAFileUploadedForThisReturn(DownloadType type,
        string referenceId, bool saved)
    {
        var downloads = new Mock<IDownloadService>();
        downloads.Setup(d => d.GetDownloadById("d1"))
            .ReturnsAsync(new Download { DownloadType = type, ReferenceId = referenceId });
        var returns = new Mock<IMerchandiseReturnService>();
        var service = Build(new Mock<ICustomerService>().Object, new Mock<IContextAccessor>().Object,
            downloads.Object, returns.Object);

        var result = await service.InsertMerchandiseReturnNote(new MerchandiseReturn { Id = "mr1" }, new Order(),
            "d1", false, "msg");

        Assert.AreEqual(saved, result);
        returns.Verify(r => r.InsertMerchandiseReturnNote(It.IsAny<MerchandiseReturnNote>()),
            saved ? Times.Once() : Times.Never());
    }
}

