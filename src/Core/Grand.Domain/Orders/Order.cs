using Grand.Domain.Localization;
using Grand.Domain.Affiliates;
using Grand.Domain.Stores;
using Grand.Domain.Customers;
using Grand.Domain.Audit;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Domain.Tax;

namespace Grand.Domain.Orders;

/// <summary>
///     Represents an order
/// </summary>
public class Order : BaseEntity
{
    private ICollection<OrderItem>? _orderItems;
    private ICollection<string>? _orderTags;
    private ICollection<OrderTax>? _orderTaxes;

    #region Properties

    /// <summary>
    ///     Gets or sets the order identifier
    /// </summary>
    public Guid OrderGuid { get; set; }

    /// <summary>
    ///     Gets or sets the order identifier
    /// </summary>
    [AuditName]
    public int OrderNumber { get; set; }

    /// <summary>
    ///     Gets or sets the order code
    /// </summary>
    public string? Code { get; set; }

    /// <summary>
    ///     Gets or sets the buyer's own purchase order number
    /// </summary>
    public string? PurchaseOrderNumber { get; set; }

    /// <summary>
    ///     Gets or sets the store identifier
    /// </summary>
    [AuditReference(typeof(Store))]
    public string? StoreId { get; set; }

    /// <summary>
    ///     Gets or sets the customer identifier
    /// </summary>
    [AuditReference(typeof(Customer))]
    public string? CustomerId { get; set; }

    /// <summary>
    ///     Gets or sets the owner identifier
    /// </summary>
    [AuditReference(typeof(Customer))]
    public string? OwnerId { get; set; }

