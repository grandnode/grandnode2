using Grand.Domain.Vendors;
using Grand.Domain.Stores;
using Grand.Domain.Customers;
using Grand.Domain.Audit;
using Grand.Domain.Common;

namespace Grand.Domain.Orders;

/// <summary>
///     Represents a merchandise return
/// </summary>
public class MerchandiseReturn : BaseEntity
{
    [AuditName]
    public int ReturnNumber { get; set; }

    /// <summary>
    ///     Gets or sets the ExternalId
    /// </summary>
    public string? ExternalId { get; set; }

    /// <summary>
    ///     Gets or sets the store identifier
    /// </summary>
    [AuditReference(typeof(Store))]
    public string? StoreId { get; set; }

    /// <summary>
    ///     Gets or sets the order item identifier
    /// </summary>
    [AuditReference(typeof(Order))]
    public string OrderId { get; set; } = null!;

    /// <summary>
    ///     Gets or sets the owner item identifier
    /// </summary>
    [AuditReference(typeof(Customer))]
    public string? OwnerId { get; set; }

    /// <summary>
    ///     Gets or sets the sales employee identifier
    /// </summary>
    public string? SeId { get; set; }

    /// <summary>
    ///     Gets or sets the merchandise return items
    /// </summary>
    public IList<MerchandiseReturnItem> MerchandiseReturnItems { get; set; } = new List<MerchandiseReturnItem>();

    /// <summary>
    ///     Gets or sets the customer identifier
    /// </summary>
    [AuditReference(typeof(Customer))]
    public string CustomerId { get; set; } = null!;

    /// <summary>
    ///     Gets or sets the vendor item identifier
    /// </summary>
    [AuditReference(typeof(Vendor))]
    public string? VendorId { get; set; }

    /// <summary>
    ///     Gets or sets the customer comments
    /// </summary>
    public string? CustomerComments { get; set; }

    /// <summary>
    ///     Gets or sets the staff notes
    /// </summary>
    public string? StaffNotes { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the return is a withdrawal from the contract the customer declared
    ///     online; CreatedOnUtc is when the declaration was received, from which the store owes the refund
    /// </summary>
    public bool ContractWithdrawal { get; set; }

    /// <summary>
    ///     Gets or sets the return status identifier
    /// </summary>
    public int MerchandiseReturnStatusId { get; set; }

    /// <summary>
    ///     Gets or sets the return status
    /// </summary>
    public MerchandiseReturnStatus MerchandiseReturnStatus {
        get => (MerchandiseReturnStatus)MerchandiseReturnStatusId;
        set => MerchandiseReturnStatusId = (int)value;
    }

    /// <summary>
    ///     Gets or sets the pickup date
    /// </summary>
    public DateTime PickupDate { get; set; }

    /// <summary>
    ///     Gets or sets the pickup address
    /// </summary>
    public Address? PickupAddress { get; set; }

    /// <summary>
    ///     Gets or sets how the items are sent back; null when no return shipping was chosen
    /// </summary>
    public MerchandiseReturnShipping? ReturnShipping { get; set; }

    /// <summary>
    ///     Gets or sets the money given back for the return; null until a refund is started
    /// </summary>
    public MerchandiseReturnRefund? Refund { get; set; }

    /// <summary>
    ///     Gets or sets the statuses the return reached after it was submitted, oldest first; empty for a return
    ///     changed before they were recorded
    /// </summary>
    public IList<MerchandiseReturnStatusChange> StatusHistory { get; set; } = new List<MerchandiseReturnStatusChange>();
}