using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Orders;

namespace Grand.Business.Core.Interfaces.Catalog.Products;

/// <summary>
///     Product reservation service interface
/// </summary>
public interface IProductReservationService
{
    /// <summary>
    ///     Adds product reservation
    /// </summary>
    /// <param name="productReservation">Product reservation</param>
    Task InsertProductReservation(ProductReservation productReservation);

    /// <summary>
    ///     Updates product reservation
    /// </summary>
    /// <param name="productReservation">Product reservation</param>
    Task UpdateProductReservation(ProductReservation productReservation);

    /// <summary>
    ///     Deletes a product reservation
    /// </summary>
    /// <param name="productReservation">Product reservation</param>
    Task DeleteProductReservation(ProductReservation productReservation);

    /// <summary>
    ///     Books for an order the slots a cart item names: its slot, or for a date range the slots it holds when they
    ///     still cover the period, else the slots of the first resource free for the whole period. A slot held by
    ///     another cart item is not free until its hold ends. Other checkouts of the product wait meanwhile, so a
    ///     slot is booked once.
    /// </summary>
    /// <param name="product">Reservation product of the cart item</param>
    /// <param name="shoppingCartItem">Cart item</param>
    /// <param name="orderId">Identifier the order is inserted with</param>
    /// <param name="orderItemId">Identifier of the order item the slots are booked for</param>
    /// <returns>The booked slots, or null when they are no longer free; nothing is booked then</returns>
    Task<IList<ProductReservation>?> TryBook(Product product, ShoppingCartItem shoppingCartItem, string orderId,
        string orderItemId);

    /// <summary>
    ///     Holds for a cart item the slots it would book, for <see cref="ShoppingCartSettings.ReservationHoldMinutes" />;
    ///     meanwhile no other cart item can hold or book them. The item's other slots are released. A hold with more
    ///     than half of its time left is kept as it is, and with no minutes set nothing is held.
    /// </summary>
    /// <param name="product">Reservation product of the cart item</param>
    /// <param name="shoppingCartItem">Cart item</param>
    /// <param name="customerId">Customer whose cart holds the item</param>
    /// <returns>False when the slots are no longer free; the item keeps the slots it held then</returns>
    Task<bool> TryHold(Product product, ShoppingCartItem shoppingCartItem, string customerId);

    /// <summary>
    ///     Moves the holds of a cart item to another cart item, e.g. when a guest's cart moves to the account it logs
    ///     in to; a slot taken by another cart meanwhile is not moved
    /// </summary>
    /// <param name="from">Cart item holding the slots</param>
    /// <param name="to">Cart item that holds them from now on</param>
    /// <param name="customerId">Customer whose cart holds the new item</param>
    Task MoveHolds(ShoppingCartItem from, ShoppingCartItem to, string customerId);

    /// <summary>
    ///     Gets whether a cart item would find free slots to book, without holding them
    /// </summary>
    /// <param name="product">Reservation product of the cart item</param>
    /// <param name="shoppingCartItem">Cart item</param>
    Task<bool> CanBook(Product product, ShoppingCartItem shoppingCartItem);

    /// <summary>
    ///     Gets the time zone a product's slots are defined in: the zone of its store when it is sold in one store
    ///     only, otherwise the zone of all stores, so every store sees the same days of a product it shares
    /// </summary>
    /// <param name="product">Reservation product</param>
    Task<TimeZoneInfo> GetTimeZone(Product product);

    /// <summary>
    ///     Ends the holds of a cart item on the slots not booked yet
    /// </summary>
    /// <param name="shoppingCartItem">Cart item</param>
    Task ReleaseHolds(ShoppingCartItem shoppingCartItem);

    /// <summary>
    ///     Gets when the hold of a cart item on its slots ends
    /// </summary>
    /// <param name="shoppingCartItem">Cart item</param>
    /// <returns>The end in UTC, or null when the item holds no slot now</returns>
    Task<DateTime?> GetHeldUntil(ShoppingCartItem shoppingCartItem);

    /// <summary>
    ///     Adds to the product's calendar the slots of a plan it does not have yet. A slot it has is one with the same
    ///     date, resource and parameter; for a quantity, only the missing ones are added.
    /// </summary>
    /// <param name="product">Reservation product</param>
    /// <param name="plan">Slots to generate</param>
    /// <returns>Slots created and skipped; nothing is created when the limit is reached</returns>
    Task<ReservationCalendarResult> GenerateCalendar(Product product, ReservationCalendarPlan plan);

    /// <summary>
    ///     Whether the product may not take the interval unit: it has slots, by days and the unit is not, or the reverse
    /// </summary>
    /// <param name="product">Reservation product as stored</param>
    /// <param name="intervalUnit">Interval unit to save</param>
    Task<bool> IntervalUnitChangeRefused(Product product, IntervalUnit intervalUnit);

