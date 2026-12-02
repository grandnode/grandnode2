using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;

namespace Grand.Business.Core.Extensions;

public static class ProductReservationExtensions
{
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

        return lastEndDates.OrderBy(x => x.Key)
            .Select(x => new ReservationAvailableDate(x.Key, x.Value, []))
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
            .Select(g => new ReservationAvailableDate(g.Key, null, g.OrderBy(x => x.Time)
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
    ///     the store's midnight, an hour or minute product's from now
    /// </summary>
    public static DateTime FirstBookableSlot(this Product product, DateTime utcNow, TimeZoneInfo storeTimeZone)
    {
        return product.IntervalUnitId == IntervalUnit.Day
            ? utcNow.ToStoreTime(storeTimeZone).Date.StoreTimeToUtc(storeTimeZone)
            : utcNow;
    }

    /// <summary>
    ///     Gets the state of a slot at a moment: booked by an order, held by a cart until its hold ends, or free
    /// </summary>
    public static ReservationState State(this ProductReservation slot, DateTime utcNow)
    {
        if (!string.IsNullOrEmpty(slot.OrderId))
            return ReservationState.Booked;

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
    ///     Gets the store dates that a rental period covers. A day slot is the store's midnight and the rental dates
    ///     of a cart item are store midnights too, all stored as UTC: a day is the store date of an instant, which
    ///     a clock change between two days does not shift.
    /// </summary>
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
