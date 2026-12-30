using Grand.Business.Authentication.Services;
using Grand.Web.Common.Security.Oidc;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Common.Tests.Security.Oidc;

[TestClass]
public class OidcProviderNameTests
{
    //the link written by the resolver must be the one the web layer and the OpenID Connect sign-in look up
    [TestMethod]
    public void ResolverAndWebDefaults_UseTheSameLinkName()
    {
        //a variable, so the analyzer keeps the comparison of two constants
        var resolverName = OidcCustomerResolver.ProviderSystemName;
        Assert.AreEqual(OidcResourceServerDefaults.ProviderSystemName, resolverName);
    }
}
