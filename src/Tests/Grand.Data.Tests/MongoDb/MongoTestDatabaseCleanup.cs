using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Data.Tests.MongoDb;

[TestClass]
public class MongoTestDatabaseCleanup
{
    [AssemblyCleanup]
    public static void DropTestDatabase()
    {
        DriverTestConfiguration.DropDatabase();
    }
}
