using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain;
using Grand.Domain.Catalog;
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
    ///     Books for an order the vacant slots a cart item names: its slot, or for a date range the slots held for it
    ///     when it was added, else the slots of the first resource free for the whole period. Other checkouts of the
    ///     product wait meanwhile, so a slot is booked once.
    /// </summary>
    /// <param name="product">Reservation product of the cart item</param>
    /// <param name="shoppingCartItem">Cart item</param>
    /// <param name="orderId">Identifier the order is inserted with</param>
    /// <returns>The booked slots, or null when they are no longer vacant; nothing is booked then</returns>
    Task<IList<ProductReservation>?> TryBook(Product product, ShoppingCartItem shoppingCartItem, string orderId);

    /// <summary>
    ///     Adds to the product's calendar the slots of a plan it does not have yet. A slot it has is one with the same
    ///     date, resource and parameter; for a quantity, only the missing ones are added.
    /// </summary>
    /// <param name="product">Reservation product</param>
    /// <param name="plan">Slots to generate</param>
    /// <returns>Slots created and skipped; nothing is created when the limit is reached or the interval unit would change</returns>
    Task<ReservationCalendarResult> GenerateCalendar(Product product, ReservationCalendarPlan plan);

    /// <summary>
    ///     Gets product reservations for product Id
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="showVacant">Show vacant</param>
    /// <param name="from">Earliest slot date (inclusive)</param>
    /// <param name="to">Slot date the range ends before (exclusive)</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <returns>Product reservations</returns>
    Task<IPagedList<ProductReservation>> GetProductReservationsByProductId(string productId, bool? showVacant,
        DateTime? from, DateTime? to,
        int pageIndex = 0, int pageSize = int.MaxValue);

    /// <summary>
    ///     Gets the date of the first vacant slot of a product at or after a date
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="from">Earliest slot date (inclusive)</param>
    /// <returns>Date of the slot, or null when no vacant slot is left</returns>
    Task<DateTime?> GetFirstVacantDate(string productId, DateTime from);

    /// <summary>
    ///     Gets the parameters of the vacant slots of a product at or after a date, each once
    /// </summary>
    /// <param name="productId">Product Id</param>
    /// <param name="from">Earliest slot date (inclusive)</param>
    /// <returns>Non-empty parameters</returns>
    Task<IList<string>> GetVacantParameters(string productId, DateTime from);

    /// <summary>
    ///     Gets product reservation for specified Id
    /// </summary>
    /// <param name="id">Product Id</param>
    /// <returns>Product reservation</returns>
    Task<ProductReservation?> GetProductReservation(string? id);

    /// <summary>
    ///     Adds customer reservations helper
    /// </summary>
    /// <param name="crh"></param>
    Task InsertCustomerReservationsHelper(CustomerReservationsHelper crh);

    /// <summary>
    ///     Deletes customer reservations helper
    /// </summary>
    /// <param name="crh"></param>
    Task DeleteCustomerReservationsHelper(CustomerReservationsHelper crh);

    /// <summary>
    ///     Cancel reservations by orderId
    /// </summary>
    /// <param name="orderId"></param>
    Task CancelReservationsByOrderId(string orderId);

    /// <summary>
    ///     Gets customer reservations helper by id
    /// </summary>
    /// <param name="id"></param>
    /// <returns>CustomerReservationsHelper</returns>
    Task<CustomerReservationsHelper?> GetCustomerReservationsHelperById(string id);

    /// <summary>
    ///     Gets customer reservations helpers
    /// </summary>
    /// <param name="customerId">Customer ident</param>
    /// <returns>
    ///     List<CustomerReservationsHelper />
    /// </returns>
    Task<IList<CustomerReservationsHelper>> GetCustomerReservationsHelpers(string customerId);

    /// <summary>
    ///     Gets customer reservations helper by Shopping Cart Item id
    /// </summary>
    /// <param name="sciId">Sci ident</param>
    Task<IList<CustomerReservationsHelper>> GetCustomerReservationsHelperBySciId(string sciId);
}