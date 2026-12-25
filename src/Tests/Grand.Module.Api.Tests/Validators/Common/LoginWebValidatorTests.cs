using Grand.Business.Core.Interfaces.Authentication;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Customers;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Validators;
using Grand.Module.Api.Models.Common;
using Grand.Module.Api.Validators.Common;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Text;

namespace Grand.Module.Api.Tests.Validators.Common;

[TestClass]
public class LoginWebValidatorTests
{
    private const string StoreId = "store-1";

    private Mock<ICustomerService> _customerServiceMock;
    private Mock<ICustomerManagerService> _customerManagerServiceMock;
    private Mock<IContextAccessor> _contextAccessorMock;
    private Mock<ICustomerLoginAttemptService> _loginAttemptsMock;
    private CustomerSettings _customerSettings;

    public LoginWebValidatorTests()
    {
        _customerServiceMock = new Mock<ICustomerService>();
        _customerManagerServiceMock = new Mock<ICustomerManagerService>();
        _loginAttemptsMock = new Mock<ICustomerLoginAttemptService>();
        _loginAttemptsMock.Setup(s => s.CheckPassword(It.IsAny<Customer>(), It.IsAny<string>()))
            .ReturnsAsync(CustomerLoginResults.Successful);
        _customerSettings = new CustomerSettings();

        var storeContextMock = new Mock<IStoreContext>();
        storeContextMock.Setup(s => s.CurrentStore).Returns(new Store { Id = StoreId });
        _contextAccessorMock = new Mock<IContextAccessor>();
        _contextAccessorMock.Setup(c => c.StoreContext).Returns(storeContextMock.Object);
    }

    private LoginWebValidator CreateValidator(bool apiEnabled) =>
        new(new List<IValidatorConsumer<LoginWebModel>>(),
            new FrontendAPIConfig { Enabled = apiEnabled },
            _customerSettings,
            _customerServiceMock.Object,
            _customerManagerServiceMock.Object,
            _contextAccessorMock.Object,
            _loginAttemptsMock.Object);

    private static LoginWebModel ValidModel() => new() {
        Email = "user@x.com",
        Password = Convert.ToBase64String(Encoding.UTF8.GetBytes("secret"))
    };

