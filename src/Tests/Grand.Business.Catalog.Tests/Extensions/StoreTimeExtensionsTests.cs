using Grand.Business.Core.Extensions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Business.Catalog.Tests.Extensions;

[TestClass]
public class StoreTimeExtensionsTests
{
    private static readonly TimeZoneInfo Warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    [TestMethod]
    public void ToStoreTime_UtcInstant_GivesWarsawWallTime()
    {
        var storeTime = new DateTime(2030, 1, 7, 23, 0, 0, DateTimeKind.Utc).ToStoreTime(Warsaw);

        Assert.AreEqual(new DateTime(2030, 1, 8), storeTime);
        Assert.AreEqual(DateTimeKind.Unspecified, storeTime.Kind);
    }

    [TestMethod]
    public void ToStoreTime_LocalKind_SameAsItsUtcTwin()
    {
        //LiteDB reads a stored date back in the server's local time
        var utc = new DateTime(2030, 7, 1, 6, 30, 0, DateTimeKind.Utc);

        Assert.AreEqual(utc.ToStoreTime(Warsaw), utc.ToLocalTime().ToStoreTime(Warsaw));
    }

    [TestMethod]
    public void ToStoreTime_Unspecified_ReadAsUtc()
    {
        var storeTime = new DateTime(2030, 1, 7, 23, 0, 0, DateTimeKind.Unspecified).ToStoreTime(Warsaw);

        Assert.AreEqual(new DateTime(2030, 1, 8), storeTime);
    }

    [TestMethod]
    public void StoreTimeToUtc_Midnight_Winter()
    {
        var utc = new DateTime(2030, 1, 8).StoreTimeToUtc(Warsaw);

        Assert.AreEqual(new DateTime(2030, 1, 7, 23, 0, 0, DateTimeKind.Utc), utc);
        Assert.AreEqual(DateTimeKind.Utc, utc.Kind);
    }

    [TestMethod]
    public void StoreTimeToUtc_SummerOffset()
    {
        Assert.AreEqual(new DateTime(2030, 6, 30, 22, 0, 0, DateTimeKind.Utc),
            new DateTime(2030, 7, 1).StoreTimeToUtc(Warsaw));
    }

    [TestMethod]
    public void StoreTimeToUtc_SkippedTime_MovesToFirstExisting()
    {
        //clocks go from 02:00 to 03:00 on 2030-03-31 in Warsaw
        Assert.AreEqual(new DateTime(2030, 3, 31, 1, 0, 0, DateTimeKind.Utc),
            new DateTime(2030, 3, 31, 2, 30, 0).StoreTimeToUtc(Warsaw));
    }

    [TestMethod]
    public void StoreTimeToUtc_KindIgnored()
    {
        //the admin's and the storefront's date pickers give a wall time, whatever kind it is parsed with
        Assert.AreEqual(new DateTime(2030, 1, 7, 23, 0, 0, DateTimeKind.Utc),
            new DateTime(2030, 1, 8, 0, 0, 0, DateTimeKind.Utc).StoreTimeToUtc(Warsaw));
    }
}
