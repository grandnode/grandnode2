using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Addresses;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.ExportImport;
using Grand.Business.Core.Interfaces.Marketing.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Domain;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Domain.Permissions;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Web.AdminShared.Controllers;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.Common.DataSource;
using Grand.Web.AdminShared.Models.Customers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Linq.Expressions;

namespace Grand.Web.Admin.Tests.Controllers;

[TestClass]
public class BaseCustomerManagementControllerTests
{
    private class TestManagementController(
        ICustomerService customerService, ICustomerViewModelService customerViewModelService,
        ICustomerManagerService customerManagerService, ICustomerProductService customerProductService,
        IProductReviewService productReviewService, IProductReviewViewModelService productReviewViewModelService,
        IProductViewModelService productViewModelService, ICustomerAttributeParser customerAttributeParser,
        ICustomerAttributeService customerAttributeService, IAddressAttributeParser addressAttributeParser,
        IAddressAttributeService addressAttributeService, IMessageProviderService messageProviderService,
        IGroupService groupService, ITranslationService translationService, IContextAccessor contextAccessor,
        CustomerSettings customerSettings, IAdminDataScope<Customer> scope,
        IPermissionService permissionService, IExportManager<Customer> exportManager)
        : BaseCustomerManagementController(customerService, customerViewModelService, customerManagerService,
            customerProductService, productReviewService, productReviewViewModelService, productViewModelService,
            customerAttributeParser, customerAttributeService, addressAttributeParser, addressAttributeService,
            messageProviderService, groupService, translationService, contextAccessor, customerSettings, scope,
            permissionService, exportManager)
    {
        public void CheckTwoFactorEnabledWarningPublic(Customer existingCustomer, CustomerModel model) =>
            CheckTwoFactorEnabledWarning(existingCustomer, model);
    }

    private TestManagementController _controller;
    private Mock<ICustomerService> _customerServiceMock;
    private Mock<IGroupService> _groupServiceMock;
    private Mock<IPermissionService> _permissionServiceMock;
    private Mock<IContextAccessor> _contextAccessorMock;
    private Mock<ICustomerViewModelService> _customerViewModelServiceMock;
    private Mock<IAdminDataScope<Customer>> _scopeMock;
    private Mock<IExportManager<Customer>> _exportManagerMock;

    [TestInitialize]
    public void Setup()
    {
        _customerServiceMock = new Mock<ICustomerService>();
        _groupServiceMock = new Mock<IGroupService>();
        _permissionServiceMock = new Mock<IPermissionService>();
        _contextAccessorMock = new Mock<IContextAccessor>();
        var workContextMock = new Mock<IWorkContext>();
        workContextMock.Setup(w => w.CurrentCustomer).Returns(new Customer { Id = "admin-self" });
        _contextAccessorMock.Setup(c => c.WorkContext).Returns(workContextMock.Object);

        _customerViewModelServiceMock = new Mock<ICustomerViewModelService>();
        _scopeMock = new Mock<IAdminDataScope<Customer>>();
        _scopeMock.Setup(s => s.HasAccess(It.IsAny<Customer>())).ReturnsAsync(true);
        _exportManagerMock = new Mock<IExportManager<Customer>>();
        var translationServiceMock = new Mock<ITranslationService>();
        translationServiceMock.Setup(t => t.GetResource(It.IsAny<string>())).Returns("resource");

        _controller = new TestManagementController(_customerServiceMock.Object,
            _customerViewModelServiceMock.Object, new Mock<ICustomerManagerService>().Object,
            new Mock<ICustomerProductService>().Object, new Mock<IProductReviewService>().Object,
            new Mock<IProductReviewViewModelService>().Object, new Mock<IProductViewModelService>().Object,
            new Mock<ICustomerAttributeParser>().Object, new Mock<ICustomerAttributeService>().Object,
            new Mock<IAddressAttributeParser>().Object, new Mock<IAddressAttributeService>().Object,
            new Mock<IMessageProviderService>().Object, _groupServiceMock.Object, translationServiceMock.Object,
            _contextAccessorMock.Object, new CustomerSettings(), _scopeMock.Object,
            _permissionServiceMock.Object, _exportManagerMock.Object);

        var httpContext = new DefaultHttpContext();
        var loggerFactoryMock = new Mock<ILoggerFactory>();
        loggerFactoryMock.Setup(l => l.CreateLogger(It.IsAny<string>())).Returns(new Mock<ILogger>().Object);
        var urlHelperFactoryMock = new Mock<IUrlHelperFactory>();
        urlHelperFactoryMock.Setup(f => f.GetUrlHelper(It.IsAny<ActionContext>())).Returns(new Mock<IUrlHelper>().Object);
        var requestServicesMock = new Mock<IServiceProvider>();
        requestServicesMock.Setup(s => s.GetService(typeof(ILoggerFactory))).Returns(loggerFactoryMock.Object);
        requestServicesMock.Setup(s => s.GetService(typeof(IUrlHelperFactory))).Returns(urlHelperFactoryMock.Object);
        httpContext.RequestServices = requestServicesMock.Object;
        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        _controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
    }

