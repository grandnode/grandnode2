using Grand.Data.Tests.MongoDb;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Module.Api.Tests;

[TestClass]
public class MongoTestDatabaseCleanup
{
    [AssemblyCleanup]
    public static void DropTestDatabase()
    {
        DriverTestConfiguration.DropDatabase();
    }
}
