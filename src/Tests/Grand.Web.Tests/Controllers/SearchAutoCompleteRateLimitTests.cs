using Grand.Web.Common.Startup;
using Grand.Web.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Reflection;

namespace Grand.Web.Tests.Controllers;

[TestClass]
public class SearchAutoCompleteRateLimitTests
{
    [TestMethod]
    public void SearchTermAutoComplete_RateLimited()
    {
        var action = typeof(CatalogController).GetMethod(nameof(CatalogController.SearchTermAutoComplete))!;

        Assert.AreEqual(GrandCommonStartup.SearchAutoCompleteRateLimitPolicy,
            action.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
    }
}
