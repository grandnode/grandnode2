using Grand.Business.Core.Utilities.Authentication;
using Grand.Business.Core.Interfaces.Authentication;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Security;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Module.Api.Commands.Models.Common;
using Grand.Module.Api.Controllers;
using Grand.Module.Api.DTOs;
using Grand.Module.Api.Models.Common;
using Grand.Mediator;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Security.Claims;

namespace Grand.Module.Api.Tests.Controllers;

[TestClass]
public class TokenWebControllerTests
{
    private const string StoreId = "store-1";

    private Mock<ICustomerService> _customerServiceMock;
    private Mock<IMediator> _mediatorMock;
    private Mock<IRefreshTokenService> _refreshTokenServiceMock;
    private Mock<IExternalSignInPolicy> _signInPolicyMock;
    private GenerateTokenWebCommand? _capturedCommand;

    public TokenWebControllerTests()
    {
        _customerServiceMock = new Mock<ICustomerService>();
        _mediatorMock = new Mock<IMediator>();
        _refreshTokenServiceMock = new Mock<IRefreshTokenService>();
        _signInPolicyMock = new Mock<IExternalSignInPolicy>();
        _signInPolicyMock.Setup(x => x.PasswordSignIn(It.IsAny<Customer>(), SignInSurface.FrontendApi))
            .ReturnsAsync(PasswordSignInDecision.Password);

        _refreshTokenServiceMock.Setup(r => r.GenerateRefreshToken()).Returns("rt");
        _refreshTokenServiceMock.Setup(r => r.SaveRefreshTokenToCustomer(It.IsAny<Customer>(), It.IsAny<string>()))
            .ReturnsAsync(new RefreshToken { RefreshId = "rid" });
        _mediatorMock.Setup(m => m.Send(It.IsAny<GenerateTokenWebCommand>(), It.IsAny<CancellationToken>()))
            .Callback((IRequest<string> req, CancellationToken _) => _capturedCommand = req as GenerateTokenWebCommand)
            .ReturnsAsync("jwt");
    }

    private TokenWebController CreateController()
    {
        var storeContext = new Mock<IStoreContext>();
        storeContext.Setup(s => s.CurrentStore).Returns(new Store { Id = StoreId });
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(c => c.StoreContext).Returns(storeContext.Object);

        return new TokenWebController(
            _customerServiceMock.Object, _mediatorMock.Object, contextAccessor.Object,
            _refreshTokenServiceMock.Object, _signInPolicyMock.Object, new Mock<IAntiforgery>().Object,
            new FrontendAPIConfig { Enabled = true });
    }

    [TestMethod]
    public async Task Login_ScopesLookupToStore_AndAddsCustomerIdClaim()
    {
        _customerServiceMock.Setup(c => c.GetCustomerByEmail(It.IsAny<string>(), StoreId))
            .ReturnsAsync(new Customer { Id = "c1" });
        var controller = CreateController();

        var result = await controller.Login(new LoginWebModel { Email = "u@x.com", Password = "p" });

        Assert.IsInstanceOfType(result, typeof(OkObjectResult));
        _customerServiceMock.Verify(c => c.GetCustomerByEmail(It.IsAny<string>(), StoreId), Times.Once);
        Assert.IsNotNull(_capturedCommand);
        Assert.AreEqual("c1", _capturedCommand.Claims["CustomerId"]);
    }

