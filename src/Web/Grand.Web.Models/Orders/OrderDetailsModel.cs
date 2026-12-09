using Grand.Infrastructure.Models;
using Grand.Web.Models.Common;
using Grand.Web.Models.Media;

namespace Grand.Web.Models.Orders;

public class OrderDetailsModel : BaseEntityModel
{
    public bool PdfInvoiceDisabled { get; set; }

    /// <summary>
    ///     Shown through the link sent to a guest's order: only reading it and paying for it are offered
    /// </summary>
    public bool GuestLink { get; set; }

    /// <summary>
    ///     Gets or sets the recurring payment cycle: 1 on the order the customer placed, 2 and more on the orders
    ///     the payment provider charged afterwards, 0 on an ordinary order
    /// </summary>
    public int RecurringCycleNumber { get; set; }

    /// <summary>
    ///     Gets or sets the initial order of a cycle order; empty when it cannot be opened
    /// </summary>
    public string? InitialOrderId { get; set; }

    public int InitialOrderNumber { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the order's own customer is shown the way to the recurring
    ///     payments tab
    /// </summary>
    public bool ShowRecurringPaymentsLink { get; set; }

    /// <summary>
    ///     Whether the order has returns, which a guest who came with the link reaches from the page
    /// </summary>
    public bool HasMerchandiseReturns { get; set; }

    public bool UserCanCancelUnpaidOrder { get; set; }

    /// <summary>
    ///     Why the order waits for the store's decision; empty once it is decided, and for a company's request
    /// </summary>
    public IList<string> OrderApprovalReasons { get; set; } = new List<string>();

    /// <summary>
    ///     The store's note on its decision
    /// </summary>
    public string? OrderApprovalComment { get; set; }

    /// <summary>
    ///     The buyer can withdraw a request the store has not decided yet
    /// </summary>
    public bool CanWithdrawOrderApproval { get; set; }

    public DateTime CreatedOn { get; set; }

    public string? OrderStatus { get; set; }

    public bool IsReOrderAllowed { get; set; }

    public bool IsMerchandiseReturnAllowed { get; set; }

    /// <summary>
    ///     Whether the order shows the link to the withdrawal from the contract: the store offers it and something is
    ///     still returnable
    /// </summary>
    public bool IsContractWithdrawalAllowed { get; set; }

    public bool IsShippable { get; set; }
    public bool PickUpInStore { get; set; }
    public AddressModel PickupAddress { get; set; } = new();
    public string? ShippingStatus { get; set; }
    public AddressModel ShippingAddress { get; set; } = new();
    public string? ShippingMethod { get; set; }
    public string? ShippingAdditionDescription { get; set; }
    public IList<ShipmentBriefModel> Shipments { get; set; } = new List<ShipmentBriefModel>();

    public AddressModel BillingAddress { get; set; } = new();

    public string? VatNumber { get; set; }
    public int OrderNumber { get; set; }
    public string? OrderCode { get; set; }
    public string? PurchaseOrderNumber { get; set; }
    public DateTime? PaymentDueDate { get; set; }
    public bool IsPaymentOverdue { get; set; }
    public string? PaymentMethod { get; set; }
    public string? PaymentMethodStatus { get; set; }
    public bool CanRePostProcessPayment { get; set; }
    public Dictionary<string, object> CustomValues { get; set; } = new();
    public bool OrderIncludingTax { get; set; }
    public string? OrderSubtotal { get; set; }
    public string? OrderSubTotalDiscount { get; set; }
    public string? OrderShipping { get; set; }
    public string? PaymentMethodAdditionalFee { get; set; }
    public string? CheckoutAttributeInfo { get; set; }

    public bool PricesIncludeTax { get; set; }
    public string? Tax { get; set; }
    public IList<TaxRate> TaxRates { get; set; } = new List<TaxRate>();
    public bool DisplayTax { get; set; }
    public bool DisplayTaxRates { get; set; }

    public string? OrderTotalDiscount { get; set; }
    public int RedeemedLoyaltyPoints { get; set; }
    public string? RedeemedLoyaltyPointsAmount { get; set; }
    public string? OrderTotal { get; set; }

    public IList<GiftVoucher> GiftVouchers { get; set; } = new List<GiftVoucher>();

    public bool ShowSku { get; set; }
    public IList<OrderItemModel> Items { get; set; } = new List<OrderItemModel>();

    public IList<OrderNote> OrderNotes { get; set; } = new List<OrderNote>();

    public bool ShowAddOrderNote { get; set; }

    #region Nested Classes

    public class OrderItemModel : BaseEntityModel
    {
        /// <summary>
        ///     The serial numbers shipped
        /// </summary>
        public IList<string> SerialNumbers { get; set; } = new List<string>();

        /// <summary>
        ///     The end of the warranty of the units shipped
        /// </summary>
        public DateTime? WarrantyUntil { get; set; }

        public Guid OrderItemGuid { get; set; }
        public string? Sku { get; set; }
        public string? ProductId { get; set; }
        public string? ProductName { get; set; }
        public string? ProductSeName { get; set; }
        public PictureModel Picture { get; set; } = new();
        public string? UnitPrice { get; set; }
        public bool UnitPriceIncludingTax { get; set; }
        public double UnitPriceValue { get; set; }
        public string? UnitPriceWithoutDiscount { get; set; }
        public double UnitPriceWithoutDiscountValue { get; set; }
        public string? SubTotal { get; set; }
        public string? Discount { get; set; }
        public int Quantity { get; set; }
        public string? AttributeInfo { get; set; }
        public string? RentalInfo { get; set; }

        //downloadable product properties
        public string? DownloadId { get; set; }
        public string? LicenseId { get; set; }

        /// <summary>
        ///     The online course the product sells, once the order is paid and the course is open to the customer
        /// </summary>
        public string? CourseSeName { get; set; }
    }

    public class TaxRate : BaseModel
    {
        public string? Rate { get; set; }
        public string? Value { get; set; }
    }

    public class GiftVoucher : BaseModel
    {
        public string? CouponCode { get; set; }
        public string? Amount { get; set; }
    }

    public class OrderNote : BaseEntityModel
    {
        public bool HasDownload { get; set; }
        public string? Note { get; set; }
        public DateTime CreatedOn { get; set; }
        public string? OrderId { get; set; }
    }

    public class ShipmentBriefModel : BaseEntityModel
    {
        public string? TrackingNumber { get; set; }
        public int ShipmentNumber { get; set; }
        public DateTime? ShippedDate { get; set; }
        public DateTime? DeliveryDate { get; set; }
    }

    #endregion
}