using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Aspire.ServiceDefaults.Tests;

[TestClass]
public class HttpResilienceTests
{
    private const string ClientName = "test";

    /// <summary>
    ///     Answers every request with 503, a status the standard retry treats as transient, or throws when given an exception
    /// </summary>
    private sealed class UnavailableHandler(Exception? exception = null) : HttpMessageHandler
    {
        public int Calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            if (exception != null)
                throw exception;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { RequestMessage = request });
        }
    }

    private static (IHost host, HttpClient client) Client(HttpMessageHandler handler)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings {
            EnvironmentName = "Production"
        });
        builder.AddServiceDefaults();
        builder.Services.AddHttpClient(ClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        //no backoff between the attempts, so the retried cases do not wait seconds
        builder.Services.PostConfigureAll<HttpStandardResilienceOptions>(options => options.Retry.Delay = TimeSpan.Zero);
        var host = builder.Build();
        return (host, host.Services.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName));
    }

    [TestMethod]
    [DataRow("POST", 1)]
    [DataRow("PATCH", 1)]
    [DataRow("GET", 4)]
    [DataRow("PUT", 4)]
    [DataRow("DELETE", 4)]
    public async Task UnavailableResponse_RetriedOnlyForIdempotentMethods(string method, int expectedCalls)
    {
        var handler = new UnavailableHandler();
        var (host, client) = Client(handler);
        using var _ = host;

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), "http://localhost/token"));

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual(expectedCalls, handler.Calls);
    }

    [TestMethod]
    public async Task Post_NetworkError_IsNotRetried()
    {
        var handler = new UnavailableHandler(new HttpRequestException("down"));
        var (host, client) = Client(handler);
        using var _ = host;

        await Assert.ThrowsAsync<HttpRequestException>(() => client.PostAsync("http://localhost/token", new StringContent("")));

        Assert.AreEqual(1, handler.Calls);
    }
}
