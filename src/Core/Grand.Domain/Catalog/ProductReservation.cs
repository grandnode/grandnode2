using Grand.Domain.Orders;
using Grand.Domain.Audit;
using Grand.Domain.Customers;

namespace Grand.Domain.Catalog;

/// <summary>
///     Represents a product reservation
/// </summary>
public class ProductReservation : BaseEntity
{
    /// <summary>
    ///     Gets or sets the product identifier
    /// </summary>
    [AuditReference(typeof(Product))]
    public string ProductId { get; set; } = null!;

    /// <summary>
    ///     Gets or sets the reservation date
    /// </summary>
    public DateTime Date { get; set; }

    /// <summary>
    ///     Gets or sets the order id
    /// </summary>
    [AuditReference(typeof(Order))]
    public string? OrderId { get; set; }

    /// <summary>
    ///     Gets or sets the order item the slot is booked for
    /// </summary>
    public string? OrderItemId { get; set; }

    /// <summary>
    ///     Gets or sets the shopping cart item holding the slot
    /// </summary>
    public string? ShoppingCartItemId { get; set; }

    /// <summary>
    ///     Gets or sets the customer whose cart holds the slot
    /// </summary>
    [AuditReference(typeof(Customer))]
    public string? HeldByCustomerId { get; set; }

    /// <summary>
    ///     Gets or sets the end of the cart hold; afterwards the slot is free for other customers again
    /// </summary>
    public DateTime? HeldUntilUtc { get; set; }

    /// <summary>
    ///     Gets or sets when the reminder of the booking was handled: sent, or found not due (the reservation booked
    ///     too late or already begun)
    /// </summary>
    public DateTime? ReminderSentOnUtc { get; set; }

    /// <summary>
    ///     Gets or sets whether staff took the slot out of sale: no cart can hold it and no order can book it
    /// </summary>
    public bool IsBlocked { get; set; }

    /// <summary>
    ///     Gets or sets why staff took the slot out of sale
    /// </summary>
    public string? BlockedNote { get; set; }

    /// <summary>
    ///     Gets or sets resource name
    /// </summary>
    public string? Resource { get; set; }

    /// <summary>
    ///     Gets or sets parameter name
    /// </summary>
    public string? Parameter { get; set; }

    /// <summary>
    ///     Gets or sets duration
    /// </summary>
    public string? Duration { get; set; }
}