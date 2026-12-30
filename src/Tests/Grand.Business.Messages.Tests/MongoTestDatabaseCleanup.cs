using Grand.Data.Tests.MongoDb;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Business.Messages.Tests;

[TestClass]
public class MongoTestDatabaseCleanup
{
    [AssemblyCleanup]
    public static void DropTestDatabase()
    {
        DriverTestConfiguration.DropDatabase();
    }
}
