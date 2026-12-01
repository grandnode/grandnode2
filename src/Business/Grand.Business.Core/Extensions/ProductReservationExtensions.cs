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
    ///     Gets a reservation date as the store shows it: in the store's time zone, in the reservation date format
    /// </summary>
    public static string FormatReservationDate(this DateTime date, TimeZoneInfo storeTimeZone, string? format)
    {
        return date.ToStoreTime(storeTimeZone).ToString(format);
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
