using Grand.Data;
using Grand.Domain.Common;
using Grand.Infrastructure;
using Grand.Infrastructure.Caching;
using Grand.Web.Common.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Common.Tests.Middleware;

[TestClass]
public class InstallUrlMiddlewareTests
{
    private readonly DefaultHttpContext _http = new() { Response = { Body = new MemoryStream() } };
    private bool _nextCalled;

    public InstallUrlMiddlewareTests()
    {
        DataSettingsManager.Initialize(Path.Join(Path.GetTempPath(), $"{Guid.NewGuid()}.cfg"));
    }

    //without the module nothing answers /install: its 404 was re-executed and redirected to /install again
    [TestMethod]
    [DataRow("/")]
    [DataRow("/install")]
    [DataRow("/page-not-found")]
    public async Task NotInstalled_InstallerNotLoaded_TellsToBuildTheSolution(string path)
    {
        await Invoke(path, null, false);

        Assert.AreEqual(StatusCodes.Status503ServiceUnavailable, _http.Response.StatusCode);
        Assert.AreEqual("text/plain; charset=utf-8", _http.Response.ContentType);
        Assert.IsFalse(_http.Response.Headers.ContainsKey("Location"));
        Assert.IsFalse(_nextCalled);
        _http.Response.Body.Position = 0;
        var body = await new StreamReader(_http.Response.Body).ReadToEndAsync();
        Assert.Contains("dotnet build GrandNode.slnx", body);
    }

    [TestMethod]
    public async Task NotInstalled_InstallerLoaded_RedirectsToInstall()
    {
        await Invoke("/", null, true);

        Assert.AreEqual(StatusCodes.Status302Found, _http.Response.StatusCode);
        Assert.AreEqual("/install", _http.Response.Headers.Location.ToString());
        Assert.IsFalse(_nextCalled);
    }

    [TestMethod]
    public async Task NotInstalled_InstallerLoaded_InstallPageIsServed()
    {
        await Invoke("/install", null, true);

        Assert.IsTrue(_nextCalled);
    }

    [TestMethod]
    public async Task Installed_InstallerNotLoaded_StoreIsServed()
    {
        await Invoke("/", GrandVersion.SupportedDBVersion, false);

        Assert.IsTrue(_nextCalled);
    }

    private async Task Invoke(string path, string? databaseVersion, bool installerLoaded)
    {
        var cache = new Mock<ICacheBase>();
        cache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<Func<Task<GrandNodeVersion?>>>(), It.IsAny<int>()))
            .ReturnsAsync(databaseVersion == null ? null : new GrandNodeVersion { DataBaseVersion = databaseVersion });
        var partManager = new ApplicationPartManager();
        if (installerLoaded)
            partManager.ApplicationParts.Add(new ModulePart("Grand.Module.Installer"));
        var services = new ServiceCollection()
            .AddSingleton(cache.Object)
            .AddSingleton(partManager)
            .BuildServiceProvider();
        RequestDelegate next = _ =>
        {
            _nextCalled = true;
            return Task.CompletedTask;
        };
        _http.Request.Scheme = "https";
        _http.Request.Host = new HostString("localhost");
        _http.Request.Path = path;

        await ActivatorUtilities.CreateInstance<InstallUrlMiddleware>(services, next).InvokeAsync(_http);
    }

    private sealed class ModulePart(string name) : ApplicationPart
    {
        public override string Name => name;
    }
}