    [TestMethod]
    public async Task Refresh_WithCustomerIdClaim_ResolvesById()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("CustomerId", "c1") }));
        _refreshTokenServiceMock.Setup(r => r.GetPrincipalFromToken("access")).Returns(principal);
        var customer = new Customer { Id = "c1", Email = "u@x.com", Active = true };
        _customerServiceMock.Setup(c => c.GetCustomerById("c1")).ReturnsAsync(customer);
        _refreshTokenServiceMock.Setup(r => r.GetCustomerRefreshToken(customer))
            .ReturnsAsync(new RefreshToken { Token = "rt", ValidTo = DateTime.UtcNow.AddDays(1), RefreshId = "rid" });
        var controller = CreateController();

        var result = await controller.Refresh(new TokenDto { AccessToken = "access", RefreshToken = "rt" });

        Assert.IsInstanceOfType(result, typeof(OkObjectResult));
        _customerServiceMock.Verify(c => c.GetCustomerById("c1"), Times.Once);
        _customerServiceMock.Verify(c => c.GetCustomerByEmail(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    private Customer RefreshableCustomer()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("CustomerId", "c1") }));
        _refreshTokenServiceMock.Setup(r => r.GetPrincipalFromToken("access")).Returns(principal);
        var customer = new Customer { Id = "c1", Email = "u@x.com", Active = true };
        _customerServiceMock.Setup(c => c.GetCustomerById("c1")).ReturnsAsync(customer);
        _refreshTokenServiceMock.Setup(r => r.GetCustomerRefreshToken(customer))
            .ReturnsAsync(new RefreshToken { Token = "rt", ValidTo = DateTime.UtcNow.AddDays(1), RefreshId = "rid" });
        return customer;
    }

    //a token pair obtained with the password before the account had to use the provider is not renewed: a user
    //disabled at the provider would otherwise keep the API
    [TestMethod]
    public async Task Refresh_ProviderRequired_InvalidRefreshToken()
    {
        var customer = RefreshableCustomer();
        _signInPolicyMock.Setup(p => p.PasswordSignIn(customer, SignInSurface.FrontendApi)).ReturnsAsync(new PasswordSignInDecision(false, Mock.Of<IExternalAuthenticationProvider>()));
        var controller = CreateController();

        var result = await controller.Refresh(new TokenDto { AccessToken = "access", RefreshToken = "rt" });

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        Assert.AreEqual("Invalid refresh token", ((BadRequestObjectResult)result).Value);
        _refreshTokenServiceMock.Verify(r => r.SaveRefreshTokenToCustomer(It.IsAny<Customer>(), It.IsAny<string>()), Times.Never);
        _mediatorMock.Verify(m => m.Send(It.IsAny<GenerateTokenWebCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    //guests never had a password: their tokens are renewed even when every password sign-in is refused
    [TestMethod]
    public async Task Refresh_Guest_PolicyRefuses_StillOk()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("Guid", Guid.NewGuid().ToString()) }));
        _refreshTokenServiceMock.Setup(r => r.GetPrincipalFromToken("access")).Returns(principal);
        var guest = new Customer { Id = "g1", CustomerGuid = Guid.NewGuid(), Active = true };
        _customerServiceMock.Setup(c => c.GetCustomerByGuid(It.IsAny<Guid>())).ReturnsAsync(guest);
        _refreshTokenServiceMock.Setup(r => r.GetCustomerRefreshToken(guest))
            .ReturnsAsync(new RefreshToken { Token = "rt", ValidTo = DateTime.UtcNow.AddDays(1), RefreshId = "rid" });
        _signInPolicyMock.Setup(p => p.PasswordSignIn(It.IsAny<Customer>(), It.IsAny<SignInSurface>()))
            .ReturnsAsync(new PasswordSignInDecision(false, null));

        var result = await CreateController()
            .Refresh(new TokenDto { AccessToken = "access", RefreshToken = "rt" });

        Assert.IsInstanceOfType(result, typeof(OkObjectResult));
        Assert.IsNotNull(_capturedCommand);
        Assert.IsTrue(_capturedCommand.Claims.ContainsKey("Guid"));
    }

    //a guest who registered holds a guest pair without a Token claim: it is not renewed as a registered session
    [TestMethod]
    public async Task Refresh_GuestTokenOfRegisteredCustomer_BadRequest()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("Guid", Guid.NewGuid().ToString()) }));
        _refreshTokenServiceMock.Setup(r => r.GetPrincipalFromToken("access")).Returns(principal);
        var customer = new Customer { Id = "c1", CustomerGuid = Guid.NewGuid(), Email = "u@x.com", Active = true };
        customer.UserFields.Add(new UserField { Key = SystemCustomerFieldNames.PasswordToken, Value = "current", StoreId = "" });
        _customerServiceMock.Setup(c => c.GetCustomerByGuid(It.IsAny<Guid>())).ReturnsAsync(customer);
        _refreshTokenServiceMock.Setup(r => r.GetCustomerRefreshToken(customer))
            .ReturnsAsync(new RefreshToken { Token = "rt", ValidTo = DateTime.UtcNow.AddDays(1), RefreshId = "rid" });

        var result = await CreateController()
            .Refresh(new TokenDto { AccessToken = "access", RefreshToken = "rt" });

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        _mediatorMock.Verify(m => m.Send(It.IsAny<GenerateTokenWebCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private Customer RefreshableCustomerWithTokenClaim(string? claimToken, string? currentToken)
    {
        var claims = new List<Claim> { new("CustomerId", "c1") };
        if (claimToken != null) claims.Add(new Claim("Token", claimToken));
        _refreshTokenServiceMock.Setup(r => r.GetPrincipalFromToken("access"))
            .Returns(new ClaimsPrincipal(new ClaimsIdentity(claims)));
        var customer = new Customer { Id = "c1", Email = "u@x.com", Active = true };
        if (currentToken != null)
            customer.UserFields.Add(new UserField { Key = SystemCustomerFieldNames.PasswordToken, Value = currentToken, StoreId = "" });
        _customerServiceMock.Setup(c => c.GetCustomerById("c1")).ReturnsAsync(customer);
        _refreshTokenServiceMock.Setup(r => r.GetCustomerRefreshToken(customer))
            .ReturnsAsync(new RefreshToken { Token = "rt", ValidTo = DateTime.UtcNow.AddDays(1), RefreshId = "rid" });
        return customer;
    }

    //a password change replaces the password token: the old pair must not be renewed
    [TestMethod]
    public async Task Refresh_PasswordTokenReplaced_BadRequest()
    {
        RefreshableCustomerWithTokenClaim("old", "new");

        var result = await CreateController()
            .Refresh(new TokenDto { AccessToken = "access", RefreshToken = "rt" });

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        _mediatorMock.Verify(m => m.Send(It.IsAny<GenerateTokenWebCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task Refresh_PasswordTokenMatches_Ok()
    {
        RefreshableCustomerWithTokenClaim("current", "current");

        var result = await CreateController()
            .Refresh(new TokenDto { AccessToken = "access", RefreshToken = "rt" });

        Assert.IsInstanceOfType(result, typeof(OkObjectResult));
        Assert.AreEqual("current", _capturedCommand!.Claims["Token"]);
    }

    [TestMethod]
    public async Task Refresh_InactiveCustomer_BadRequest()
    {
        var customer = RefreshableCustomerWithTokenClaim("t", "t");
        customer.Active = false;

        var result = await CreateController()
            .Refresh(new TokenDto { AccessToken = "access", RefreshToken = "rt" });

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        _mediatorMock.Verify(m => m.Send(It.IsAny<GenerateTokenWebCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task Refresh_DeletedCustomer_BadRequest()
    {
        var customer = RefreshableCustomerWithTokenClaim("t", "t");
        customer.Deleted = true;

        var result = await CreateController()
            .Refresh(new TokenDto { AccessToken = "access", RefreshToken = "rt" });

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        _mediatorMock.Verify(m => m.Send(It.IsAny<GenerateTokenWebCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task Refresh_PasswordAllowed_Ok()
    {
        var customer = RefreshableCustomer();
        _signInPolicyMock.Setup(p => p.PasswordSignIn(customer, SignInSurface.FrontendApi)).ReturnsAsync(PasswordSignInDecision.Password);
        var controller = CreateController();

        var result = await controller.Refresh(new TokenDto { AccessToken = "access", RefreshToken = "rt" });

        Assert.IsInstanceOfType(result, typeof(OkObjectResult));
        _signInPolicyMock.Verify(p => p.PasswordSignIn(customer, SignInSurface.FrontendApi), Times.Once);
    }
}