    /// <summary>
    ///     Gets product reservations for product Id
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="showVacant">Show vacant</param>
    /// <param name="from">Earliest slot date (inclusive)</param>
    /// <param name="to">Slot date the range ends before (exclusive)</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <param name="parameter">Only the slots with this parameter; all when empty</param>
    /// <returns>Product reservations</returns>
    Task<IPagedList<ProductReservation>> GetProductReservationsByProductId(string productId, bool? showVacant,
        DateTime? from, DateTime? to,
        int pageIndex = 0, int pageSize = int.MaxValue, string? parameter = null);

    /// <summary>
    ///     Gets the slots of a product that match the criteria, the earliest first
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="from">Earliest slot date (inclusive)</param>
    /// <param name="to">Slot date the range ends before (exclusive)</param>
    /// <param name="state">Only the slots in this state now; all when null</param>
    /// <param name="resource">Only the slots of this resource; all when empty</param>
    /// <param name="parameter">Only the slots with this parameter; all when empty</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    Task<IPagedList<ProductReservation>> SearchProductReservations(string productId,
        DateTime? from = null, DateTime? to = null, ReservationState? state = null, string? resource = null,
        string? parameter = null, int pageIndex = 0, int pageSize = int.MaxValue);

    /// <summary>
    ///     Deletes the slots of a product among the given ones that no order booked, a slot held in a cart included;
    ///     a slot booked meanwhile, or one of another product, stays
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="ids">Identifiers of the slots to delete</param>
    /// <returns>Number of the slots deleted</returns>
    Task<int> DeleteVacantReservations(string productId, IList<string> ids);

    /// <summary>
    ///     Deletes the slots of a product that no order booked, a slot held in a cart included; a slot staff blocked
    ///     stays until they unblock it, so its note is not lost unnoticed
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <returns>Slots deleted, and blocked slots kept</returns>
    Task<ReservationCalendarCleared> ClearCalendar(string productId);

    /// <summary>
    ///     Takes out of sale the slots of a product among the given ones that no order booked: no cart can hold them
    ///     and no order can book them until they are unblocked. The hold of a cart item on any of them ends, on its
    ///     other slots too; a blocked slot gets the new note. A slot booked meanwhile, or one of another product,
    ///     stays as it is.
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="ids">Identifiers of the slots to block</param>
    /// <param name="note">
    ///     Why the slots are blocked, stored trimmed; at most
    ///     <see cref="Extensions.ProductReservationExtensions.MaxBlockedNoteLength" /> characters
    /// </param>
    /// <returns>Number of the slots blocked</returns>
    Task<int> BlockReservations(string productId, IList<string> ids, string note);

    /// <summary>
    ///     Puts back on sale the blocked slots of a product among the given ones
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="ids">Identifiers of the slots to unblock</param>
    /// <returns>Number of the slots unblocked</returns>
    Task<int> UnblockReservations(string productId, IList<string> ids);

    /// <summary>
    ///     Gets, for each parameter of the vacant slots of a product at or after a date that no cart holds now, the
    ///     date of its first slot
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="from">Earliest slot date (inclusive)</param>
    /// <returns>One entry per parameter, the earliest first; empty when no vacant slot is left</returns>
    Task<IList<FirstVacantDate>> GetFirstVacantDates(string productId, DateTime from);

    /// <summary>
    ///     Gets what a customer can book of a product between two store dates, from now on: by days, the dates a range
    ///     starts on with the first and last end date it can take on one resource; by minutes or hours, the free slots
    ///     of each date. As the cart books them: a slot held by a cart item is not free, the customer's other items
    ///     included, except for the cart item edited, which keeps its slots; and within the product's booking rules.
    /// </summary>
    /// <param name="product">Reservation product</param>
    /// <param name="customer">Customer to book</param>
    /// <param name="firstDate">First store date</param>
    /// <param name="lastDate">
    ///     Last store date (inclusive); a range's last end date is found within the dates read, read on by the
    ///     product's minimum length
    /// </param>
    /// <param name="parameter">Only the slots with this parameter, all when empty; a range by days books any</param>
    /// <param name="shoppingCartItemId">Item of the customer's cart being edited; none for a new item</param>
    /// <returns>One entry per date, the earliest first</returns>
    Task<IList<ReservationAvailableDate>> GetAvailability(Product product, Customer customer, DateTime firstDate,
        DateTime lastDate, string? parameter, string? shoppingCartItemId);

    /// <summary>
    ///     Gets product reservation for specified Id
    /// </summary>
    /// <param name="id">Product Id</param>
    /// <returns>Product reservation</returns>
    Task<ProductReservation?> GetProductReservation(string? id);

    /// <summary>
    ///     Cancel reservations by orderId
    /// </summary>
    /// <param name="orderId"></param>
    Task CancelReservationsByOrderId(string orderId);

    /// <summary>
    ///     Frees the slots booked by one order item; the other items of its order keep theirs
    /// </summary>
    /// <param name="orderItemId">Order item Id</param>
    Task CancelReservationsByOrderItemId(string orderItemId);
}