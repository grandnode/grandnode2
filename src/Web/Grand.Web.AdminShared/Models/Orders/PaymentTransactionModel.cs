using Grand.Domain.Payments;
using Grand.Infrastructure.ModelBinding;
using Grand.Infrastructure.Models;
using System.ComponentModel.DataAnnotations;

namespace Grand.Web.AdminShared.Models.Orders;

public class PaymentTransactionModel : BaseEntityModel
{
    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.PaymentMethodSystemName")]
    public string? PaymentMethodSystemName { get; set; }

    /// <summary>
    ///     The payment method's friendly name, or its system name when the plugin is gone
    /// </summary>
    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.PaymentMethodSystemName")]
    public string? PaymentMethodName { get; set; }

    /// <summary>
    ///     A checkout whose payment never went through: failed, abandoned or still in progress at the gateway
    /// </summary>
    public bool CheckoutNotCompleted { get; set; }

    public TransactionStatus TransactionStatus { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.Status")]
    public string? Status { get; set; }

    public string? StoreId { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.Store")]
    public string? StoreName { get; set; }

    public Guid OrderGuid { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.Order")]
    public string? OrderId { get; set; }

    public int? OrderNumber { get; set; }
    public string? OrderCode { get; set; }

    [GrandResourceDisplayName("Admin.Orders.Fields.OrderStatus")]
    public string? OrderStatus { get; set; }

    [GrandResourceDisplayName("Admin.Orders.Fields.PaymentStatus")]
    public string? OrderPaymentStatus { get; set; }

    [GrandResourceDisplayName("Admin.Orders.Fields.OrderTotal")]
    public double? OrderTotal { get; set; }

    public string? OrderCurrencyCode { get; set; }

    /// <summary>
    ///     The billing company, or the billing first and last name when there is none
    /// </summary>
    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.BillingName")]
    public string? BillingName { get; set; }

    [GrandResourceDisplayName("Admin.Orders.Fields.PurchaseOrderNumber")]
    public string? PurchaseOrderNumber { get; set; }

    [GrandResourceDisplayName("Admin.Orders.Fields.PaymentDueDate")]
    [UIHint("DateNullable")]
    public DateTime? PaymentDueDate { get; set; }

    public bool IsPaymentOverdue { get; set; }

    /// <summary>
    ///     The order is bought on credit, so its due date can be changed
    /// </summary>
    public bool BoughtOnCredit { get; set; }

    /// <summary>
    ///     The order carries a purchase order number or a due date, which staff can correct
    /// </summary>
    public bool CanEditPaymentTerms { get; set; }

    public string? CustomerId { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.Customer")]
    public string? CustomerEmail { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.CurrencyCode")]
    public string? CurrencyCode { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.CurrencyRate")]
    public double CurrencyRate { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.TransactionAmount")]
    public double TransactionAmount { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.PaidAmount")]
    public double PaidAmount { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.RefundedAmount")]
    public double RefundedAmount { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.AmountDue")]
    public double AmountDue { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.AmountRefundable")]
    public double AmountRefundable { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.Errors")]
    public IList<string> Errors { get; set; } = new List<string>();

    public bool GatewayCheckRequired { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.CustomValues")]
    public Dictionary<string, object> CustomValues { get; set; } = new();

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.IPAddress")]
    public string? IPAddress { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.AuthorizationTransactionId")]
    public string? AuthorizationTransactionId { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.AuthorizationTransactionCode")]
    public string? AuthorizationTransactionCode { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.AuthorizationTransactionResult")]
    public string? AuthorizationTransactionResult { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.CaptureTransactionId")]
    public string? CaptureTransactionId { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.CaptureTransactionResult")]
    public string? CaptureTransactionResult { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.Description")]
    public string? Description { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.AdditionalInfo")]
    public string? AdditionalInfo { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.CreatedOn")]
    public DateTime CreatedOn { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.UpdatedOn")]
    public DateTime? UpdatedOn { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.PartialRefund.MaxAmountToRefund")]
    public double MaxAmountToRefund { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.PartialRefund.MaxAmountToPaid")]
    public double MaxAmountToPaid { get; set; }

    public bool CanCapture { get; set; }
    public bool CanMarkAsPaid { get; set; }
    public bool CanRefund { get; set; }
    public bool CanRefundOffline { get; set; }
    public bool CanPartiallyRefund { get; set; }
    public bool CanPartiallyRefundOffline { get; set; }
    public bool CanPartiallyPaidOffline { get; set; }
    public bool CanVoid { get; set; }
    public bool CanVoidOffline { get; set; }
    public bool CanDelete { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.PartialRefund.AmountToRefund")]
    public double AmountToRefund { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.PartialRefund.AmountToPaid")]
    public double AmountToPaid { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.Reference")]
    public string? Reference { get; set; }

    [GrandResourceDisplayName("Admin.PaymentTransaction.Fields.Note")]
    public string? Note { get; set; }

    public IList<PaymentTransactionEntryModel> Entries { get; set; } = new List<PaymentTransactionEntryModel>();

    /// <summary>
    /// Whether the partial refund goes through the gateway, which has its own number, or is made by hand and matched
    /// by what the staff enter.
    /// </summary>
    public bool Online { get; set; }

    /// <summary>
    /// Set by the controller after a successful partial refund/paid, so the popup view can signal
    /// the parent page to refresh.
    /// </summary>
    public bool RefreshPage { get; set; }
}