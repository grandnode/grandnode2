using Grand.Module.Api.Controllers;
using Grand.Infrastructure.Configuration;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Reflection;

namespace Grand.Module.Api.Tests.Controllers;

/// <summary>
///     The password of an API user could be guessed: the sign-in of the Web API limits the attempts
/// </summary>
[TestClass]
public class TokenControllerRateLimitTests
{
    [TestMethod]
    public void Create_RateLimited()
    {
        var create = typeof(TokenController).GetMethod(nameof(TokenController.Create))!;

        Assert.AreEqual(SecurityConfig.ApiLoginRateLimitPolicy,
            create.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
    }
}
