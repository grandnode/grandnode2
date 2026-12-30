using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Domain.Shipping;
using Grand.Domain.Stores;
using Grand.Domain.Vendors;

namespace Grand.Business.Core.Interfaces.Messages;

public interface IOrderMessageProviderService
{
    /// <summary>
    ///     Sends an order placed notification to a vendor
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="customer">Customer instance</param>
    /// <param name="vendor">Vendor instance</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    /// <param name="host">
    ///     Host of the storefront request; links use it when it is one of the store's domains, else the primary domain
    /// </param>
    Task<int> SendOrderPlacedVendorMessage(Order order, Customer? customer, Vendor vendor, string? languageId,
        DomainHost? host = null);

    /// <summary>
    ///     Sends an order placed notification to a store owner
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="customer">Customer instance</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    /// <param name="host">
    ///     Host of the storefront request; links use it when it is one of the store's domains, else the primary domain
    /// </param>
    Task<int> SendOrderPlacedStoreOwnerMessage(Order order, Customer? customer, string? languageId,
        DomainHost? host = null);

    /// <summary>
    ///     Sends an order paid notification to a store owner
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="customer">Customer instance</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendOrderPaidStoreOwnerMessage(Order order, Customer? customer, string? languageId);

    /// <summary>
    ///     Sends an order paid notification to a customer
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="customer">Customer instance</param>
    /// <param name="languageId">Message language identifier</param>
    /// <param name="invoiceDownloadId">
    ///     Download of the invoice to attach. The queued email takes ownership of it; it is deleted when no email is queued
    /// </param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendOrderPaidCustomerMessage(Order order, Customer? customer, string? languageId,
        string? invoiceDownloadId = null);

    /// <summary>
    ///     Sends an order paid notification to a vendor
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="vendor">Vendor instance</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendOrderPaidVendorMessage(Order order, Vendor vendor, string? languageId);

    /// <summary>
    ///     Sends an order placed notification to a customer, with the calendar file of the order's reservations
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="customer">Customer</param>
    /// <param name="languageId">Message language identifier</param>
    /// <param name="invoiceDownloadId">
    ///     Download of the invoice to attach. The queued email takes ownership of it; it is deleted when no email is queued
    /// </param>
    /// <returns>Queued email identifier</returns>
    /// <param name="host">
    ///     Host of the storefront request; links use it when it is one of the store's domains, else the primary domain
    /// </param>
    Task<int> SendOrderPlacedCustomerMessage(Order order, Customer? customer, string? languageId,
        string? invoiceDownloadId = null, DomainHost? host = null);

    /// <summary>
    ///     Sends a shipment sent notification to a customer
    /// </summary>
    /// <param name="shipment">Shipment</param>
    /// <param name="order">Order</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendShipmentSentCustomerMessage(Shipment shipment, Order order);

    /// <summary>
    ///     Sends a shipment delivered notification to a customer
    /// </summary>
    /// <param name="shipment">Shipment</param>
    /// <param name="order">Order</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendShipmentDeliveredCustomerMessage(Shipment shipment, Order order);

    /// <summary>
    ///     Sends an order completed notification to a customer
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="customer">Customer instance</param>
    /// <param name="languageId">Message language identifier</param>
    /// <param name="invoiceDownloadId">
    ///     Download of the invoice to attach. The queued email takes ownership of it; it is deleted when no email is queued
    /// </param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendOrderCompletedCustomerMessage(Order order, Customer? customer, string? languageId,
        string? invoiceDownloadId = null);

    /// <summary>
    ///     Sends an order cancelled notification to a customer
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="customer">Customer instance</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendOrderCancelledCustomerMessage(Order order, Customer? customer, string? languageId);

    /// <summary>
    ///     Sends an order cancelled notification to a store owner
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="customer">Customer instance</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendOrderCancelledStoreOwnerMessage(Order order, Customer? customer, string? languageId);

    /// <summary>
    ///     Sends an order cancel notification to a vendor
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="vendor">Vendor instance</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendOrderCancelledVendorMessage(Order order, Vendor vendor, string? languageId);

    /// <summary>
    ///     Sends an order refunded notification to a store owner
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="refundedAmount">Amount refunded</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendOrderRefundedStoreOwnerMessage(Order order, double refundedAmount, string? languageId);

    /// <summary>
    ///     Sends an order refunded notification to a customer
    /// </summary>
    /// <param name="order">Order instance</param>
    /// <param name="refundedAmount">Amount refunded</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendOrderRefundedCustomerMessage(Order order, double refundedAmount, string? languageId);

    /// <summary>
    ///     Reminds a customer that the payment of an order bought on credit falls due
    /// </summary>
    /// <param name="order">Order</param>
    /// <param name="customer">Customer</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendPaymentDueReminderCustomerMessage(Order order, Customer? customer, string? languageId);

    /// <summary>
    ///     Tells a customer that the payment of an order bought on credit is overdue
    /// </summary>
    /// <param name="order">Order</param>
    /// <param name="customer">Customer</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendPaymentOverdueCustomerMessage(Order order, Customer? customer, string? languageId);

    /// <summary>
    ///     Reminds a customer of a reservation that begins soon
    /// </summary>
    /// <param name="order">Order</param>
    /// <param name="orderItem">Order item of the reservation</param>
    /// <param name="product">Product booked</param>
    /// <param name="reservation">First slot the order item books</param>
    /// <param name="customer">Customer</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendReservationReminderCustomerMessage(Order order, OrderItem orderItem, Product product,
        ProductReservation reservation, Customer? customer, string? languageId);

    /// <summary>
    ///     Sends a new order note added notification to a customer
    /// </summary>
    /// <param name="order">Order</param>
    /// <param name="orderNote">Order note</param>
    /// <returns>Queued email identifier</returns>
    /// <param name="host">
    ///     Host of the storefront request; links use it when it is one of the store's domains, else the primary domain
    /// </param>
    Task<int> SendNewOrderNoteAddedCustomerMessage(Order order, OrderNote orderNote, DomainHost? host = null);

    /// <summary>
    ///     Sends a gift voucher notification
    /// </summary>
    /// <param name="giftVoucher">Gift voucher</param>
    /// <param name="order">Order</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendGiftVoucherMessage(GiftVoucher giftVoucher, Order? order, string? languageId);

    /// <summary>
    ///     Sends the e-mail address of an order placed without an account the link that opens the order
    /// </summary>
    /// <param name="order">Order</param>
    /// <param name="token">The protected token the link carries</param>
    /// <param name="host">
    ///     Host of the storefront request; links use it when it is one of the store's domains, else the primary domain
    /// </param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendGuestOrderLinkCustomerMessage(Order order, string token, DomainHost? host = null);

    /// <summary>
    ///     Sends the link that opens the summary of a withdrawal from the contract of an order, to confirm it
    /// </summary>
    /// <param name="order">Order</param>
    /// <param name="email">The order's address the withdrawal named, the proof that the order is theirs</param>
    /// <param name="token">The protected token the link carries</param>
    /// <param name="host">
    ///     Host of the storefront request; links use it when it is one of the store's domains, else the primary domain
    /// </param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendContractWithdrawalLinkCustomerMessage(Order order, string email, string token,
        DomainHost? host = null);
}
