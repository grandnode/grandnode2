using Grand.Business.Core.Extensions;
using Grand.Business.Core.Utilities.Catalog;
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
    public void State_BlockedSlot_IsBlockedUnlessBooked()
    {
        var now = DateTime.UtcNow;

        Assert.AreEqual(ReservationState.Blocked, new ProductReservation { IsBlocked = true }.State(now));
        Assert.AreEqual(ReservationState.Blocked,
            new ProductReservation { IsBlocked = true, HeldUntilUtc = now.AddMinutes(5) }.State(now));
        Assert.AreEqual(ReservationState.Booked,
            new ProductReservation { IsBlocked = true, OrderId = "o1" }.State(now));
        //the note only says why: it does not block
        Assert.AreEqual(ReservationState.Free, new ProductReservation { BlockedNote = "Repair" }.State(now));
    }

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

    // --- availability ----------------------------------------------------------------------------------

    private static string[] LastEndDates(IEnumerable<ProductReservation> slots, Product product)
    {
        return slots.AvailableDays(product, Warsaw)
            .Select(x => $"{x.Date:MM-dd}>{x.LastEndDate:MM-dd}")
            .ToArray();
    }

    [TestMethod]
    public void AvailableDays_ARangeReachesOnlyAsFarAsOneResource()
    {
        //every day from the 10th to the 14th has a free resource, but none has them all
        var slots = new[] {
            Slot(1, 10, "A"), Slot(1, 11, "A"), Slot(1, 12, "A"),
            Slot(1, 12, "B"), Slot(1, 13, "B"), Slot(1, 14, "B")
        };

        //the end date is not booked: a range ends the day after its last free day
        CollectionAssert.AreEqual(new[] { "01-10>01-13", "01-11>01-13", "01-12>01-15", "01-13>01-15", "01-14>01-15" },
            LastEndDates(slots, DayProduct));
    }

    [TestMethod]
    public void AvailableDays_BothDatesBooked_EndsOnTheLastFreeDay()
    {
        var product = new Product {
            ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day, IncBothDate = true
        };
        var slots = new[] { Slot(1, 10, "A"), Slot(1, 11, "A") };

        CollectionAssert.AreEqual(new[] { "01-10>01-11", "01-11>01-11" }, LastEndDates(slots, product));
    }

    [TestMethod]
    public void AvailableDays_AGapEndsTheRange()
    {
        var slots = new[] { Slot(1, 12, "A"), Slot(1, 10, "A"), Slot(1, 13, "A") };

        CollectionAssert.AreEqual(new[] { "01-10>01-11", "01-12>01-14", "01-13>01-14" },
            LastEndDates(slots, DayProduct));
    }

    [TestMethod]
    public void AvailableDays_AcrossSpringClockChange_KeepsTheStoreDays()
    {
        var slots = new[] { Slot(3, 30, "A"), Slot(3, 31, "A"), Slot(4, 1, "A") };

        CollectionAssert.AreEqual(new[] { "03-30>04-02", "03-31>04-02", "04-01>04-02" },
            LastEndDates(slots, DayProduct));
    }

    private static string[] EndDates(IEnumerable<ProductReservation> slots, Product product)
    {
        return slots.AvailableDays(product, Warsaw)
            .Select(x => $"{x.Date:MM-dd}>{x.FirstEndDate:MM-dd}..{x.LastEndDate:MM-dd}")
            .ToArray();
    }

    private static Product DayProductWith(int minimumDays = 0, int maximumDays = 0, bool incBothDate = false)
    {
        return new Product {
            Id = "p1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day,
            IncBothDate = incBothDate, ReservationMinimumDays = minimumDays, ReservationMaximumDays = maximumDays
        };
    }

    [TestMethod]
    public void AvailableDays_NoLength_EndsFromTheNextDay()
    {
        var slots = new[] { Slot(1, 10, "A"), Slot(1, 11, "A") };

        CollectionAssert.AreEqual(new[] { "01-10>01-11..01-12", "01-11>01-12..01-12" },
            EndDates(slots, DayProductWith()));
    }

    [TestMethod]
    public void AvailableDays_MinimumDays_DropsTheDatesWhoseRunIsShorter()
    {
        var slots = new[] { Slot(1, 10, "A"), Slot(1, 11, "A"), Slot(1, 12, "A"), Slot(1, 14, "A") };

        CollectionAssert.AreEqual(new[] { "01-10>01-12..01-13", "01-11>01-13..01-13" },
            EndDates(slots, DayProductWith(minimumDays: 2)));
    }

    [TestMethod]
    public void AvailableDays_MaximumDaysBothDatesBooked_CapsTheLastEndDate()
    {
        var slots = new[] { Slot(1, 10, "A"), Slot(1, 11, "A"), Slot(1, 12, "A"), Slot(1, 13, "A") };

        CollectionAssert.AreEqual(
            new[] { "01-10>01-10..01-11", "01-11>01-11..01-12", "01-12>01-12..01-13", "01-13>01-13..01-13" },
            EndDates(slots, DayProductWith(maximumDays: 2, incBothDate: true)));
    }

    // --- booking rules ---------------------------------------------------------------------------------

    //09:00 on 2030-01-08 in Warsaw
    private static readonly DateTime Now = new(2030, 1, 8, 8, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    public void FindBrokenBookingRule_NoRules_KeepsAnyReservation()
    {
        var rule = DayProductWith().FindBrokenBookingRule(StoreDay(1, 8), StoreDay(12, 31), Now, Warsaw);

        Assert.IsNull(rule);
    }

    [TestMethod]
    public void FindBrokenBookingRule_HourSlotWithinTheLeadTime_Broken()
    {
        var product = new Product {
            ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour, ReservationLeadTimeHours = 12
        };

        Assert.AreEqual(new BrokenBookingRule("ShoppingCart.Reservation.LeadTime", 12),
            product.FindBrokenBookingRule(Now.AddHours(12).AddMinutes(-1), null, Now, Warsaw));
        Assert.IsNull(product.FindBrokenBookingRule(Now.AddHours(12), null, Now, Warsaw));
    }

    [TestMethod]
    public void FindBrokenBookingRule_DayLeadTime_CountsFromTheStoresMidnight()
    {
        //the 9th begins at 23:00Z on the 8th: 15 hours from now
        Assert.IsNull(new Product {
            ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day, ReservationLeadTimeHours = 15
        }.FindBrokenBookingRule(StoreDay(1, 9), StoreDay(1, 10), Now, Warsaw));
        Assert.AreEqual(new BrokenBookingRule("ShoppingCart.Reservation.LeadTime", 16), new Product {
            ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day, ReservationLeadTimeHours = 16
        }.FindBrokenBookingRule(StoreDay(1, 9), StoreDay(1, 10), Now, Warsaw));
    }

    [TestMethod]
    public void FindBrokenBookingRule_Horizon_CountsFromTheStoresToday()
    {
        //00:30 on the 9th in Warsaw, still the 8th in UTC
        var now = new DateTime(2030, 1, 8, 23, 30, 0, DateTimeKind.Utc);
        var product = new Product {
            ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day, ReservationHorizonDays = 2
        };

        Assert.IsNull(product.FindBrokenBookingRule(StoreDay(1, 11), StoreDay(1, 12), now, Warsaw));
        Assert.AreEqual(new BrokenBookingRule("ShoppingCart.Reservation.Horizon", 2),
            product.FindBrokenBookingRule(StoreDay(1, 12), StoreDay(1, 13), now, Warsaw));
    }

    [TestMethod]
    public void FindBrokenBookingRule_MinimumDays_CountsTheDaysBooked()
    {
        var product = DayProductWith(minimumDays: 3);
        var bothDates = DayProductWith(minimumDays: 3, incBothDate: true);

        Assert.IsNull(product.FindBrokenBookingRule(StoreDay(1, 10), StoreDay(1, 13), Now, Warsaw));
        Assert.AreEqual(new BrokenBookingRule("ShoppingCart.Reservation.MinimumDays", 3),
            product.FindBrokenBookingRule(StoreDay(1, 10), StoreDay(1, 12), Now, Warsaw));
        Assert.IsNull(bothDates.FindBrokenBookingRule(StoreDay(1, 10), StoreDay(1, 12), Now, Warsaw));
        Assert.AreEqual(new BrokenBookingRule("ShoppingCart.Reservation.MinimumDays", 3),
            bothDates.FindBrokenBookingRule(StoreDay(1, 10), StoreDay(1, 11), Now, Warsaw));
    }

    [TestMethod]
    public void FindBrokenBookingRule_MaximumDays_CountsTheDaysBooked()
    {
        var product = DayProductWith(maximumDays: 3);
        var bothDates = DayProductWith(maximumDays: 3, incBothDate: true);

        Assert.IsNull(product.FindBrokenBookingRule(StoreDay(1, 10), StoreDay(1, 13), Now, Warsaw));
        Assert.AreEqual(new BrokenBookingRule("ShoppingCart.Reservation.MaximumDays", 3),
            product.FindBrokenBookingRule(StoreDay(1, 10), StoreDay(1, 14), Now, Warsaw));
        Assert.IsNull(bothDates.FindBrokenBookingRule(StoreDay(1, 10), StoreDay(1, 12), Now, Warsaw));
        Assert.AreEqual(new BrokenBookingRule("ShoppingCart.Reservation.MaximumDays", 3),
            bothDates.FindBrokenBookingRule(StoreDay(1, 10), StoreDay(1, 13), Now, Warsaw));
    }

    [TestMethod]
    public void FindBrokenBookingRule_ValuesOutOfRange_CountAsTheirNearestBound()
    {
        //an import or the API may store what the panel refuses
        var negative = new Product {
            ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day, ReservationMinimumDays = -5,
            ReservationMaximumDays = -1, ReservationLeadTimeHours = -1, ReservationHorizonDays = -1
        };
        var huge = new Product {
            ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day,
            ReservationLeadTimeHours = int.MaxValue, ReservationHorizonDays = int.MaxValue
        };

        Assert.IsNull(negative.FindBrokenBookingRule(StoreDay(1, 9), StoreDay(1, 10), Now, Warsaw));
        Assert.AreEqual(Now.AddHours(ProductReservationExtensions.MaxReservationLeadTimeHours),
            huge.FirstBookableSlot(Now, Warsaw));
        Assert.AreEqual(new DateTime(2030, 1, 8).AddDays(ProductReservationExtensions.MaxReservationHorizonDays),
            huge.LastBookableDate(Now, Warsaw));
    }

    [TestMethod]
    public void FirstBookableSlot_LeadTime_IsItsHoursFromNow()
    {
        var product = DayProductWith();
        product.ReservationLeadTimeHours = 30;

        Assert.AreEqual(Now.AddHours(30), product.FirstBookableSlot(Now, Warsaw));
    }

    [TestMethod]
    public void FormatHeldUntil_SameStoreDay_ShowsTheStoreTimeOnly()
    {
        //18:04 and 18:14 on 2030-01-10 in Warsaw
        var now = new DateTime(2030, 1, 10, 17, 4, 0, DateTimeKind.Utc);

        var text = now.AddMinutes(10).FormatHeldUntil(Warsaw, now);

        Assert.AreEqual(new DateTime(2030, 1, 10, 18, 14, 0).ToString("t"), text);
    }

    [TestMethod]
    public void FormatHeldUntil_NextStoreDay_ShowsTheDateToo()
    {
        //23:58 on 2030-01-10 in Warsaw, still the 10th in UTC; the hold ends at 00:08 on the 11th there
        var now = new DateTime(2030, 1, 10, 22, 58, 0, DateTimeKind.Utc);

        var text = now.AddMinutes(10).FormatHeldUntil(Warsaw, now);

        Assert.AreEqual(new DateTime(2030, 1, 11, 0, 8, 0).ToString("g"), text);
    }

    [TestMethod]
    public void AvailableSlots_ByStoreDate_AtStoreTime_EarliestFirst()
    {
        var slots = new[] {
            //00:30 on the 11th in Warsaw
            new ProductReservation {
                Id = "r3", Date = new DateTime(2030, 1, 10, 23, 30, 0, DateTimeKind.Utc), Parameter = "Room A",
                Duration = "1 hour"
            },
            new ProductReservation { Id = "r2", Date = new DateTime(2030, 1, 10, 9, 0, 0, DateTimeKind.Utc) },
            new ProductReservation { Id = "r1", Date = new DateTime(2030, 1, 10, 8, 0, 0, DateTimeKind.Utc) }
        };

        var dates = slots.AvailableSlots(Warsaw);

        CollectionAssert.AreEqual(new[] { new DateTime(2030, 1, 10), new DateTime(2030, 1, 11) },
            dates.Select(x => x.Date).ToArray());
        Assert.IsTrue(dates.All(x => x.LastEndDate == null));
        CollectionAssert.AreEqual(new[] { "r1", "r2" }, dates[0].Slots.Select(x => x.Id).ToArray());
        Assert.AreEqual(new ReservationAvailableSlot("r3", new DateTime(2030, 1, 11, 0, 30, 0), "Room A", "1 hour"),
            dates[1].Slots.Single());
    }

    [TestMethod]
    [DataRow(false, 3)]
    [DataRow(true, 4)]
    public void RentalDays_AcrossAClockChange_CountsWholeDays(bool incBothDate, int expected)
    {
        var product = new Product { IntervalUnitId = IntervalUnit.Day, IncBothDate = incBothDate };

        //Warsaw moves its clocks on 31 March 2030: the nights are 71 hours, not 72
        Assert.AreEqual(expected, product.RentalDays(StoreDay(3, 29), StoreDay(4, 1)));
    }

    [TestMethod]
    public void FormatReservationInfo_Range_ShowsTheStoreDates()
    {
        var item = new Grand.Domain.Orders.ShoppingCartItem {
            RentalStartDateUtc = StoreDay(1, 9), RentalEndDateUtc = StoreDay(1, 12)
        };

        Assert.AreEqual("2030-01-09 - 2030-01-12",
            item.FormatReservationInfo(Warsaw, "yyyy-MM-dd"));
    }

    [TestMethod]
    public void FormatReservationInfo_Slot_ShowsItsTimeParameterAndDuration()
    {
        var item = new Grand.Domain.Orders.ShoppingCartItem {
            RentalStartDateUtc = new DateTime(2030, 1, 9, 9, 0, 0).StoreTimeToUtc(Warsaw),
            Parameter = "Wall A", Duration = "1 hour"
        };

        Assert.AreEqual("2030-01-09 09:00<br>Wall A<br>1 hour",
            item.FormatReservationInfo(Warsaw, "yyyy-MM-dd HH:mm"));
    }

    [TestMethod]
    public void FormatReservationInfo_ParameterAndDuration_AreHtmlEncoded()
    {
        var item = new Grand.Domain.Orders.ShoppingCartItem {
            RentalStartDateUtc = new DateTime(2030, 1, 9, 9, 0, 0).StoreTimeToUtc(Warsaw),
            Parameter = "<img src=x onerror=alert(1)>", Duration = "<b>1</b> & 2"
        };

        Assert.AreEqual("2030-01-09 09:00<br>&lt;img src=x onerror=alert(1)&gt;<br>&lt;b&gt;1&lt;/b&gt; &amp; 2",
            item.FormatReservationInfo(Warsaw, "yyyy-MM-dd HH:mm"));
    }
}
