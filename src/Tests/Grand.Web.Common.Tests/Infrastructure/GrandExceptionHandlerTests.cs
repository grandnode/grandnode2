using Grand.Data;
using Grand.Web.Common.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Net.Http.Headers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Connections;
using MongoDB.Driver.Core.Servers;
using Moq;
using System.Net;

namespace Grand.Web.Common.Tests.Infrastructure;

[TestClass]
public class GrandExceptionHandlerTests
{
    private GrandExceptionHandler _handler = null!;
    private string _webRoot = null!;

    [TestInitialize]
    public void Init()
    {
        DataSettingsManager.Initialize(Path.Join(Path.GetTempPath(), "grand-exception-handler-tests-settings.json"));
        DataSettingsManager.Instance.LoadDataSettings(new DataSettings { ConnectionString = "mongodb://localhost" });

        _webRoot = Path.Combine(Path.GetTempPath(), "errorpage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_webRoot);
        File.WriteAllText(Path.Combine(_webRoot, "errorpage.htm"), "<h1>INTERNAL ERROR</h1>");

        _handler = new GrandExceptionHandler(NullLogger<GrandExceptionHandler>.Instance);
    }

    [TestCleanup]
    public void Cleanup()
    {
        Directory.Delete(_webRoot, true);
    }

    private HttpContext CreateContext()
    {
        var env = new Mock<IWebHostEnvironment>();
        env.SetupProperty(e => e.WebRootFileProvider, new PhysicalFileProvider(_webRoot));
        var services = new ServiceCollection();
        services.AddSingleton(env.Object);

        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        context.Request.Path = "/category";
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static string ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return new StreamReader(context.Response.Body).ReadToEnd();
    }

    [TestMethod]
    public async Task TryHandleAsync_WebRequest_Writes500WithStaticErrorPage()
    {
        var context = CreateContext();

        var handled = await _handler.TryHandleAsync(context, new InvalidOperationException(), CancellationToken.None);

        Assert.IsTrue(handled);
        Assert.AreEqual(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.AreEqual("no-store", context.Response.Headers[HeaderNames.CacheControl].ToString());
        Assert.IsFalse(context.Response.Headers.ContainsKey(HeaderNames.Location));
        Assert.IsFalse(context.Response.Headers.ContainsKey(HeaderNames.RetryAfter));
        StringAssert.StartsWith(context.Response.ContentType, "text/html");
        Assert.AreEqual("<h1>INTERNAL ERROR</h1>", ReadBody(context));
    }

    [TestMethod]
    public async Task TryHandleAsync_MongoServerSelectionTimeout_Writes503WithRetryAfter()
    {
        var context = CreateContext();

        var handled = await _handler.TryHandleAsync(context, new TimeoutException("server selection"), CancellationToken.None);

        Assert.IsTrue(handled);
        Assert.AreEqual(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        Assert.AreEqual("30", context.Response.Headers[HeaderNames.RetryAfter].ToString());
        Assert.AreEqual("<h1>INTERNAL ERROR</h1>", ReadBody(context));
    }

    [TestMethod]
    public async Task TryHandleAsync_MongoConnectionException_Writes503()
    {
        var context = CreateContext();
        var connectionId = new ConnectionId(new ServerId(new ClusterId(), new DnsEndPoint("localhost", 27017)));

        await _handler.TryHandleAsync(context, new MongoConnectionException(connectionId, "refused"), CancellationToken.None);

        Assert.AreEqual(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
    }

    [TestMethod]
    public async Task TryHandleAsync_ApiRequest_WritesProblemDetails500()
    {
        var context = CreateContext();
        context.Request.Headers[HeaderNames.Authorization] = "Bearer token";

        var handled = await _handler.TryHandleAsync(context, new TimeoutException(), CancellationToken.None);

        Assert.IsTrue(handled);
        Assert.AreEqual(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.IsFalse(context.Response.Headers.ContainsKey(HeaderNames.RetryAfter));
        StringAssert.Contains(ReadBody(context), "An error occurred while processing your request");
    }

    [TestMethod]
    public async Task TryHandleAsync_ResponseStarted_ReturnsFalse()
    {
        var context = CreateContext();
        var responseFeature = new Mock<IHttpResponseFeature>();
        responseFeature.Setup(f => f.HasStarted).Returns(true);
        context.Features.Set(responseFeature.Object);

        var handled = await _handler.TryHandleAsync(context, new InvalidOperationException(), CancellationToken.None);

        Assert.IsFalse(handled);
    }
}
