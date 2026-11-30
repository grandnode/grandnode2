using Grand.Business.Core.Extensions;
using Grand.Domain.Catalog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Globalization;

namespace Grand.Business.Catalog.Tests.Extensions;

[TestClass]
public class ProductReservationExtensionsTests
{
    private static readonly TimeZoneInfo Warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    private static readonly Product DayProduct = new() {
        Id = "p1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day
    };

    //a day slot is the store's midnight, stored as UTC
    private static ProductReservation Slot(int month, int day, string resource) =>
        new() { Date = new DateTime(2030, month, day).StoreTimeToUtc(Warsaw), Resource = resource };

    private static DateTime StoreDay(int month, int day) => new DateTime(2030, month, day).StoreTimeToUtc(Warsaw);

    [TestMethod]
    public void FindGroupToBook_WarsawMidnightSlots_MatchTheStoreDays()
    {
        var slots = new[] { Slot(1, 10, "A"), Slot(1, 11, "A"), Slot(1, 11, "B"), Slot(1, 12, "B") };

        var group = slots.FindGroupToBook(DayProduct, StoreDay(1, 11), StoreDay(1, 13), Warsaw);

        Assert.IsNotNull(group);
        Assert.AreEqual("B", group.Key);
    }

    [TestMethod]
    public void InRentalPeriod_AcrossSpringClockChange_BooksBothDays()
    {
        var slots = new[] { Slot(3, 29, "A"), Slot(3, 30, "A"), Slot(3, 31, "A"), Slot(4, 1, "A") };

        var booked = slots.InRentalPeriod(DayProduct, StoreDay(3, 30), StoreDay(4, 1), Warsaw).ToList();

        CollectionAssert.AreEqual(new[] { slots[1], slots[2] }, booked);
    }

    [TestMethod]
    public void FirstBookableSlot_DayProduct_IsTheStoresTodayMidnight()
    {
        //09:00 on 2030-01-08 in Warsaw: today's day slot began at 23:00Z the day before
        var now = new DateTime(2030, 1, 8, 8, 0, 0, DateTimeKind.Utc);

        Assert.AreEqual(new DateTime(2030, 1, 7, 23, 0, 0, DateTimeKind.Utc), DayProduct.FirstBookableSlot(now, Warsaw));
    }

    [TestMethod]
    public void FirstBookableSlot_HourProduct_IsNow()
    {
        var now = new DateTime(2030, 1, 8, 8, 0, 0, DateTimeKind.Utc);
        var hourProduct = new Product { ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour };

        Assert.AreEqual(now, hourProduct.FirstBookableSlot(now, Warsaw));
    }

    [TestMethod]
    public void FormatReservationDate_ShowsStoreTime()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            var text = new DateTime(2030, 3, 10, 7, 0, 0, DateTimeKind.Utc)
                .FormatReservationDate(Warsaw, "yyyy-MM-dd HH:mm");

            Assert.AreEqual("2030-03-10 08:00", text);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }
}
