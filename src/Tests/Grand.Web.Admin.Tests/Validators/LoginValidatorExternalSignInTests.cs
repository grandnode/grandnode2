using Grand.Business.Core.Utilities.Authentication;
using Grand.Business.Core.Interfaces.Authentication;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Infrastructure.Models;
using Grand.Infrastructure.Validators;
using Grand.SharedKernel.Captcha;
using Grand.Web.AdminShared.Models.Common;
using Grand.Web.AdminShared.Validators.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Grand.Web.Common.Localization;

namespace Grand.Web.Admin.Tests.Validators;

[TestClass]
public class LoginValidatorExternalSignInTests
{
    private readonly Customer _customer = new() { Active = true, PasswordFormatId = PasswordFormat.Clear, Password = "pw" };
    private Mock<ICustomerService> _customerService;
    private Mock<ICustomerLoginAttemptService> _loginAttempts;
    private Mock<IGroupService> _groups;
    private Mock<IExternalSignInPolicy> _policy;
    private Mock<IExternalAuthenticationProvider> _provider;
    private Mock<IRequestTranslationService> _translation;

    public LoginValidatorExternalSignInTests()
    {
        _policy = new Mock<IExternalSignInPolicy>();
        _policy.Setup(x => x.PasswordSignIn(It.IsAny<Customer>(), It.IsAny<SignInSurface>()))
            .ReturnsAsync(PasswordSignInDecision.Password);
        _provider = new Mock<IExternalAuthenticationProvider>();
        _provider.Setup(x => x.FriendlyName).Returns("OpenID Connect");
        _customerService = new Mock<ICustomerService>();
        _customerService.Setup(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(_customer);
        _groups = new Mock<IGroupService>();
        _groups.Setup(g => g.IsRegistered(It.IsAny<Customer>())).ReturnsAsync(true);
        _loginAttempts = new Mock<ICustomerLoginAttemptService>();
        _loginAttempts.Setup(s => s.CheckPassword(It.IsAny<Customer>(), It.IsAny<string>()))
            .ReturnsAsync((Customer c, string entered) =>
                entered == c.Password ? CustomerLoginResults.Successful : CustomerLoginResults.WrongPassword);
        _translation = new Mock<IRequestTranslationService>();
        _translation.Setup(t => t.GetResource(It.IsAny<string>())).Returns<string>(k => k);
        _translation.Setup(t => t.GetResource("Account.Login.WrongCredentials.ExternalSignInRequired"))
            .Returns("Sign in with {0}");
    }

    private LoginValidator Validator(string? area = null)
    {
        var http = new Mock<IHttpContextAccessor>();
        var httpContext = new DefaultHttpContext();
        if (area != null)
            httpContext.Request.RouteValues["area"] = area;
        http.Setup(a => a.HttpContext).Returns(httpContext);

        return new LoginValidator(
            new List<IValidatorConsumer<LoginModel>>(),
            new List<IValidatorConsumer<ICaptchaValidModel>>(),
            _customerService.Object, _groups.Object, _loginAttempts.Object, _translation.Object, new CustomerSettings(),
            new CaptchaSettings(), http.Object, new Mock<IGoogleReCaptchaValidator>().Object, _policy.Object);
    }

    [TestMethod]
    public async Task CorrectPassword_ExternalSignInRequired_Failure()
    {
        _policy.Setup(x => x.PasswordSignIn(_customer, It.IsAny<SignInSurface>())).ReturnsAsync(new PasswordSignInDecision(false, _provider.Object));
        var result = await Validator().ValidateAsync(new LoginModel { Email = "a@b.c", Password = "pw" });
        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == "Sign in with OpenID Connect"));
    }

    [TestMethod]
    [DataRow("Admin", SignInSurface.AdminPanel)]
    [DataRow("Store", SignInSurface.StorePanel)]
    [DataRow("Vendor", SignInSurface.VendorPanel)]
    public async Task CorrectPassword_PolicyAskedWithPanelSurface(string area, SignInSurface expected)
    {
        await Validator(area).ValidateAsync(new LoginModel { Email = "a@b.c", Password = "pw" });
        _policy.Verify(x => x.PasswordSignIn(_customer, expected), Times.Once);
    }

    [TestMethod]
    public async Task CorrectPassword_RefusedWithoutProvider_UnavailableMessage()
    {
        _policy.Setup(x => x.PasswordSignIn(_customer, It.IsAny<SignInSurface>()))
            .ReturnsAsync(new PasswordSignInDecision(false, null));
        var result = await Validator("Admin").ValidateAsync(new LoginModel { Email = "a@b.c", Password = "pw" });
        Assert.IsTrue(result.Errors.Any(e => e.ErrorMessage == "Account.Login.ExternalSignInUnavailable"));
    }

    [TestMethod]
    public async Task CorrectPassword_NoPolicy_Valid()
    {
        var result = await Validator().ValidateAsync(new LoginModel { Email = "a@b.c", Password = "pw" });
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task WrongPassword_PolicyNotAsked()
    {
        var result = await Validator().ValidateAsync(new LoginModel { Email = "a@b.c", Password = "wrong" });
        Assert.IsFalse(result.IsValid);
        _policy.Verify(x => x.PasswordSignIn(It.IsAny<Customer>(), It.IsAny<SignInSurface>()), Times.Never);
    }
}