    [TestMethod]
    public async Task Impersonate_NoPermission_ErrorsAndRedirectsToEdit_NoUserFieldUpdate()
    {
        var target = new Customer { Id = "c1" };
        _customerServiceMock.Setup(s => s.GetCustomerById("c1")).ReturnsAsync(target);
        _permissionServiceMock.Setup(p => p.Authorize(StandardPermission.AllowCustomerImpersonation)).ReturnsAsync(false);

        var result = await _controller.Impersonate("c1");

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("Edit", redirect.ActionName);
        _customerServiceMock.Verify(s => s.UpdateUserField(It.IsAny<Customer>(),
            SystemCustomerFieldNames.ImpersonatedCustomerId, It.IsAny<object>()), Times.Never);
    }

    [TestMethod]
    public async Task Impersonate_NonAdminImpersonatingAdmin_Denied()
    {
        var target = new Customer { Id = "c1" };
        _customerServiceMock.Setup(s => s.GetCustomerById("c1")).ReturnsAsync(target);
        _permissionServiceMock.Setup(p => p.Authorize(StandardPermission.AllowCustomerImpersonation)).ReturnsAsync(true);
        _groupServiceMock.Setup(g => g.IsAdmin(It.Is<Customer>(c => c.Id == "admin-self"))).ReturnsAsync(false);
        _groupServiceMock.Setup(g => g.IsAdmin(target)).ReturnsAsync(true);

        var result = await _controller.Impersonate("c1");

        var redirect = result as RedirectToActionResult;
        Assert.IsNotNull(redirect);
        Assert.AreEqual("Edit", redirect.ActionName);
        _customerServiceMock.Verify(s => s.UpdateUserField(It.IsAny<Customer>(),
            SystemCustomerFieldNames.ImpersonatedCustomerId, It.IsAny<object>()), Times.Never);
    }

    private void GivenCustomers(params Customer[] customers) =>
        _customerServiceMock.Setup(s => s.GetCustomersByIds(It.IsAny<string[]>())).ReturnsAsync(customers.ToList());

    [TestMethod]
    public async Task DeleteSelected_ScopeDenies_OnlyCustomersInScopeAreDeleted()
    {
        var owned = new Customer { Id = "owned" };
        var foreign = new Customer { Id = "foreign" };
        GivenCustomers(owned, foreign);
        _scopeMock.Setup(s => s.HasAccess(foreign)).ReturnsAsync(false);

        await _controller.DeleteSelected(["owned", "foreign"]);

        _customerViewModelServiceMock.Verify(
            s => s.DeleteSelected(It.Is<List<string>>(ids => ids.Count == 1 && ids[0] == "owned")), Times.Once);
    }

    [TestMethod]
    public async Task DeleteSelected_AllOutOfScope_DoesNotDelete()
    {
        var foreign = new Customer { Id = "foreign" };
        GivenCustomers(foreign);
        _scopeMock.Setup(s => s.HasAccess(foreign)).ReturnsAsync(false);

        await _controller.DeleteSelected(["foreign"]);

        _customerViewModelServiceMock.Verify(s => s.DeleteSelected(It.IsAny<IEnumerable<string>>()), Times.Never);
    }

    [TestMethod]
    public async Task DeleteSelected_NonAdminCaller_SkipsAdministrators()
    {
        var plain = new Customer { Id = "plain" };
        var admin = new Customer { Id = "admin" };
        GivenCustomers(plain, admin);
        _groupServiceMock.Setup(g => g.IsAdmin(It.Is<Customer>(c => c.Id == "admin-self"))).ReturnsAsync(false);
        _groupServiceMock.Setup(g => g.IsAdmin(admin)).ReturnsAsync(true);

        await _controller.DeleteSelected(["plain", "admin"]);

        _customerViewModelServiceMock.Verify(
            s => s.DeleteSelected(It.Is<List<string>>(ids => ids.Count == 1 && ids[0] == "plain")), Times.Once);
    }

    [TestMethod]
    public async Task DeleteSelected_AdminCaller_DeletesAdministratorsToo()
    {
        var plain = new Customer { Id = "plain" };
        var admin = new Customer { Id = "admin" };
        GivenCustomers(plain, admin);
        _groupServiceMock.Setup(g => g.IsAdmin(It.IsAny<Customer>())).ReturnsAsync(true);

        await _controller.DeleteSelected(["plain", "admin"]);

        _customerViewModelServiceMock.Verify(
            s => s.DeleteSelected(It.Is<List<string>>(ids => ids.Count == 2)), Times.Once);
    }

