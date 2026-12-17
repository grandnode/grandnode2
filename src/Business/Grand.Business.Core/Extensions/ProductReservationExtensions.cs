using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;
using System.Net;

namespace Grand.Business.Core.Extensions;

public static class ProductReservationExtensions
{
    /// <summary>
    ///     The most days a product's minimum or maximum length of a range by days counts
    /// </summary>
    public const int MaxReservationDays = 365;

    /// <summary>
    ///     The most hours a product's lead time counts
    /// </summary>
    public const int MaxReservationLeadTimeHours = 24 * 365;

    /// <summary>
    ///     The most days a product's horizon counts
    /// </summary>
    public const int MaxReservationHorizonDays = 3650;

    /// <summary>
    ///     The most characters of the note staff block a slot with
    /// </summary>
    public const int MaxBlockedNoteLength = 400;

    /// <summary>
    ///     Gets the resource of the warning for a cart item whose slots are no longer free: an hour or minute item books
    ///     its slot, a day item a free resource for its period
    /// </summary>
    public static string SlotsTakenResource(this ShoppingCartItem shoppingCartItem)
    {
        return string.IsNullOrEmpty(shoppingCartItem.ReservationId)
            ? "ShoppingCart.Reservation.NoFreeReservationsInThisPeriod"
            : "ShoppingCart.Reservation.AlreadyReserved";
    }

    /// <summary>
    ///     Finds the first resource whose reservations cover the whole rental period, or null when none is free
    /// </summary>
    public static IGrouping<string?, ProductReservation>? FindGroupToBook(
        this IEnumerable<ProductReservation> reservations, Product product, DateTime rentalStartDate,
        DateTime rentalEndDate, TimeZoneInfo storeTimeZone)
    {
        var bookedDays = BookedDays(product, rentalStartDate, rentalEndDate, storeTimeZone).ToList();
        foreach (var group in reservations.GroupBy(x => x.Resource))
        {
            var freeDays = group.Select(x => x.Date.ToStoreTime(storeTimeZone).Date).ToHashSet();
            if (bookedDays.All(day => freeDays.Contains(day)))
                return group;
        }

        return null;
    }

    /// <summary>
    ///     Gets the slot dates a query must read for a rental period: a day either side covers the offset of any
    ///     store's time zone, the store dates of the slots read are compared in memory
    /// </summary>
    /// <returns>Earliest slot date (inclusive) and the date the range ends before (exclusive)</returns>
    public static (DateTime From, DateTime To) SlotRangeOfRentalPeriod(DateTime rentalStartDate,
        DateTime rentalEndDate)
    {
        return (rentalStartDate.Date.AddDays(-1), rentalEndDate.Date.AddDays(2));
    }

    /// <summary>
    ///     Gets the store dates free slots of a product by days start a range on, each with the last end date a range
    ///     starting on it can take on one resource: the end of the run of free days that follows it, a day later when
    ///     the end date is not booked
    /// </summary>
    /// <returns>One entry per date, the earliest first</returns>
    public static IList<ReservationAvailableDate> AvailableDays(this IEnumerable<ProductReservation> freeSlots,
        Product product, TimeZoneInfo storeTimeZone)
    {
        var lastEndDates = new Dictionary<DateTime, DateTime>();
        //the resources as FindGroupToBook groups them: a range books one
        foreach (var group in freeSlots.GroupBy(x => x.Resource))
        {
            DateTime runEnd = default, nextDay = default;
            //walked from the last day back: a day followed by a free one ends where that one does
            foreach (var day in group.Select(x => x.Date.ToStoreTime(storeTimeZone).Date).Distinct()
                         .OrderDescending())
            {
                if (day.AddDays(1) != nextDay)
                    runEnd = day;
                nextDay = day;

                var lastEndDate = product.IncBothDate ? runEnd : runEnd.AddDays(1);
                if (!lastEndDates.TryGetValue(day, out var known) || lastEndDate > known)
                    lastEndDates[day] = lastEndDate;
            }
        }

        //a range keeps the product's length: a date whose run is shorter than the minimum starts none
        return lastEndDates.OrderBy(x => x.Key)
            .Select(x => new ReservationAvailableDate(x.Key, product.FirstEndDate(x.Key),
                product.LastEndDate(x.Key) is { } longest && longest < x.Value ? longest : x.Value, []))
            .Where(x => x.FirstEndDate <= x.LastEndDate)
            .ToList();
    }

    /// <summary>
    ///     Gets the free slots of a product by minutes or hours by their store dates, at their store times
    /// </summary>
    /// <returns>One entry per date, the earliest first, its slots the earliest first</returns>
    public static IList<ReservationAvailableDate> AvailableSlots(this IEnumerable<ProductReservation> freeSlots,
        TimeZoneInfo storeTimeZone)
    {
        return freeSlots
            .Select(x => (Slot: x, Time: x.Date.ToStoreTime(storeTimeZone)))
            .GroupBy(x => x.Time.Date)
            .OrderBy(x => x.Key)
            .Select(g => new ReservationAvailableDate(g.Key, null, null, g.OrderBy(x => x.Time)
                .Select(x => new ReservationAvailableSlot(x.Slot.Id, x.Time, x.Slot.Parameter, x.Slot.Duration))
                .ToList()))
            .ToList();
    }

