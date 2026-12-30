using Grand.Web.Common.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Web.Common.Tests.Infrastructure;

[TestClass]
public class DataProtectionRedisTests
{
    //an unreachable key store must not stop the instance from starting;
    //the multiplexer keeps reconnecting in the background instead
    [TestMethod]
    public void AddGrandDataProtection_RedisUnreachable_DoesNotThrow()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> {
                ["Redis:PersistKeysToRedis"] = "true",
                //nothing listens on port 1, so the connection is refused at once
                ["Redis:PersistKeysToRedisUrl"] = "127.0.0.1:1,connectTimeout=1000"
            })
            .Build();

        new ServiceCollection().AddGrandDataProtection(configuration);
    }
}
