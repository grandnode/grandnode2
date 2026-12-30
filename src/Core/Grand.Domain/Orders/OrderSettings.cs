using Grand.Domain.Configuration;

namespace Grand.Domain.Orders;

public class OrderSettings : ISettings
{
    /// <summary>
    ///     The most days before the due date a payment reminder can be sent
    /// </summary>
    public const int MaxPaymentReminderDaysBefore = 365;

    /// <summary>
    ///     Gets or sets a value indicating whether customer can make re-order
    /// </summary>
    public bool IsReOrderAllowed { get; set; }

    /// <summary>
    ///     Gets or sets a minimum order subtotal amount
    /// </summary>
    public double MinOrderSubtotalAmount { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether 'inimum order subtotal amount' option
    ///     should be evaluated over 'X' value including tax or not
    /// </summary>
    public bool MinOrderSubtotalAmountIncludingTax { get; set; }

    /// <summary>
    ///     Gets or sets a minimum order total amount
    /// </summary>
    public double MinOrderTotalAmount { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether anonymous checkout allowed
    /// </summary>
    public bool AnonymousCheckoutAllowed { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether 'Terms of service' enabled on the shopping cart page
    /// </summary>
    public bool TermsOfServiceOnShoppingCartPage { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether 'Terms of service' enabled on the order confirmation page
    /// </summary>
    public bool TermsOfServiceOnOrderConfirmPage { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether "Order completed" page should be skipped
    /// </summary>
    public bool DisableOrderCompletedPage { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating we should attach PDF invoice to "Order placed" email
    /// </summary>
    public bool AttachPdfInvoiceToOrderPlacedEmail { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating we should attach PDF invoice to "Order paid" email
    /// </summary>
    public bool AttachPdfInvoiceToOrderPaidEmail { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating we should attach PDF invoice to "Order completed" email
    /// </summary>
    public bool AttachPdfInvoiceToOrderCompletedEmail { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether "Merchandise returns" are allowed
    /// </summary>
    public bool MerchandiseReturnsEnabled { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether merchandise return pickup address can be specified by customer
    /// </summary>
    public bool MerchandiseReturns_AllowToSpecifyPickupAddress { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether merchandise return pickup date can be specified by customer
    /// </summary>
    public bool MerchandiseReturns_AllowToSpecifyPickupDate { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether merchandise return pickup date has to be specified by customer
    /// </summary>
    public bool MerchandiseReturns_PickupDateRequired { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the merchandise return form leaves out the requested action; the
    ///     default shows it, also for a stored settings row without the field
    /// </summary>
    public bool MerchandiseReturns_HideRequestedAction { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether customers add photos to the items they return and images to their
    ///     messages; off, no reason asks for a photo. New stores allow it; existing ones keep the setting's default
    /// </summary>
    public bool MerchandiseReturns_AllowToUploadFiles { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether a customer who ordered without an account may ask for a link to the
    ///     order's e-mail address that opens the order and its returns. Off by default: the store decides to send such
    ///     links
    /// </summary>
    public bool AllowGuestOrderAccess { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the storefront offers the withdrawal from the contract: the footer link
    ///     and the form. Independent of MerchandiseReturnsEnabled, though the return period and products that cannot be
    ///     returned still apply. New stores offer it; existing ones keep the setting's default
    /// </summary>
    public bool ContractWithdrawalEnabled { get; set; }

    /// <summary>
    ///     Gets or sets a number of days that the Merchandise Return Link will be available for customers after order placing.
    /// </summary>
    public int NumberOfDaysMerchandiseReturnAvailable { get; set; }

    /// <summary>
    ///     Gets or sets the moment the days of NumberOfDaysMerchandiseReturnAvailable are counted from
    /// </summary>
    public MerchandiseReturnPeriodStart MerchandiseReturnPeriodStart { get; set; }

    /// <summary>
    ///     Gets or sets who pays for a merchandise return. Optional - published in the store's structured data
    ///     (MerchantReturnPolicy.returnFees). Free makes every return method cost the customer nothing
    /// </summary>
    public MerchandiseReturnFees MerchandiseReturnFees { get; set; }

    /// <summary>
    ///     Gets or sets how merchandise returns are sent back. Optional - informational only, published in the
    ///     store's structured data (MerchantReturnPolicy.returnMethod)
    /// </summary>
    public MerchandiseReturnMethod MerchandiseReturnMethod { get; set; }

    /// <summary>
    ///     Gift vouchers are activated when the order status is
    /// </summary>
    public int GiftVouchers_Activated_OrderStatusId { get; set; }

    /// <summary>
    ///     Gift vouchers are deactivated when the order is canceled
    /// </summary>
    public bool DeactivateGiftVouchersAfterCancelOrder { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether to deactivate related gift vouchers after deleting the order
    /// </summary>
    public bool DeactivateGiftVouchersAfterDeletingOrder { get; set; }

    /// <summary>
    ///     Gift vouchers are assigned to the current store
    /// </summary>
    public bool GiftVouchers_Assign_StoreId { get; set; }

    /// <summary>
    ///     Gets or sets an order placement interval in seconds (prevent 2 orders being placed within an X seconds time frame).
    /// </summary>
    public int MinimumOrderPlacementInterval { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether an order status should be set to "Complete" only when its shipping status
    ///     is "Delivered". Otherwise, "Shipped" status will be enough.
    /// </summary>
    public bool CompleteOrderWhenDelivered { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether order status can be marked as cancelled by user (if order isn't paid and
    ///     shipped yet)
    /// </summary>
    public bool UserCanCancelUnpaidOrder { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether unpublish auction product after made order.
    /// </summary>
    public bool UnpublishAuctionProduct { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether customers can add order notes
    /// </summary>
    public bool AllowCustomerToAddOrderNote { get; set; }

    /// <summary>
    ///     Gets or sets a length for order code
    /// </summary>
    public int LengthCode { get; set; }

    /// <summary>
    ///     Gets or sets a page size
    /// </summary>
    public int PageSize { get; set; }

    /// <summary>
    ///     Gets or sets how many days before the due date of an order bought on credit the customer is reminded to pay
    ///     (0 - on the due date)
    /// </summary>
    public int PaymentReminderDaysBefore { get; set; } = 3;
}