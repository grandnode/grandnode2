using Grand.Infrastructure.Startup;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Infrastructure.Tests.Startup;

[TestClass]
public class MongoClientSettingsTests
{
    [TestMethod]
    public void CreateMongoClientSettings_TimeoutNotInConnectionString_UsesTheShortDefault()
    {
        //Act
        var clientSettings = StartupApplication.CreateMongoClientSettings("mongodb://127.0.0.1:27017/grandnode");
        //Assert
        Assert.AreEqual(StartupApplication.DefaultServerSelectionTimeout, clientSettings.ServerSelectionTimeout);
        Assert.AreEqual(TimeSpan.FromSeconds(5), clientSettings.ServerSelectionTimeout);
    }

    [TestMethod]
    public void CreateMongoClientSettings_TimeoutInConnectionString_KeepsIt()
    {
        //Act
        var clientSettings = StartupApplication.CreateMongoClientSettings(
            "mongodb://127.0.0.1:27017/grandnode?serverSelectionTimeoutMS=15000");
        //Assert
        Assert.AreEqual(TimeSpan.FromSeconds(15), clientSettings.ServerSelectionTimeout);
    }

    [TestMethod]
    public void CreateMongoClientSettings_DriverDefaultSetExplicitly_KeepsIt()
    {
        //Act
        var clientSettings = StartupApplication.CreateMongoClientSettings(
            "mongodb://127.0.0.1:27017/grandnode?serverSelectionTimeoutMS=30000");
        //Assert
        Assert.AreEqual(TimeSpan.FromSeconds(30), clientSettings.ServerSelectionTimeout);
    }

    [TestMethod]
    public void CreateMongoClientSettings_OtherOptionsInConnectionString_AreKept()
    {
        //Act
        var clientSettings = StartupApplication.CreateMongoClientSettings(
            "mongodb://127.0.0.1:27017/grandnode?connectTimeoutMS=10000&maxPoolSize=50");
        //Assert
        Assert.AreEqual(TimeSpan.FromSeconds(10), clientSettings.ConnectTimeout);
        Assert.AreEqual(50, clientSettings.MaxConnectionPoolSize);
        Assert.AreEqual(StartupApplication.DefaultServerSelectionTimeout, clientSettings.ServerSelectionTimeout);
    }
}
