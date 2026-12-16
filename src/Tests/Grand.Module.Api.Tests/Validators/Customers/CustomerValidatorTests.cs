using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Customers;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Validators;
using Grand.Module.Api.DTOs.Customers;
using Grand.Module.Api.Validators.Customers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Module.Api.Tests.Validators.Customers;

[TestClass]
public class CustomerValidatorTests
{
    private const string AdministratorsMessage =
        "Only administrators can assign role 'Administrators' or change an administrator";
    private const string StoreMessage = "Api.Customers.Customer.Fields.StoreId.NotExists";

    private readonly Customer _current = new() { Id = "staff" };
    private readonly CustomerConfig _customerConfig = new();
    private Mock<ICustomerService> _customerService;
    private Mock<IGroupService> _groupService;

    [TestInitialize]
    public void Init()
    {
        _customerService = new Mock<ICustomerService>();
        _groupService = new Mock<IGroupService>();
        _groupService.Setup(g => g.GetCustomerGroupBySystemName(SystemCustomerGroupNames.Administrators))
            .ReturnsAsync(new CustomerGroup { Id = "admins", SystemName = SystemCustomerGroupNames.Administrators });
    }

    private CustomerValidator Validator()
    {
        var storeService = new Mock<IStoreService>();
        storeService.Setup(s => s.GetStoreById("s1")).ReturnsAsync(new Store { Id = "s1" });
        var contextAccessor = new Mock<IContextAccessor> { DefaultValue = DefaultValue.Mock };
        contextAccessor.Setup(c => c.WorkContext.CurrentCustomer).Returns(_current);
        var translationService = new Mock<ITranslationService>();
        translationService.Setup(t => t.GetResource(It.IsAny<string>())).Returns<string>(key => key);

        return new CustomerValidator(new List<IValidatorConsumer<CustomerDto>>(), translationService.Object,
            Mock.Of<ICountryService>(), _customerService.Object, storeService.Object, new CustomerSettings(),
            contextAccessor.Object, _groupService.Object, _customerConfig);
    }

    private async Task<bool> Refused(CustomerDto dto, string message) =>
        (await Validator().ValidateAsync(dto)).Errors.Any(e => e.ErrorMessage == message);

    [TestMethod]
    public async Task NonAdministrator_GivesTheAdministratorRole_Refused()
    {
        Assert.IsTrue(await Refused(new CustomerDto { StoreId = "s1", Groups = ["admins"] }, AdministratorsMessage));
    }

    [TestMethod]
    public async Task NonAdministrator_ChangesAnAdministrator_Refused()
    {
        var admin = new Customer { Id = "c1" };
        _customerService.Setup(c => c.GetCustomerById("c1")).ReturnsAsync(admin);
        _groupService.Setup(g => g.IsAdmin(admin)).ReturnsAsync(true);

        Assert.IsTrue(await Refused(new CustomerDto { Id = "c1", StoreId = "s1", Groups = ["registered"] },
            AdministratorsMessage));
    }

    [TestMethod]
    public async Task NonAdministrator_ChangesAnotherCustomer_Allowed()
    {
        _customerService.Setup(c => c.GetCustomerById("c1")).ReturnsAsync(new Customer { Id = "c1" });

        var result = await Validator().ValidateAsync(new CustomerDto { Id = "c1", StoreId = "s1", Groups = ["registered"] });

        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task NonAdministrator_GroupsNull_Allowed()
    {
        var result = await Validator().ValidateAsync(new CustomerDto { Id = "c1", StoreId = "s1", Groups = null });

        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task Administrator_GivesTheAdministratorRole_Allowed()
    {
        _groupService.Setup(g => g.IsAdmin(_current)).ReturnsAsync(true);

        Assert.IsFalse(await Refused(new CustomerDto { StoreId = "s1", Groups = ["admins"] }, AdministratorsMessage));
    }

    [TestMethod]
    public async Task NonAdministrator_CustomerWithoutStore_Refused()
    {
        Assert.IsTrue(await Refused(new CustomerDto { Id = "c1" }, StoreMessage));
    }

    [TestMethod]
    public async Task Administrator_CustomerWithoutStore_Allowed()
    {
        _groupService.Setup(g => g.IsAdmin(_current)).ReturnsAsync(true);

        Assert.IsFalse(await Refused(new CustomerDto { Id = "c1" }, StoreMessage));
    }

    [TestMethod]
    public async Task WithoutPerStoreIdentity_EmailLookedUpAcrossStores()
    {
        await Validator().ValidateAsync(new CustomerDto { Id = "c1", Email = "a@shop.test", StoreId = "s1" });

        _customerService.Verify(c => c.GetCustomerByEmail("a@shop.test", ""), Times.Once);
    }

    [TestMethod]
    public async Task WithPerStoreIdentity_EmailLookedUpInTheCustomersStore()
    {
        _customerConfig.RegisterCustomersPerStore = true;

        await Validator().ValidateAsync(new CustomerDto { Id = "c1", Email = "a@shop.test", StoreId = "s1" });

        _customerService.Verify(c => c.GetCustomerByEmail("a@shop.test", "s1"), Times.Once);
    }
}
