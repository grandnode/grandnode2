using Grand.Web.Common.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Common.Tests.Infrastructure;

[TestClass]
public class TempDataCookieTests
{
    [TestMethod]
    [DataRow("false", CookieSecurePolicy.SameAsRequest)]
    [DataRow("true", CookieSecurePolicy.Always)]
    public void TempDataCookie_IsSecureOnTheSameRuleAsTheSessionCookie(string always, CookieSecurePolicy expected)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Security:CookieSecurePolicyAlways"] = always })
            .Build();
        var services = new ServiceCollection();

        services.AddGrandMvc(configuration);

        var options = services.BuildServiceProvider().GetRequiredService<IOptions<CookieTempDataProviderOptions>>();
        Assert.AreEqual(expected, options.Value.Cookie.SecurePolicy);
    }
}
