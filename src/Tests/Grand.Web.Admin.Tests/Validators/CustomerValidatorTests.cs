using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain;
using Grand.Domain.Customers;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Customers;
using Grand.Web.AdminShared.Validators.Customers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Grand.Web.Common.Localization;

namespace Grand.Web.Admin.Tests.Validators;

[TestClass]
public class CustomerValidatorTests
{
    private const string CurrentStoreId = "store-current";
    private const string StaffStoreId = "store-staff";
    private const string RequiredMessage = "Admin.Customers.Customers.Fields.Store.Required";
    private const string MustBeCurrentStoreMessage = "Admin.Customers.Customers.Fields.Store.MustBeCurrentStore";
    private const string EmailRequiredMessage = "Admin.Customers.Customers.Fields.Email.Required";

    private Mock<ICustomerService> _customerServiceMock;
    private readonly CustomerSettings _customerSettings = new();
    private Mock<IGroupService> _groupServiceMock;
    private Mock<IAdminDataScope<Customer>> _scopeMock;
    private CustomerValidator _validator;

    public CustomerValidatorTests()
    {
        var translationServiceMock = new Mock<IRequestTranslationService>();
        translationServiceMock.Setup(t => t.GetResource(It.IsAny<string>())).Returns<string>(k => k);

        _customerServiceMock = new Mock<ICustomerService>();
        _groupServiceMock = new Mock<IGroupService>();
        _groupServiceMock
            .Setup(g => g.GetAllCustomerGroups(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<bool>()))
            .ReturnsAsync(new PagedList<CustomerGroup>());

        var workContextMock = new Mock<IWorkContext>();
        workContextMock.Setup(w => w.CurrentCustomer).Returns(new Customer { StaffStoreId = StaffStoreId });
        var storeContextMock = new Mock<IStoreContext>();
        storeContextMock.Setup(s => s.CurrentStore).Returns(new Store { Id = CurrentStoreId });
        var contextAccessorMock = new Mock<IContextAccessor>();
        contextAccessorMock.Setup(c => c.WorkContext).Returns(workContextMock.Object);
        contextAccessorMock.Setup(c => c.StoreContext).Returns(storeContextMock.Object);

        //the Admin panel has no default store; see StorePanel() for the Store panel
        _scopeMock = new Mock<IAdminDataScope<Customer>>();

        _validator = new CustomerValidator(
            new List<IValidatorConsumer<CustomerModel>>(),
            translationServiceMock.Object,
            new Mock<ICountryService>().Object,
            contextAccessorMock.Object,
            _customerServiceMock.Object,
            _groupServiceMock.Object,
            _customerSettings,
            new CustomerConfig(),
            _scopeMock.Object);
    }

    private static CustomerModel BuildModel(string storeId) =>
        new() { Id = "customer-1", Email = "customer@example.com", StoreId = storeId };

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public async Task Email_Empty_GuestWithoutEmail_IsAccepted(string email)
    {
        _customerServiceMock.Setup(c => c.GetCustomerById("customer-1"))
            .ReturnsAsync(new Customer { Id = "customer-1", Email = null });

        var result = await _validator.ValidateAsync(new CustomerModel { Id = "customer-1", Email = email, StoreId = CurrentStoreId });

        Assert.IsFalse(result.Errors.Any(e => e.PropertyName == nameof(CustomerModel.Email)));
    }

