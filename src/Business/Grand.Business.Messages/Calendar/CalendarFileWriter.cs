using System.Globalization;
using System.Text;

namespace Grand.Business.Messages.Calendar;

/// <summary>
///     Writes a calendar file (.ics, RFC 5545) that calendar apps import
/// </summary>
public static class CalendarFileWriter
{
    /// <summary>
    ///     MIME content type of the file the writer writes
    /// </summary>
    public const string ContentType = "text/calendar; charset=utf-8; method=PUBLISH";

    //a line longer than this many bytes is folded
    private const int MaxLineBytes = 75;

    /// <summary>
    ///     Writes the events into a calendar file
    /// </summary>
    /// <param name="events">Events</param>
    /// <param name="stampUtc">When the events were created</param>
    /// <returns>Text of the calendar file</returns>
    public static string Write(IEnumerable<CalendarEvent> events, DateTime stampUtc)
    {
        var lines = new List<string> {
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//GrandNode//Reservations//EN",
            "CALSCALE:GREGORIAN",
            "METHOD:PUBLISH"
        };
        foreach (var calendarEvent in events)
        {
            lines.Add("BEGIN:VEVENT");
            lines.Add("UID:" + Escape(calendarEvent.Uid));
            lines.Add("DTSTAMP:" + Instant(stampUtc));
            lines.Add(DateProperty("DTSTART", calendarEvent.Start, calendarEvent.AllDay));
            if (calendarEvent.End.HasValue)
                lines.Add(DateProperty("DTEND", calendarEvent.End.Value, calendarEvent.AllDay));
            lines.Add("SUMMARY:" + Escape(calendarEvent.Summary));
            if (!string.IsNullOrEmpty(calendarEvent.Location))
                lines.Add("LOCATION:" + Escape(calendarEvent.Location));
            if (!string.IsNullOrEmpty(calendarEvent.Description))
                lines.Add("DESCRIPTION:" + Escape(calendarEvent.Description));
            lines.Add("END:VEVENT");
        }

        lines.Add("END:VCALENDAR");

        var calendar = new StringBuilder();
        foreach (var line in lines)
            Fold(calendar, line);
        return calendar.ToString();
    }

    //an all-day event has dates without a time zone; any other instant is written in UTC
    private static string DateProperty(string name, DateTime value, bool allDay)
    {
        return allDay
            ? $"{name};VALUE=DATE:{value.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}"
            : $"{name}:{Instant(value)}";
    }

    private static string Instant(DateTime value)
    {
        var utc = value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();
        return utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
    }

    private static string Escape(string value)
    {
        return value.Replace(@"\", @"\\").Replace(";", @"\;").Replace(",", @"\,")
            .Replace("\r\n", @"\n").Replace("\n", @"\n").Replace("\r", @"\n");
    }

    //lines end with CRLF; a long line goes on in lines that begin with a space, never splitting a character
    private static void Fold(StringBuilder calendar, string line)
    {
        var lineBytes = 0;
        var index = 0;
        while (index < line.Length)
        {
            var length = char.IsSurrogatePair(line, index) ? 2 : 1;
            var bytes = Encoding.UTF8.GetByteCount(line.AsSpan(index, length));
            if (lineBytes + bytes > MaxLineBytes)
            {
                calendar.Append("\r\n ");
                lineBytes = 1;
            }

            calendar.Append(line, index, length);
            lineBytes += bytes;
            index += length;
        }

        calendar.Append("\r\n");
    }
}
