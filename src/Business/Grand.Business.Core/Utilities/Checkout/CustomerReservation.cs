namespace Grand.Business.Core.Utilities.Checkout;

/// <summary>
///     What one order item of a customer booked: the slots of a reservation product, taken together
/// </summary>
public class CustomerReservation
{
    public string OrderId { get; set; } = null!;

    /// <summary>
    ///     Gets or sets the order item the slots are booked for; empty for slots booked before it was kept
    /// </summary>
    public string? OrderItemId { get; set; }

    public string ProductId { get; set; } = null!;

    /// <summary>
    ///     Gets or sets the date of the first slot
    /// </summary>
    public DateTime FirstDate { get; set; }

    /// <summary>
    ///     Gets or sets the date of the last slot
    /// </summary>
    public DateTime LastDate { get; set; }

    public string? Resource { get; set; }
    public string? Parameter { get; set; }
}
