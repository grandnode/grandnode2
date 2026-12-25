using Grand.Business.Messages.Calendar;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text;

namespace Grand.Business.Messages.Tests.Calendar;

[TestClass]
public class CalendarFileWriterTests
{
    private static readonly DateTime Stamp = new(2026, 12, 3, 10, 15, 0, DateTimeKind.Utc);

    private static CalendarEvent Event(string summary = "Tent", string? location = "Shop",
        string? description = "Order #7")
    {
        return new CalendarEvent("item1@store.example", summary, new DateTime(2027, 1, 11), new DateTime(2027, 1, 15),
            true, location, description);
    }

    private static string[] Lines(string calendar)
    {
        return calendar.Split("\r\n");
    }

    [TestMethod]
    public void Write_AllDayEvent_DatesWithoutTime()
    {
        var calendar = CalendarFileWriter.Write([Event()], Stamp);

        CollectionAssert.AreEqual(new[] {
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//GrandNode//Reservations//EN",
            "CALSCALE:GREGORIAN",
            "METHOD:PUBLISH",
            "BEGIN:VEVENT",
            "UID:item1@store.example",
            "DTSTAMP:20261203T101500Z",
            "DTSTART;VALUE=DATE:20270111",
            "DTEND;VALUE=DATE:20270115",
            "SUMMARY:Tent",
            "LOCATION:Shop",
            "DESCRIPTION:Order #7",
            "END:VEVENT",
            "END:VCALENDAR",
            ""
        }, Lines(calendar));
    }

    [TestMethod]
    public void Write_TimedEvent_InstantsInUtc()
    {
        var start = new DateTime(2026, 12, 15, 9, 30, 0, DateTimeKind.Utc);
        var calendarEvent = new CalendarEvent("item1@store.example", "Climbing wall", start, start.AddHours(1),
            false, null, null);

        var lines = Lines(CalendarFileWriter.Write([calendarEvent], Stamp));

        CollectionAssert.Contains(lines, "DTSTART:20261215T093000Z");
        CollectionAssert.Contains(lines, "DTEND:20261215T103000Z");
        Assert.IsFalse(lines.Any(x => x.StartsWith("LOCATION") || x.StartsWith("DESCRIPTION")));
    }

    [TestMethod]
    public void Write_LocalInstant_WrittenInUtc()
    {
        //LiteDB reads dates back as local time
        var start = new DateTime(2026, 12, 15, 9, 30, 0, DateTimeKind.Utc);
        var calendarEvent = new CalendarEvent("item1@store.example", "Climbing wall", start.ToLocalTime(), null,
            false, null, null);

        var lines = Lines(CalendarFileWriter.Write([calendarEvent], Stamp));

        CollectionAssert.Contains(lines, "DTSTART:20261215T093000Z");
        Assert.IsFalse(lines.Any(x => x.StartsWith("DTEND")));
    }

    [TestMethod]
    public void Write_SpecialCharacters_Escaped()
    {
        var calendar = CalendarFileWriter.Write([Event(@"Tent; big, 2\3", "Shop\r\nMain street")], Stamp);

        var lines = Lines(calendar);
        CollectionAssert.Contains(lines, @"SUMMARY:Tent\; big\, 2\\3");
        CollectionAssert.Contains(lines, @"LOCATION:Shop\nMain street");
    }

    [TestMethod]
    public void Write_LongLine_FoldedAt75BytesWithoutSplittingACharacter()
    {
        var summary = new string('a', 70) + new string('ż', 40);

        var calendar = CalendarFileWriter.Write([Event(summary)], Stamp);

        var lines = Lines(calendar);
        Assert.IsTrue(lines.All(x => Encoding.UTF8.GetByteCount(x) <= 75));
        var start = Array.FindIndex(lines, x => x.StartsWith("SUMMARY:"));
        var unfolded = lines[start] + string.Concat(lines.Skip(start + 1).TakeWhile(x => x.StartsWith(' '))
            .Select(x => x[1..]));
        Assert.AreEqual("SUMMARY:" + summary, unfolded);
    }

    [TestMethod]
    public void Write_TwoEvents_OneCalendar()
    {
        var calendar = CalendarFileWriter.Write([Event(), Event("Kayak")], Stamp);

        var lines = Lines(calendar);
        Assert.AreEqual(2, lines.Count(x => x == "BEGIN:VEVENT"));
        Assert.AreEqual(1, lines.Count(x => x == "BEGIN:VCALENDAR"));
    }
}
