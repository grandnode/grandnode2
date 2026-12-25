using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Discounts;
using Grand.Domain.Orders;

namespace Grand.Business.Core.Utilities.Checkout;

/// <summary>
///     What an order attempt took of the stock, the reservation slots, the limited discounts, the gift vouchers and the
///     loyalty points, so it can be given back as a whole
/// </summary>
public class CheckoutClaim
{
    /// <summary>
    ///     The identifier the order is inserted with
    /// </summary>
    public required string OrderId { get; init; }

    public required string OrderCode { get; init; }
    public required string CustomerId { get; init; }
    public required string StoreId { get; init; }

    /// <summary>
    ///     Everything the order spends was taken; when false, nothing is held
    /// </summary>
    public bool Succeeded { get; set; }

    /// <summary>
    ///     The resource key of the reason a refused claim can name, else null
    /// </summary>
    public string? Refusal { get; set; }

    public IList<ClaimedStock> Stock { get; } = new List<ClaimedStock>();

    /// <summary>
    ///     Slots may carry the order id: set before the first booking is written, so one that failed partway is given
    ///     back too
    /// </summary>
    public bool ReservationSlotsBooked { get; set; }

    /// <summary>
    ///     The reservation lines booked or tried; given back, their cart items hold their slots again
    /// </summary>
    public IList<ClaimedReservation> Reservations { get; } = new List<ClaimedReservation>();

    public IList<DiscountUsageHistory> DiscountUsages { get; } = new List<DiscountUsageHistory>();
    public IList<string> GiftVoucherIds { get; } = new List<string>();
    public int LoyaltyPoints { get; set; }
}

/// <summary>
///     A quantity reserved for one cart line
/// </summary>
public record ClaimedStock(Product Product, int Quantity, IList<CustomAttribute> Attributes, string? WarehouseId);

/// <summary>
///     A reservation cart line the claim booked slots for
/// </summary>
public record ClaimedReservation(Product Product, ShoppingCartItem ShoppingCartItem);