    /// <summary>
    ///     Gets the reservations of a resource that fall within the rental period
    /// </summary>
    public static IEnumerable<ProductReservation> InRentalPeriod(this IEnumerable<ProductReservation> reservations,
        Product product, DateTime rentalStartDate, DateTime rentalEndDate, TimeZoneInfo storeTimeZone)
    {
        var bookedDays = BookedDays(product, rentalStartDate, rentalEndDate, storeTimeZone).ToHashSet();
        return reservations.Where(x => bookedDays.Contains(x.Date.ToStoreTime(storeTimeZone).Date));
    }

    /// <summary>
    ///     Gets the earliest slot a customer may book now: a day product's from the store's today, which began at
    ///     the store's midnight, an hour or minute product's from now; with a lead time, no sooner than its hours
    ///     from now, which a day starts at its midnight
    /// </summary>
    public static DateTime FirstBookableSlot(this Product product, DateTime utcNow, TimeZoneInfo storeTimeZone)
    {
        if (LeadTimeHours(product) > 0)
            return utcNow.AddHours(LeadTimeHours(product));

        return product.IntervalUnitId == IntervalUnit.Day
            ? utcNow.ToStoreTime(storeTimeZone).Date.StoreTimeToUtc(storeTimeZone)
            : utcNow;
    }

    /// <summary>
    ///     Gets the last store date a reservation may start on now by the product's horizon, or null when it has none
    /// </summary>
    public static DateTime? LastBookableDate(this Product product, DateTime utcNow, TimeZoneInfo storeTimeZone)
    {
        return HorizonDays(product) > 0
            ? utcNow.ToStoreTime(storeTimeZone).Date.AddDays(HorizonDays(product))
            : null;
    }

    /// <summary>
    ///     Gets the first end date of a range by days starting on a store date: a day later, the same date when both
    ///     dates are booked, and the product's minimum length of days
    /// </summary>
    public static DateTime FirstEndDate(this Product product, DateTime startDate)
    {
        return startDate.AddDays(EndDateOffset(product, Math.Max(product.MinimumDays(), 1)));
    }

    /// <summary>
    ///     Gets the last end date of a range by days starting on a store date by the product's maximum length of days,
    ///     or null when it has none
    /// </summary>
    public static DateTime? LastEndDate(this Product product, DateTime startDate)
    {
        var maximumDays = Math.Clamp(product.ReservationMaximumDays, 0, MaxReservationDays);
        return maximumDays > 0
            ? startDate.AddDays(EndDateOffset(product, maximumDays))
            : null;
    }

    /// <summary>
    ///     Finds the first booking rule of the product a reservation breaks: it starts sooner than the lead time or
    ///     later than the horizon, or a range by days is shorter or longer than the product allows
    /// </summary>
    /// <param name="product">Reservation product</param>
    /// <param name="startUtc">Instant the reservation starts at, a day at the store's midnight</param>
    /// <param name="endUtc">Instant of the end date of a range by days; null for a slot</param>
    /// <param name="utcNow">Current instant</param>
    /// <param name="storeTimeZone">Store's time zone</param>
    /// <returns>The rule broken, or null when the reservation keeps them all</returns>
    public static BrokenBookingRule? FindBrokenBookingRule(this Product product, DateTime startUtc, DateTime? endUtc,
        DateTime utcNow, TimeZoneInfo storeTimeZone)
    {
        if (LeadTimeHours(product) > 0 && startUtc < product.FirstBookableSlot(utcNow, storeTimeZone))
            return new BrokenBookingRule("ShoppingCart.Reservation.LeadTime", product.ReservationLeadTimeHours);

        var startDate = startUtc.ToStoreTime(storeTimeZone).Date;
        if (startDate > product.LastBookableDate(utcNow, storeTimeZone))
            return new BrokenBookingRule("ShoppingCart.Reservation.Horizon", product.ReservationHorizonDays);

        if (!endUtc.HasValue)
            return null;

        var endDate = endUtc.Value.ToStoreTime(storeTimeZone).Date;
        if (product.MinimumDays() > 0 && endDate < product.FirstEndDate(startDate))
            return new BrokenBookingRule("ShoppingCart.Reservation.MinimumDays", product.ReservationMinimumDays);
        if (endDate > product.LastEndDate(startDate))
            return new BrokenBookingRule("ShoppingCart.Reservation.MaximumDays", product.ReservationMaximumDays);

        return null;
    }

