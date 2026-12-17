using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Customers;
using Grand.Web.AdminShared.Validators.Customers;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

#pragma warning disable CS0618 //API users stay supported until removed

namespace Grand.Web.Admin.Tests.Validators;

[TestClass]
public class UserApiValidatorTests
{
    private const string Registered = "Admin.System.UserApi.Email.Registered";
    private Mock<IRequestTranslationService> _translations = null!;
    private Mock<ICustomerService> _customers = null!;
    private Mock<IUserApiService> _users = null!;
    private Mock<IGroupService> _groups = null!;
    private Mock<IContextAccessor> _context = null!;
    private readonly Customer _admin = new() { Id = "admin", Active = true };
    private readonly Customer _staff = new() { Id = "staff", Active = true };

    public UserApiValidatorTests()
    {
        _translations = new Mock<IRequestTranslationService>();
        _translations.Setup(t => t.GetResource(It.IsAny<string>())).Returns((string key) => key);
        _customers = new Mock<ICustomerService>();
        _customers.Setup(x => x.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new Customer { Active = true });
        _users = new Mock<IUserApiService>();
        _customers.Setup(x => x.GetCustomerByEmail("boss@shop.com", It.IsAny<string>())).ReturnsAsync(_admin);
        _users.Setup(x => x.GetUserByEmail("taken@shop.com")).ReturnsAsync(new UserApi { Id = "u1" });
        _users.Setup(x => x.GetUserById("u1")).ReturnsAsync(new UserApi { Id = "u1", Email = "taken@shop.com" });
        _groups = new Mock<IGroupService>();
        _groups.Setup(x => x.IsAdmin(_admin)).ReturnsAsync(true);
        _context = new Mock<IContextAccessor>();
        _context.Setup(x => x.WorkContext.CurrentCustomer).Returns(_staff);
    }

    private UserApiCreateValidator CreateValidator() =>
        new(new List<IValidatorConsumer<UserApiCreateModel>>(), _translations.Object, _customers.Object, _users.Object,
            _groups.Object, _context.Object);

    private UserApiValidator EditValidator() =>
        new(new List<IValidatorConsumer<UserApiModel>>(), _translations.Object, _customers.Object, _users.Object,
            _groups.Object, _context.Object);

    [TestMethod]
    public async Task Create_EmailOfAnotherApiUser_IsInvalid()
    {
        var result = await CreateValidator().ValidateAsync(new UserApiCreateModel { Email = "taken@shop.com", Password = "p" });
        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == Registered));
    }

    [TestMethod]
    public async Task Create_FreeEmail_IsValid()
    {
        var result = await CreateValidator().ValidateAsync(new UserApiCreateModel { Email = "free@shop.com", Password = "p" });
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task Edit_OwnEmail_IsValid()
    {
        var result = await EditValidator().ValidateAsync(new UserApiModel { Id = "u1", Email = "taken@shop.com" });
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task Edit_EmailOfAnotherApiUser_IsInvalid()
    {
        var result = await EditValidator().ValidateAsync(new UserApiModel { Id = "u2", Email = "taken@shop.com" });
        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == Registered));
    }

    [TestMethod]
    public async Task Create_EmailOfAdministrator_ByNonAdministrator_IsInvalid()
    {
        var result = await CreateValidator().ValidateAsync(new UserApiCreateModel { Email = "boss@shop.com", Password = "p" });
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task Create_EmailOfAdministrator_ByAdministrator_IsValid()
    {
        _context.Setup(x => x.WorkContext.CurrentCustomer).Returns(_admin);
        var result = await CreateValidator().ValidateAsync(new UserApiCreateModel { Email = "boss@shop.com", Password = "p" });
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task Edit_PasswordResetOfAdministratorApiUser_ByNonAdministrator_IsInvalid()
    {
        _users.Setup(x => x.GetUserByEmail("boss@shop.com")).ReturnsAsync(new UserApi { Id = "u3", Email = "boss@shop.com" });
        _users.Setup(x => x.GetUserById("u3")).ReturnsAsync(new UserApi { Id = "u3", Email = "boss@shop.com" });
        var result = await EditValidator().ValidateAsync(new UserApiModel { Id = "u3", Email = "boss@shop.com", Password = "p" });
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task Edit_PasswordResetOfAdministratorApiUser_ByAdministrator_IsValid()
    {
        _context.Setup(x => x.WorkContext.CurrentCustomer).Returns(_admin);
        _users.Setup(x => x.GetUserByEmail("boss@shop.com")).ReturnsAsync(new UserApi { Id = "u3", Email = "boss@shop.com" });
        _users.Setup(x => x.GetUserById("u3")).ReturnsAsync(new UserApi { Id = "u3", Email = "boss@shop.com" });
        var result = await EditValidator().ValidateAsync(new UserApiModel { Id = "u3", Email = "boss@shop.com", Password = "p" });
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task Edit_ChangingTheEmailOfAnExistingApiUser_IsInvalid()
    {
        var result = await EditValidator().ValidateAsync(new UserApiModel { Id = "u1", Email = "free@shop.com" });
        Assert.IsFalse(result.IsValid);
    }
}
