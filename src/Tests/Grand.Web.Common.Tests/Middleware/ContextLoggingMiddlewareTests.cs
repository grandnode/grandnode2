using System.Diagnostics;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Web.Common.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Common.Tests.Middleware;

[TestClass]
public class ContextLoggingMiddlewareTests
{
    [TestMethod]
    public async Task InvokeAsync_TagsTheCustomerId_NeverTheEmail()
    {
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(x => x.CurrentWorkContext!.CurrentCustomer)
            .Returns(new Customer { Id = "c1", Email = "jane@example.com" });
        var middleware = new ContextLoggingMiddleware(_ => Task.CompletedTask);
        using var activity = new Activity("request").Start();

        await middleware.InvokeAsync(new DefaultHttpContext(), contextAccessor.Object);

        Assert.AreEqual("c1", activity.GetTagItem("Customer"));
        Assert.IsFalse(activity.Tags.Any(t => t.Value == "jane@example.com"));
    }
}