    [TestMethod]
    public async Task ApiDisabled_Fails()
    {
        var validator = CreateValidator(apiEnabled: false);
        var result = await validator.ValidateAsync(ValidModel());
        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == "API is disabled"));
    }

    [TestMethod]
    public async Task ValidCredentials_ScopesLookupAndLoginToCurrentStore()
    {
        var customer = new Customer { Active = true };
        _customerServiceMock.Setup(c => c.GetCustomerByEmail(It.IsAny<string>(), StoreId))
            .ReturnsAsync(customer);
        _customerServiceMock.Setup(c => c.GetCustomerById(customer.Id)).ReturnsAsync(customer);
        _customerManagerServiceMock.Setup(m => m.LoginCustomer(It.IsAny<string>(), It.IsAny<string>(), StoreId, It.IsAny<SignInSurface>()))
            .ReturnsAsync(CustomerLoginResults.Successful);

        var validator = CreateValidator(apiEnabled: true);
        var result = await validator.ValidateAsync(ValidModel());

        Assert.IsTrue(result.IsValid);
        _customerServiceMock.Verify(c => c.GetCustomerByEmail(It.IsAny<string>(), StoreId), Times.Once);
        _customerManagerServiceMock.Verify(m => m.LoginCustomer(It.IsAny<string>(), It.IsAny<string>(), StoreId, SignInSurface.FrontendApi), Times.Once);
    }

    [TestMethod]
    public async Task ExternalSignInRequired_Fails()
    {
        _customerServiceMock.Setup(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new Customer { Active = true });
        _customerManagerServiceMock.Setup(m => m.LoginCustomer(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<SignInSurface>()))
            .ReturnsAsync(CustomerLoginResults.ExternalSignInRequired);

        var validator = CreateValidator(apiEnabled: true);
        var result = await validator.ValidateAsync(ValidModel());

        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task WrongCredentials_Fails()
    {
        _customerServiceMock.Setup(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((Customer?)null);

        var validator = CreateValidator(apiEnabled: true);
        var result = await validator.ValidateAsync(ValidModel());

        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == "Customer not exist or password is wrong"));
    }

    [TestMethod]
    public async Task LockedOutAccount_Fails_WithoutSigningIn()
    {
        _customerServiceMock.Setup(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new Customer { Active = true });
        _loginAttemptsMock.Setup(s => s.CheckPassword(It.IsAny<Customer>(), "secret"))
            .ReturnsAsync(CustomerLoginResults.LockedOut);

        var result = await CreateValidator(apiEnabled: true).ValidateAsync(ValidModel());

        Assert.IsFalse(result.IsValid);
        _customerManagerServiceMock.Verify(m => m.LoginCustomer(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<SignInSurface>()), Times.Never);
    }

    [TestMethod]
    public async Task WrongPassword_IsCheckedByTheLockout_AndFails()
    {
        var customer = new Customer { Active = true };
        _customerServiceMock.Setup(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(customer);
        _loginAttemptsMock.Setup(s => s.CheckPassword(customer, "secret"))
            .ReturnsAsync(CustomerLoginResults.WrongPassword);

        var result = await CreateValidator(apiEnabled: true).ValidateAsync(ValidModel());

        Assert.IsFalse(result.IsValid);
        _loginAttemptsMock.Verify(s => s.CheckPassword(customer, "secret"), Times.Once);
        _loginAttemptsMock.Verify(s => s.SignedIn(It.IsAny<Customer>()), Times.Never);
    }

    [TestMethod]
    public async Task PasswordNotBase64_Fails()
    {
        _customerServiceMock.Setup(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new Customer { Active = true });

        var result = await CreateValidator(apiEnabled: true)
            .ValidateAsync(new LoginWebModel { Email = "user@x.com", Password = "not base64!" });

        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task NoPassword_FailsWithoutThrowing()
    {
        _customerServiceMock.Setup(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new Customer { Active = true });

        var result = await CreateValidator(apiEnabled: true)
            .ValidateAsync(new LoginWebModel { Email = "user@x.com", Password = null! });

        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ValidCredentials_ClearsTheFailedAttempts()
    {
        var customer = new Customer { Active = true, FailedLoginAttempts = 2 };
        _customerServiceMock.Setup(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(customer);
        _customerServiceMock.Setup(c => c.GetCustomerById(customer.Id)).ReturnsAsync(customer);
        _customerManagerServiceMock.Setup(m => m.LoginCustomer(It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<SignInSurface>())).ReturnsAsync(CustomerLoginResults.Successful);

        var result = await CreateValidator(apiEnabled: true).ValidateAsync(ValidModel());

        Assert.IsTrue(result.IsValid);
        _loginAttemptsMock.Verify(s => s.SignedIn(customer), Times.Once);
    }

    [TestMethod]
    public async Task UsernamesEnabled_SignsInWithTheUsernameOfTheCustomerFoundByEmail()
    {
        _customerSettings.UsernamesEnabled = true;
        var customer = new Customer { Active = true, Username = "user1" };
        _customerServiceMock.Setup(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(customer);
        _customerServiceMock.Setup(c => c.GetCustomerById(customer.Id)).ReturnsAsync(customer);
        _customerManagerServiceMock.Setup(m => m.LoginCustomer("user1", "secret", StoreId,
            SignInSurface.FrontendApi)).ReturnsAsync(CustomerLoginResults.Successful);

        var result = await CreateValidator(apiEnabled: true).ValidateAsync(ValidModel());

        Assert.IsTrue(result.IsValid);
    }
}
