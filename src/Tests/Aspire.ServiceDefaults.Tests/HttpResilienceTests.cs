using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Aspire.ServiceDefaults.Tests;

[TestClass]
public class HttpResilienceTests
{
    private const string ClientName = "test";

    /// <summary>
    ///     Answers every request with 503, a status the standard retry treats as transient
    /// </summary>
    private sealed class UnavailableHandler : HttpMessageHandler
    {
        public int Calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { RequestMessage = request });
        }
    }

    [TestMethod]
    public async Task Post_IsNotRetried()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings {
            EnvironmentName = "Production"
        });
        builder.AddServiceDefaults();
        var handler = new UnavailableHandler();
        builder.Services.AddHttpClient(ClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        using var host = builder.Build();
        var client = host.Services.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        using var response = await client.PostAsync("http://localhost/token", new StringContent(""));

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual(1, handler.Calls);
    }
}