    /// <summary>
    ///     Gets or sets the sales employee identifier
    /// </summary>
    public string? SeId { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether a customer chose "pick up in store" shipping option
    /// </summary>
    public bool PickUpInStore { get; set; }

    /// <summary>
    ///     Gets or sets an order status identifier
    /// </summary>
    [AuditReference(typeof(OrderStatus), Key = nameof(OrderStatus.StatusId))]
    public int OrderStatusId { get; set; }

    /// <summary>
    ///     Gets or sets when the order's cancellation started to give back what the order took. Its status changes last,
    ///     so an order that has this and is not cancelled was interrupted: it can only be cancelled again
    /// </summary>
    public DateTime? CancellationStartedOnUtc { get; set; }

    /// <summary>
    ///     Gets or sets the shipping status identifier
    /// </summary>
    public ShippingStatus ShippingStatusId { get; set; }

    /// <summary>
    ///     Gets or sets the payment status identifier
    /// </summary>
    public PaymentStatus PaymentStatusId { get; set; }

    /// <summary>
    ///     Gets or sets the payment method system name
    /// </summary>
    public string? PaymentMethodSystemName { get; set; }

    public string? PaymentOptionAttribute { get; set; }

    /// <summary>
    ///     Gets or sets the customer currency code (at the moment of order placing)
    /// </summary>
    public string? CustomerCurrencyCode { get; set; }

    /// <summary>
    ///     Gets or sets the primary currency code (at the moment of order placing)
    /// </summary>
    public string? PrimaryCurrencyCode { get; set; }

    /// <summary>
    ///     Gets or sets the currency rate
    /// </summary>
    public double CurrencyRate { get; set; }

    /// <summary>
    ///     Gets or sets the currency rate
    /// </summary>
    public double Rate { get; set; }

    /// <summary>
    ///     Gets or sets the customer tax display type identifier
    /// </summary>
    public TaxDisplayType CustomerTaxDisplayTypeId { get; set; }

    /// <summary>
    ///     Gets or sets the VAT number
    /// </summary>
    public string? VatNumber { get; set; }

    /// <summary>
    ///     Gets or sets the VAT number status id
    /// </summary>
    public int VatNumberStatusId { get; set; }

    /// <summary>
    ///     Gets or sets the Company name
    /// </summary>
    public string? CompanyName { get; set; }

    /// <summary>
    ///     Gets or sets the CustomerEmail
    /// </summary>
    public string? CustomerEmail { get; set; }

    /// <summary>
    ///     Gets or sets the FirstName
    /// </summary>
    public string? FirstName { get; set; }

    /// <summary>
    ///     Gets or sets the LastName
    /// </summary>
    public string? LastName { get; set; }

    /// <summary>
    ///     Gets or sets the order subtotal (incl tax)
    /// </summary>
    public double OrderSubtotalInclTax { get; set; }

    /// <summary>
    ///     Gets or sets the order subtotal (excl tax)
    /// </summary>
    public double OrderSubtotalExclTax { get; set; }

    /// <summary>
    ///     Gets or sets the order subtotal discount (incl tax)
    /// </summary>
    public double OrderSubTotalDiscountInclTax { get; set; }

    /// <summary>
    ///     Gets or sets the order subtotal discount (excl tax)
    /// </summary>
    public double OrderSubTotalDiscountExclTax { get; set; }

    /// <summary>
    ///     Gets or sets the order shipping (incl tax)
    /// </summary>
    public double OrderShippingInclTax { get; set; }

    /// <summary>
    ///     Gets or sets the order shipping (excl tax)
    /// </summary>
    public double OrderShippingExclTax { get; set; }

    /// <summary>
    ///     Gets or sets the payment method additional fee (incl tax)
    /// </summary>
    public double PaymentMethodAdditionalFeeInclTax { get; set; }

    /// <summary>
    ///     Gets or sets the payment method additional fee (excl tax)
    /// </summary>
    public double PaymentMethodAdditionalFeeExclTax { get; set; }

    /// <summary>
    ///     Gets or sets the order tax
    /// </summary>
    public double OrderTax { get; set; }

    /// <summary>
    ///     Gets or sets the order discount (applied to order total)
    /// </summary>
    public double OrderDiscount { get; set; }

    /// <summary>
    ///     Gets or sets the order total
    /// </summary>
    public double OrderTotal { get; set; }

    /// <summary>
    ///     Gets or sets the paid amount
    /// </summary>
    public double PaidAmount { get; set; }

    /// <summary>
    ///     Gets or sets the paid date and time
    /// </summary>
    public DateTime? PaidDateUtc { get; set; }

    /// <summary>
    ///     Gets or sets the date the payment is due; set only when the order is bought on credit
    /// </summary>
    public DateTime? PaymentDueDateUtc { get; set; }

    /// <summary>
    ///     Gets or sets when the customer was reminded that the payment falls due; cleared when the due date changes
    /// </summary>
    public DateTime? PaymentReminderSentOnUtc { get; set; }

    /// <summary>
    ///     Gets or sets when the customer was told that the payment is overdue; cleared when the due date changes
    /// </summary>
    public DateTime? PaymentOverdueNoticeSentOnUtc { get; set; }

    /// <summary>
    ///     Gets or sets the refunded amount
    /// </summary>
    public double RefundedAmount { get; set; }

    /// <summary>
    ///     Gets or sets the value indicating whether loyalty points were earned for this order
    /// </summary>
    public bool LoyaltyPointsWereAdded { get; set; }

    public int RedeemedLoyaltyPoints { get; set; }

    public double RedeemedLoyaltyPointsAmount { get; set; }

    /// Gets or sets the value indicating for calculated loyalty points
    public int CalcLoyaltyPoints { get; set; }

    /// <summary>
    ///     Gets or sets the checkout attribute description
    /// </summary>
    public string? CheckoutAttributeDescription { get; set; }

    public IList<CustomAttribute> CheckoutAttributes { get; set; } = new List<CustomAttribute>();

    /// <summary>
    ///     Gets or sets the customer language identifier
    /// </summary>
    [AuditReference(typeof(Language))]
    public string? CustomerLanguageId { get; set; }

    /// <summary>
    ///     Gets or sets the affiliate identifier
    /// </summary>
    [AuditReference(typeof(Affiliate))]
    public string? AffiliateId { get; set; }

    /// <summary>
    ///     Gets or sets the customer IP address
    /// </summary>
    public string? CustomerIp { get; set; }

    /// <summary>
    ///     Gets or sets the shipping method
    /// </summary>
    public string? ShippingMethod { get; set; }

    /// <summary>
    ///     Gets or sets the Shipping rate  method identifier
    /// </summary>
    public string? ShippingRateProviderSystemName { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the entity has been deleted
    /// </summary>
    public bool Deleted { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the entity has been imported
    /// </summary>
    public bool Imported { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the order is recurring
    /// </summary>
    public bool IsRecurring { get; set; }

    /// <summary>
    ///     Gets or sets the cycle length
    /// </summary>
    public int RecurringCycleLength { get; set; }

    /// <summary>
    ///     Gets or sets the cycle period
    /// </summary>
    public RecurringCyclePeriod RecurringCyclePeriodId { get; set; }

    /// <summary>
    ///     Gets or sets the total cycles
    /// </summary>
    public int RecurringTotalCycles { get; set; }

    /// <summary>
    ///     Gets or sets the total cycles
    /// </summary>
    public int RecurringUseCycles { get; set; }

    /// <summary>
    ///     Gets or sets the order the customer placed, on an order paying a later cycle of its recurring payment
    /// </summary>
    public string? InitialOrderId { get; set; }

    /// <summary>
    ///     Gets or sets the recurring payment cycle the order pays: 1 on the initial order, 0 when not recurring
    /// </summary>
    public int RecurringCycleNumber { get; set; }

    /// <summary>
    ///     Gets or sets the Shipping Option description (customer friendly string)
    /// </summary>
    public string? ShippingOptionAttributeDescription { get; set; }

    /// <summary>
    ///     Gets or sets the Shipping Option (developer friendly string)
    /// </summary>
    public string? ShippingOptionAttribute { get; set; }

    #endregion

    #region Navigation properties

    /// <summary>
    ///     Gets or sets the billing address
    /// </summary>
    public virtual Address? BillingAddress { get; set; }

    /// <summary>
    ///     Gets or sets the shipping address
    /// </summary>
    public virtual Address? ShippingAddress { get; set; }

    /// <summary>
    ///     Gets or sets the pickup point
    /// </summary>
    public virtual PickupPoint? PickupPoint { get; set; }

    /// <summary>
    ///     Gets or sets order items
    /// </summary>
    public virtual ICollection<OrderItem> OrderItems {
        get => _orderItems ??= new List<OrderItem>();
        protected set => _orderItems = value;
    }

    /// <summary>
    ///     Gets or sets order taxes
    /// </summary>
    public virtual ICollection<OrderTax> OrderTaxes {
        get => _orderTaxes ??= new List<OrderTax>();
        protected set => _orderTaxes = value;
    }

    /// <summary>
    ///     Gets or sets the order's tags
    /// </summary>
    public virtual ICollection<string> OrderTags {
        get => _orderTags ??= new List<string>();
        protected set => _orderTags = value;
    }

    #endregion
}