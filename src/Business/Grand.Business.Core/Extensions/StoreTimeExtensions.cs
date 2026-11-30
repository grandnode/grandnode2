namespace Grand.Business.Core.Extensions;

/// <summary>
///     Conversions between an instant and the wall-clock time of a store's time zone
/// </summary>
public static class StoreTimeExtensions
{
    /// <summary>
    ///     Gets the store's wall-clock time of an instant. A stored date is read back in UTC (MongoDB) or local time
    ///     (LiteDB); a date of unspecified kind is taken as UTC.
    /// </summary>
    /// <returns>The store time, of unspecified kind</returns>
    public static DateTime ToStoreTime(this DateTime instant, TimeZoneInfo storeTimeZone)
    {
        var utc = instant.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(instant, DateTimeKind.Utc)
            : instant.ToUniversalTime();
        return DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(utc, storeTimeZone), DateTimeKind.Unspecified);
    }

    /// <summary>
    ///     Gets the instant of a store's wall-clock time, whatever kind the time has. A time skipped when the clocks
    ///     go forward is moved to the first time that exists.
    /// </summary>
    /// <returns>The instant, in UTC</returns>
    public static DateTime StoreTimeToUtc(this DateTime storeTime, TimeZoneInfo storeTimeZone)
    {
        var time = DateTime.SpecifyKind(storeTime, DateTimeKind.Unspecified);
        while (storeTimeZone.IsInvalidTime(time))
            time = time.AddMinutes(15);
        return TimeZoneInfo.ConvertTimeToUtc(time, storeTimeZone);
    }
}