    [TestMethod]
    public async Task Email_Empty_GuestBecomingRegistered_ReportsRequired()
    {
        _customerServiceMock.Setup(c => c.GetCustomerById("customer-1"))
            .ReturnsAsync(new Customer { Id = "customer-1", Email = null });
        _groupServiceMock.Setup(g => g.GetCustomerGroupBySystemName(SystemCustomerGroupNames.Registered))
            .ReturnsAsync(new CustomerGroup { Id = "group-registered" });

        var result = await _validator.ValidateAsync(new CustomerModel {
            Id = "customer-1", StoreId = CurrentStoreId, CustomerGroups = ["group-registered"]
        });

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == EmailRequiredMessage));
    }

    [TestMethod]
    public async Task Email_Invalid_GuestWithoutEmail_IsStillChecked()
    {
        _customerServiceMock.Setup(c => c.GetCustomerById("customer-1"))
            .ReturnsAsync(new Customer { Id = "customer-1", Email = null });

        var result = await _validator.ValidateAsync(new CustomerModel { Id = "customer-1", Email = "not-an-email", StoreId = CurrentStoreId });

        Assert.IsTrue(result.Errors.Any(e => e.PropertyName == nameof(CustomerModel.Email)));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public async Task Email_Cleared_RegisteredCustomer_ReportsRequired(string email)
    {
        _customerServiceMock.Setup(c => c.GetCustomerById("customer-1"))
            .ReturnsAsync(new Customer { Id = "customer-1", Email = "customer@example.com" });

        var result = await _validator.ValidateAsync(new CustomerModel { Id = "customer-1", Email = email, StoreId = CurrentStoreId });

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == EmailRequiredMessage));
    }

    [TestMethod]
    public async Task Email_Empty_NewCustomer_ReportsRequired()
    {
        var result = await _validator.ValidateAsync(new CustomerModel { StoreId = CurrentStoreId });

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == EmailRequiredMessage));
    }

    [TestMethod]
    public async Task Email_Changed_IsStillCheckedForDuplicates()
    {
        _customerServiceMock.Setup(c => c.GetCustomerById("customer-1"))
            .ReturnsAsync(new Customer { Id = "customer-1", Email = "customer@example.com" });
        _customerServiceMock.Setup(c => c.GetCustomerByEmail("taken@example.com", It.IsAny<string>()))
            .ReturnsAsync(new Customer { Id = "customer-2", Email = "taken@example.com" });

        var result = await _validator.ValidateAsync(new CustomerModel { Id = "customer-1", Email = "taken@example.com", StoreId = CurrentStoreId });

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == "Account.EmailUsernameErrors.EmailAlreadyExists"));
    }

    [TestMethod]
    public async Task StoreId_Empty_FailsRequired()
    {
        var result = await _validator.ValidateAsync(BuildModel(string.Empty));

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == RequiredMessage));
    }

    [TestMethod]
    public async Task StoreId_Empty_Admin_DoesNotFailRequired()
    {
        //an administrator may manage a store-independent (storeless) account
        _groupServiceMock.Setup(g => g.IsAdmin(It.IsAny<Customer>())).ReturnsAsync(true);

        var result = await _validator.ValidateAsync(BuildModel(string.Empty));

        Assert.IsFalse(result.Errors.Any(e => e.ErrorMessage == RequiredMessage));
    }

    [TestMethod]
    public async Task StoreManager_WrongStore_Fails()
    {
        _groupServiceMock.Setup(g => g.IsStoreManager(It.IsAny<Customer>())).ReturnsAsync(true);

        var result = await _validator.ValidateAsync(BuildModel("store-other"));

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == MustBeCurrentStoreMessage));
    }

    [TestMethod]
    public async Task StoreManager_OwnStore_Passes_WhateverStoreIsBeingBrowsed()
    {
        _groupServiceMock.Setup(g => g.IsStoreManager(It.IsAny<Customer>())).ReturnsAsync(true);

        var result = await _validator.ValidateAsync(BuildModel(StaffStoreId));

        Assert.IsFalse(result.Errors.Any(e => e.ErrorMessage == MustBeCurrentStoreMessage));
    }

    [TestMethod]
    public async Task StoreManager_BrowsedStoreThatIsNotHisOwn_Fails()
    {
        _groupServiceMock.Setup(g => g.IsStoreManager(It.IsAny<Customer>())).ReturnsAsync(true);

        var result = await _validator.ValidateAsync(BuildModel(CurrentStoreId));

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == MustBeCurrentStoreMessage));
    }

    private void StorePanel() =>
        _scopeMock.Setup(s => s.GetDefaultStoreIdAsync()).ReturnsAsync(StaffStoreId);

    [TestMethod]
    public async Task StorePanel_Create_ChecksEmailInTheStoreTheCustomerIsSavedTo()
    {
        StorePanel();
        _customerServiceMock.Setup(c => c.GetCustomerByEmail("taken@example.com", StaffStoreId))
            .ReturnsAsync(new Customer { Id = "customer-2" });

        var result = await _validator.ValidateAsync(
            new CustomerModel { Email = "taken@example.com", StoreId = "store-other" });

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == "Email is already registered"));
        _customerServiceMock.Verify(c => c.GetCustomerByEmail("taken@example.com", "store-other"), Times.Never);
    }

    [TestMethod]
    public async Task StorePanel_Edit_ChecksEmailInTheStoreTheCustomerIsSavedTo()
    {
        StorePanel();
        _customerServiceMock.Setup(c => c.GetCustomerById("customer-1"))
            .ReturnsAsync(new Customer { Id = "customer-1", Email = "customer@example.com" });
        _customerServiceMock.Setup(c => c.GetCustomerByEmail("taken@example.com", StaffStoreId))
            .ReturnsAsync(new Customer { Id = "customer-2" });

        var result = await _validator.ValidateAsync(
            new CustomerModel { Id = "customer-1", Email = "taken@example.com", StoreId = "store-other" });

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == "Account.EmailUsernameErrors.EmailAlreadyExists"));
        _customerServiceMock.Verify(c => c.GetCustomerByEmail("taken@example.com", "store-other"), Times.Never);
    }

    [TestMethod]
    [DataRow(null, "Username is already registered")]
    [DataRow("customer-1", "The username is already in use")]
    public async Task StorePanel_ChecksUsernameInTheStoreTheCustomerIsSavedTo(string id, string expected)
    {
        StorePanel();
        _customerSettings.UsernamesEnabled = true;
        _customerServiceMock.Setup(c => c.GetCustomerById("customer-1"))
            .ReturnsAsync(new Customer { Id = "customer-1", Email = "customer@example.com" });
        _customerServiceMock.Setup(c => c.GetCustomerByUsername("taken", StaffStoreId))
            .ReturnsAsync(new Customer { Id = "customer-2" });

        var result = await _validator.ValidateAsync(new CustomerModel {
            Id = id, Email = "customer@example.com", Username = "taken", StoreId = "store-other"
        });

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == expected));
    }

    [TestMethod]
    public async Task AdminPanel_Create_ChecksEmailInTheSelectedStore()
    {
        _customerServiceMock.Setup(c => c.GetCustomerByEmail("taken@example.com", "store-other"))
            .ReturnsAsync(new Customer { Id = "customer-2" });

        var result = await _validator.ValidateAsync(
            new CustomerModel { Email = "taken@example.com", StoreId = "store-other" });

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == "Email is already registered"));
    }

    [TestMethod]
    public async Task NonStoreManager_AnyStore_Passes()
    {
        _groupServiceMock.Setup(g => g.IsStoreManager(It.IsAny<Customer>())).ReturnsAsync(false);

        var result = await _validator.ValidateAsync(BuildModel("store-other"));

        Assert.IsFalse(result.Errors.Any(e => e.ErrorMessage == MustBeCurrentStoreMessage));
    }

    private const string RemoveAdminMessage = "Only administrators can remove role 'Administrators'";

    private void TargetIsAdministrator()
    {
        _customerServiceMock.Setup(c => c.GetCustomerById("customer-1"))
            .ReturnsAsync(new Customer { Id = "customer-1", Email = "customer@example.com" });
        _groupServiceMock.Setup(g => g.IsAdmin(It.Is<Customer>(c => c.Id == "customer-1"))).ReturnsAsync(true);
    }

    [TestMethod]
    public async Task AdministratorRoleRemoved_ByNonAdministrator_Refused()
    {
        TargetIsAdministrator();

        var result = await _validator.ValidateAsync(BuildModel(CurrentStoreId));

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == RemoveAdminMessage));
    }

    [TestMethod]
    public async Task AdministratorRoleRemoved_ByAdministrator_Allowed()
    {
        TargetIsAdministrator();
        _groupServiceMock.Setup(g => g.IsAdmin(It.Is<Customer>(c => c.Id != "customer-1"))).ReturnsAsync(true);

        var result = await _validator.ValidateAsync(BuildModel(CurrentStoreId));

        Assert.IsFalse(result.Errors.Any(e => e.ErrorMessage == RemoveAdminMessage));
    }

    [TestMethod]
    public async Task NonAdministratorEdited_ByNonAdministrator_NotAffected()
    {
        _customerServiceMock.Setup(c => c.GetCustomerById("customer-1"))
            .ReturnsAsync(new Customer { Id = "customer-1", Email = "customer@example.com" });

        var result = await _validator.ValidateAsync(BuildModel(CurrentStoreId));

        Assert.IsFalse(result.Errors.Any(e => e.ErrorMessage == RemoveAdminMessage));
    }
}