    [TestMethod]
    public async Task ExportExcelSelected_ScopeDenies_ExcludesCustomerFromExport()
    {
        var owned = new Customer { Id = "owned" };
        var foreign = new Customer { Id = "foreign" };
        GivenCustomers(owned, foreign);
        _scopeMock.Setup(s => s.HasAccess(foreign)).ReturnsAsync(false);

        await _controller.ExportExcelSelected("owned,foreign");

        _exportManagerMock.Verify(e => e.Export(
            It.Is<IEnumerable<Customer>>(c => c.Count() == 1 && c.Single().Id == "owned")), Times.Once);
    }

    [TestMethod]
    public async Task ExportExcelSelected_NonAdminCaller_ExcludesAdministrators()
    {
        var plain = new Customer { Id = "plain" };
        var admin = new Customer { Id = "admin" };
        GivenCustomers(plain, admin);
        _groupServiceMock.Setup(g => g.IsAdmin(It.Is<Customer>(c => c.Id == "admin-self"))).ReturnsAsync(false);
        _groupServiceMock.Setup(g => g.IsAdmin(admin)).ReturnsAsync(true);

        await _controller.ExportExcelSelected("plain,admin");

        _exportManagerMock.Verify(e => e.Export(
            It.Is<IEnumerable<Customer>>(c => c.Count() == 1 && c.Single().Id == "plain")), Times.Once);
    }

    private void GivenAllCustomers(params Customer[] customers) =>
        _customerServiceMock.Setup(s => s.GetAllCustomers(It.IsAny<DateTime?>(), It.IsAny<DateTime?>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string[]>(), It.IsAny<string[]>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<ShoppingCartType?>(), It.IsAny<int>(),
                It.IsAny<int>(), It.IsAny<Expression<Func<Customer, object>>>()))
            .ReturnsAsync(new PagedList<Customer>(customers, 0, int.MaxValue));

    [TestMethod]
    public async Task ExportExcelAll_NonAdminCaller_ExcludesAdministrators()
    {
        var plain = new Customer { Id = "plain" };
        var admin = new Customer { Id = "admin" };
        GivenAllCustomers(plain, admin);
        _groupServiceMock.Setup(g => g.IsAdmin(It.Is<Customer>(c => c.Id == "admin-self"))).ReturnsAsync(false);
        _groupServiceMock.Setup(g => g.IsAdmin(admin)).ReturnsAsync(true);

        await _controller.ExportExcelAll(new CustomerListModel());

        _exportManagerMock.Verify(e => e.Export(
            It.Is<IEnumerable<Customer>>(c => c.Count() == 1 && c.Single().Id == "plain")), Times.Once);
    }

    [TestMethod]
    public async Task ExportExcelAll_AdminCaller_ExportsAdministratorsToo()
    {
        GivenAllCustomers(new Customer { Id = "plain" }, new Customer { Id = "admin" });
        _groupServiceMock.Setup(g => g.IsAdmin(It.IsAny<Customer>())).ReturnsAsync(true);

        await _controller.ExportExcelAll(new CustomerListModel());

        _exportManagerMock.Verify(e => e.Export(
            It.Is<IEnumerable<Customer>>(c => c.Count() == 2)), Times.Once);
    }

    [TestMethod]
    public void CheckTwoFactorEnabledWarning_CreateTime_NoExistingCustomer_WarnsIfEnabling()
    {
        var model = new CustomerModel { TwoFactorEnabled = true };

        _controller.CheckTwoFactorEnabledWarningPublic(null, model);

        Assert.IsTrue(_controller.TempData.ContainsKey("grand.notifications.Warning"));
    }

    [TestMethod]
    public void CheckTwoFactorEnabledWarning_EditTime_AlreadyEnabled_NoWarning()
    {
        var existing = new Customer();
        existing.UserFields.Add(new Grand.Domain.Common.UserField
            { Key = SystemCustomerFieldNames.TwoFactorEnabled, Value = "true", StoreId = "" });
        var model = new CustomerModel { TwoFactorEnabled = true };

        _controller.CheckTwoFactorEnabledWarningPublic(existing, model);

        Assert.IsFalse(_controller.TempData.ContainsKey("grand.notifications.Warning"));
    }

    [TestMethod]
    public async Task ContactFormList_CustomerOutOfScope_ReturnsEmpty()
    {
        var foreign = new Customer { Id = "foreign" };
        _customerServiceMock.Setup(s => s.GetCustomerById("foreign")).ReturnsAsync(foreign);
        _scopeMock.Setup(s => s.HasAccess(foreign)).ReturnsAsync(false);

        var result = await _controller.ContactFormList(new DataSourceRequest { Page = 1, PageSize = 10 }, "foreign");

        Assert.AreEqual(0, ((result as JsonResult)?.Value as DataSourceResult)?.Total);
        _customerViewModelServiceMock.Verify(
            v => v.PrepareContactFormModel(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }
}
