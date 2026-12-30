using Grand.Web.Common.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Common.Tests.Extensions;

[TestClass]
public class GlobalPrivacyControlExtensionsTests
{
    [TestMethod]
    [DataRow("1")]
    [DataRow(" 1 ")]
    public void HasGlobalPrivacyControl_TheSignalIsSent_True(string value)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[GlobalPrivacyControlExtensions.HeaderName] = value;

        Assert.IsTrue(context.Request.HasGlobalPrivacyControl());
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("")]
    [DataRow("true")]
    public void HasGlobalPrivacyControl_AnotherValue_False(string value)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[GlobalPrivacyControlExtensions.HeaderName] = value;

        Assert.IsFalse(context.Request.HasGlobalPrivacyControl());
    }

    [TestMethod]
    public void HasGlobalPrivacyControl_NoHeader_False()
    {
        Assert.IsFalse(new DefaultHttpContext().Request.HasGlobalPrivacyControl());
    }
}
