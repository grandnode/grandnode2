using FluentValidation;
using Grand.Infrastructure.Validators;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Infrastructure.Tests.Validators;

[TestClass]
public class ValidationFilterMethodTests
{
    [TestMethod]
    [DataRow("POST")]
    [DataRow("PUT")]
    [DataRow("PATCH")]
    public async Task ModelCarryingMethod_InvalidJsonModel_BadRequestAndActionNotRun(string method)
    {
        var (context, nextCalled) = await Run(method, new SourceTest { FirstName = "ABCD" });

        Assert.IsFalse(context.ModelState.IsValid);
        Assert.IsInstanceOfType(context.Result, typeof(BadRequestObjectResult));
        Assert.IsFalse(nextCalled());
    }

    [TestMethod]
    [DataRow("POST")]
    [DataRow("PUT")]
    [DataRow("PATCH")]
    public async Task ModelCarryingMethod_ValidModel_ActionRuns(string method)
    {
        var (context, nextCalled) = await Run(method, new SourceTest { FirstName = "ABCD", LastName = "ABCD" });

        Assert.IsTrue(context.ModelState.IsValid);
        Assert.IsNull(context.Result);
        Assert.IsTrue(nextCalled());
    }

    [TestMethod]
    [DataRow("GET")]
    [DataRow("HEAD")]
    [DataRow("DELETE")]
    [DataRow("OPTIONS")]
    public async Task BodylessMethod_ModelIsNotValidated(string method)
    {
        var (context, nextCalled) = await Run(method, new SourceTest { FirstName = "ABCD" });

        Assert.IsTrue(context.ModelState.IsValid);
        Assert.IsNull(context.Result);
        Assert.IsTrue(nextCalled());
    }

    private static async Task<(ActionExecutingContext Context, Func<bool> NextCalled)> Run(string method, SourceTest model)
    {
        var services = new ServiceCollection();
        services.AddScoped<IValidator<SourceTest>, SourceTestValidator>();
        var filter = new ValidationFilter(services.BuildServiceProvider());

        var httpContext = new DefaultHttpContext { Request = { Method = method, ContentType = "application/json" } };
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor(),
            new ModelStateDictionary());
        var context = new ActionExecutingContext(actionContext, new List<IFilterMetadata>(),
            new Dictionary<string, object> { ["model"] = model }, new object());

        var called = false;
        await filter.OnActionExecutionAsync(context, () =>
        {
            called = true;
            return Task.FromResult(new ActionExecutedContext(context, context.Filters, context.Controller));
        });

        return (context, () => called);
    }
}