    /// <summary>
    ///     Gets the state of a slot at a moment: booked by an order, blocked by staff, held by a cart until its hold
    ///     ends, or free
    /// </summary>
    public static ReservationState State(this ProductReservation slot, DateTime utcNow)
    {
        if (!string.IsNullOrEmpty(slot.OrderId))
            return ReservationState.Booked;

        if (slot.IsBlocked)
            return ReservationState.Blocked;

        //a stored date is read back in UTC (MongoDB) or local time (LiteDB)
        return slot.HeldUntilUtc.HasValue && slot.HeldUntilUtc.Value.ToUniversalTime() > utcNow
            ? ReservationState.Held
            : ReservationState.Free;
    }

    /// <summary>
    ///     Gets a reservation date as the store shows it: in the store's time zone, in the reservation date format, in
    ///     the culture given (the current one when none)
    /// </summary>
    public static string FormatReservationDate(this DateTime date, TimeZoneInfo storeTimeZone, string? format,
        IFormatProvider? culture = null)
    {
        return date.ToStoreTime(storeTimeZone).ToString(format, culture);
    }

    /// <summary>
    ///     Gets the end of a cart hold as the store shows it: in the store's time zone, the time only when the hold
    ///     ends on the store's today, otherwise with its date
    /// </summary>
    public static string FormatHeldUntil(this DateTime heldUntilUtc, TimeZoneInfo storeTimeZone, DateTime utcNow)
    {
        var heldUntil = heldUntilUtc.ToStoreTime(storeTimeZone);
        return heldUntil.ToString(heldUntil.Date == utcNow.ToStoreTime(storeTimeZone).Date ? "t" : "g");
    }

    /// <summary>
    ///     Gets what an order item says of the reservation a cart item books: its dates as the store shows them, then
    ///     the parameter and the duration of its slot, a line each
    /// </summary>
    public static string FormatReservationInfo(this ShoppingCartItem shoppingCartItem, TimeZoneInfo storeTimeZone,
        string? format)
    {
        var start = shoppingCartItem.RentalStartDateUtc;
        var end = shoppingCartItem.RentalEndDateUtc;
        var reservationInfo = end == null || end == default(DateTime)
            ? start?.FormatReservationDate(storeTimeZone, format) ?? ""
            : start?.FormatReservationDate(storeTimeZone, format) + " - " +
              end.Value.FormatReservationDate(storeTimeZone, format);

        if (!string.IsNullOrEmpty(shoppingCartItem.Parameter))
            reservationInfo += "<br>" + WebUtility.HtmlEncode(shoppingCartItem.Parameter);

        if (!string.IsNullOrEmpty(shoppingCartItem.Duration))
            reservationInfo += "<br>" + WebUtility.HtmlEncode(shoppingCartItem.Duration);

        return reservationInfo;
    }

    /// <summary>
    ///     Gets the days a range by days is priced for: the nights between its dates, and its end date too when the
    ///     product books both dates
    /// </summary>
    /// <param name="product">Reservation product by days</param>
    /// <param name="rentalStartDate">Instant of the start date, the store's midnight</param>
    /// <param name="rentalEndDate">Instant of the end date, the store's midnight</param>
    public static int RentalDays(this Product product, DateTime rentalStartDate, DateTime rentalEndDate)
    {
        //the dates are the store's midnights: a clock change between them adds or takes an hour
        var days = (int)Math.Round((rentalEndDate - rentalStartDate).TotalDays, MidpointRounding.AwayFromZero);
        return product.IncBothDate ? days + 1 : days;
    }

    /// <summary>
    ///     Gets the store dates that a rental period covers. A day slot is the store's midnight and the rental dates
    ///     of a cart item are store midnights too, all stored as UTC: a day is the store date of an instant, which
    ///     a clock change between two days does not shift.
    /// </summary>
    /// <summary>
    ///     Gets the product's minimum length of a range by days, from 0 to the most it counts
    /// </summary>
    public static int MinimumDays(this Product product)
    {
        return Math.Clamp(product.ReservationMinimumDays, 0, MaxReservationDays);
    }

    //a value out of range, set by an import or the API, counts as its nearest bound, so no date overflows
    private static int LeadTimeHours(Product product)
    {
        return Math.Clamp(product.ReservationLeadTimeHours, 0, MaxReservationLeadTimeHours);
    }

    private static int HorizonDays(Product product)
    {
        return Math.Clamp(product.ReservationHorizonDays, 0, MaxReservationHorizonDays);
    }

    //the days from the start date to the end date of a range of so many days: the last day itself when both dates
    //are booked, the day after it otherwise
    private static int EndDateOffset(Product product, int days)
    {
        return product.IncBothDate ? days - 1 : days;
    }

    private static IEnumerable<DateTime> BookedDays(Product product, DateTime rentalStartDate, DateTime rentalEndDate,
        TimeZoneInfo storeTimeZone)
    {
        var includeEndDate = product.IncBothDate && product.IntervalUnitId == IntervalUnit.Day;
        var endDate = rentalEndDate.ToStoreTime(storeTimeZone).Date;
        for (var iterator = rentalStartDate.ToStoreTime(storeTimeZone).Date;
             includeEndDate ? iterator <= endDate : iterator < endDate;
             iterator = iterator.AddDays(1))
            yield return iterator;
    }
}
