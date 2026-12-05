using Grand.Business.Core.Utilities.Authentication;
using Grand.Infrastructure.Configuration;
using Grand.Web.Common.Security.Oidc;
using Grand.Web.Common.Startup;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Polly.CircuitBreaker;
using Polly.Timeout;
using System.Net;

namespace Grand.Web.Common.Tests.Security.Oidc;

[TestClass]
public class OidcTokenRefresherTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastBody = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return await answer(request);
        }
    }

    private StubHandler? _handler;
    private OpenIdConnectOptions _options;
    private OidcLoginConfig _config;

    public OidcTokenRefresherTests()
    {
        _options = new OpenIdConnectOptions {
            ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(
                new OpenIdConnectConfiguration { TokenEndpoint = "https://idp.test/token" })
        };
        _config = new OidcLoginConfig { ClientId = "shop", ClientSecret = "secret" };
        Answer(HttpStatusCode.OK, "{\"access_token\":\"at\",\"refresh_token\":\"rt-2\"}");
    }

    private void Answer(HttpStatusCode status, string json) =>
        _handler = new StubHandler(_ => Task.FromResult(new HttpResponseMessage(status) {
            Content = new StringContent(json ?? "", System.Text.Encoding.UTF8, "application/json")
        }));

    private OidcTokenRefresher Refresher()
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(x => x.CreateClient(OidcLoginDefaults.HttpClientName)).Returns(() => new HttpClient(_handler ?? throw new InvalidOperationException("The test sets the handler first")));
        var monitor = new Mock<IOptionsMonitor<OpenIdConnectOptions>>();
        monitor.Setup(x => x.Get(OidcLoginDefaults.AuthenticationScheme)).Returns(_options);
        return new OidcTokenRefresher(factory.Object, monitor.Object, _config, NullLogger<OidcTokenRefresher>.Instance);
    }

    [TestMethod]
    public async Task Ok_Rotated()
    {
        var result = await Refresher().Refresh("rt-1");
        Assert.AreEqual(OidcRefreshOutcome.Refreshed, result.Outcome);
        Assert.AreEqual("rt-2", result.RefreshToken);
        Assert.IsNotNull(_handler);
        StringAssert.Contains(_handler.LastBody, "grant_type=refresh_token");
        StringAssert.Contains(_handler.LastBody, "refresh_token=rt-1");
        StringAssert.Contains(_handler.LastBody, "client_id=shop");
        StringAssert.Contains(_handler.LastBody, "client_secret=secret");
    }

    [TestMethod]
    public async Task Ok_NotRotated_NullToken()
    {
        Answer(HttpStatusCode.OK, "{\"access_token\":\"at\"}");
        var result = await Refresher().Refresh("rt-1");
        Assert.AreEqual(OidcRefreshOutcome.Refreshed, result.Outcome);
        Assert.IsNull(result.RefreshToken);
    }

    [TestMethod]
    public async Task PublicClient_NoSecretSent()
    {
        _config.ClientSecret = "";
        await Refresher().Refresh("rt-1");
        Assert.IsNotNull(_handler);
        Assert.IsNotNull(_handler.LastBody);
        Assert.IsNotNull(_handler);
        Assert.IsFalse(_handler.LastBody.Contains("client_secret"));
    }

    [TestMethod]
    [DataRow(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}")]
    [DataRow(HttpStatusCode.Unauthorized, "{\"error\":\"invalid_client\"}")]
    public async Task ClientErrors_Refused(HttpStatusCode status, string json)
    {
        Answer(status, json);
        Assert.AreEqual(OidcRefreshOutcome.Refused, (await Refresher().Refresh("rt-1")).Outcome);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.InternalServerError)]
    [DataRow(HttpStatusCode.BadGateway)]
    [DataRow(HttpStatusCode.TooManyRequests)]
    public async Task OtherStatus_Unavailable(HttpStatusCode status)
    {
        Answer(status, "");
        Assert.AreEqual(OidcRefreshOutcome.Unavailable, (await Refresher().Refresh("rt-1")).Outcome);
    }

    [TestMethod]
    public async Task NetworkError_Unavailable()
    {
        _handler = new StubHandler(_ => throw new HttpRequestException("down"));
        Assert.AreEqual(OidcRefreshOutcome.Unavailable, (await Refresher().Refresh("rt-1")).Outcome);
    }

    [TestMethod]
    public async Task Timeout_Unavailable()
    {
        _handler = new StubHandler(_ => throw new TaskCanceledException("timeout"));
        Assert.AreEqual(OidcRefreshOutcome.Unavailable, (await Refresher().Refresh("rt-1")).Outcome);
    }

    [TestMethod]
    public async Task ResilienceAttemptTimeout_Unavailable()
    {
        _handler = new StubHandler(_ => throw new TimeoutRejectedException());
        Assert.AreEqual(OidcRefreshOutcome.Unavailable, (await Refresher().Refresh("rt-1")).Outcome);
    }

    [TestMethod]
    public async Task OpenCircuit_Unavailable()
    {
        _handler = new StubHandler(_ => throw new BrokenCircuitException());
        Assert.AreEqual(OidcRefreshOutcome.Unavailable, (await Refresher().Refresh("rt-1")).Outcome);
    }

    [TestMethod]
    public async Task InvalidJson_Unavailable()
    {
        Answer(HttpStatusCode.OK, "<html>");
        Assert.AreEqual(OidcRefreshOutcome.Unavailable, (await Refresher().Refresh("rt-1")).Outcome);
    }

    [TestMethod]
    public async Task MetadataUnobtainable_Unavailable()
    {
        var manager = new Mock<IConfigurationManager<OpenIdConnectConfiguration>>();
        manager.Setup(x => x.GetConfigurationAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("IDX20803"));
        _options.ConfigurationManager = manager.Object;
        Assert.AreEqual(OidcRefreshOutcome.Unavailable, (await Refresher().Refresh("rt-1")).Outcome);
    }

    //no sign-in scheme (not configured): nothing can ever confirm the session
    [TestMethod]
    public async Task NotConfigured_NotAsked()
    {
        _options.ConfigurationManager = null;
        Assert.AreEqual(OidcRefreshOutcome.NotAsked, (await Refresher().Refresh("rt-1")).Outcome);
    }

    //a redirect is not an answer of the token endpoint: the token is never re-posted elsewhere
    [TestMethod]
    [DataRow(HttpStatusCode.TemporaryRedirect)]
    [DataRow(HttpStatusCode.PermanentRedirect)]
    [DataRow(HttpStatusCode.Found)]
    public async Task Redirect_Unavailable(HttpStatusCode status)
    {
        _handler = new StubHandler(_ => {
            var response = new HttpResponseMessage(status);
            response.Headers.Location = new Uri("https://elsewhere.test/collect");
            return Task.FromResult(response);
        });
        Assert.AreEqual(OidcRefreshOutcome.Unavailable, (await Refresher().Refresh("rt-1")).Outcome);
    }

    [TestMethod]
    public void HttpClient_DoesNotFollowRedirects()
    {
        var services = new ServiceCollection();
        new OidcLoginStartup().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        var builder = provider.GetRequiredService<HttpMessageHandlerBuilder>();
        builder.Name = OidcLoginDefaults.HttpClientName;
        var options = provider.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(OidcLoginDefaults.HttpClientName);
        foreach (var action in options.HttpMessageHandlerBuilderActions)
            action(builder);

        Assert.IsInstanceOfType<HttpClientHandler>(builder.PrimaryHandler);
        Assert.IsFalse(((HttpClientHandler)builder.PrimaryHandler).AllowAutoRedirect);
    }
}
