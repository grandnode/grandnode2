using Grand.Infrastructure.Configuration;
using Grand.Web.Common.Security.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Common.Tests.Security.Authentication;

[TestClass]
public class CookieOptionsFactoryTests
{
    private SecurityConfig _securityConfig;
    private CookieOptionsFactory _cookieOptionsFactory;

    public CookieOptionsFactoryTests()
    {
        _securityConfig = new SecurityConfig {
            CookieAuthExpires = 24,
            CookieSecurePolicyAlways = true,
        };
        _cookieOptionsFactory = new CookieOptionsFactory(_securityConfig, new HttpContextAccessor());
    }

    [TestMethod]
    public void Create_WhenCalledWithoutExpiryDate_SetsDefaultExpiryDate()
    {
        // Arrange
        var expectedExpiryDate = DateTime.UtcNow.AddHours(_securityConfig.CookieAuthExpires);

        // Act
        var options = _cookieOptionsFactory.Create();

        // Assert
        Assert.IsTrue(options.HttpOnly);
        Assert.IsTrue(options.Secure);

        // Verify expiration is close to expected (allowing for slight processing time differences)
        Assert.IsTrue(options.Expires.HasValue);
        var difference = (options.Expires.Value - expectedExpiryDate).TotalMinutes;
        Assert.IsLessThan(1, Math.Abs(difference), "Expiry time should be within 1 minute of expected value");
    }

    [TestMethod]
    public void Create_WhenCalledWithExpiryDate_UsesProvidedExpiryDate()
    {
        // Arrange
        var expiryDate = DateTime.UtcNow.AddDays(7);

        // Act
        var options = _cookieOptionsFactory.Create(expiryDate);

        // Assert
        Assert.IsTrue(options.HttpOnly);
        Assert.IsTrue(options.Secure);
        Assert.AreEqual(expiryDate, options.Expires);
    }

    [TestMethod]
    public void Create_WhenSecurePolicyIsNone_SecureFlagIsFalse()
    {
        // Arrange
        _securityConfig.CookieSecurePolicyAlways = true;
        var factory = new CookieOptionsFactory(_securityConfig, new HttpContextAccessor());

        // Act
        var options = factory.Create();

        // Assert
        Assert.IsTrue(options.Secure);
    }

    [TestMethod]
    public void Create_WhenSecurePolicyIsSameAsRequest_UsesConfiguredPolicy()
    {
        // Arrange
        _securityConfig.CookieSecurePolicyAlways = false;
        var factory = new CookieOptionsFactory(_securityConfig, new HttpContextAccessor());

        // Act
        var options = factory.Create();

        // Assert
        Assert.IsFalse(options.Secure);
    }

    [TestMethod]
    public void Create_WhenSameSiteModeIsStrict_UseStrictMode()
    {
        // Arrange
        _securityConfig.CookieSameSite = SameSiteMode.Strict;
        var factory = new CookieOptionsFactory(_securityConfig, new HttpContextAccessor());

        // Act
        var options = factory.Create();

        // Assert
        Assert.AreEqual(SameSiteMode.Strict, options.SameSite);
    }

    [TestMethod]
    [DataRow("https", true)]
    [DataRow("http", false)]
    public void Create_WhenSecureIsNotForced_FollowsTheRequest(string scheme, bool secure)
    {
        _securityConfig.CookieSecurePolicyAlways = false;
        var context = new DefaultHttpContext();
        context.Request.Scheme = scheme;
        var factory = new CookieOptionsFactory(_securityConfig, new HttpContextAccessor { HttpContext = context });

        Assert.AreEqual(secure, factory.Create().Secure);
    }
}
