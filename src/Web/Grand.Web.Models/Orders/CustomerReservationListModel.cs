using Grand.Infrastructure.Models;

namespace Grand.Web.Models.Orders;

public class CustomerReservationListModel : BaseModel
{
    public OrderPagingModel PagingContext { get; set; } = new();

    public IList<ReservationRowModel> Reservations { get; set; } = new List<ReservationRowModel>();

    public class ReservationRowModel : BaseModel
    {
        /// <summary>
        ///     Gets or sets the product name; empty when the product was deleted
        /// </summary>
        public string? ProductName { get; set; }

        /// <summary>
        ///     Gets or sets the product's page; empty when it cannot be opened
        /// </summary>
        public string? ProductSeName { get; set; }

        /// <summary>
        ///     Gets or sets the booked date or date range, in the store's time, as the order shows it
        /// </summary>
        public string? Date { get; set; }

        /// <summary>
        ///     Gets or sets the resource of a range by days, or the parameter of a slot
        /// </summary>
        public string? Option { get; set; }

        public string? OrderId { get; set; }
        public int OrderNumber { get; set; }

        /// <summary>
        ///     Gets or sets a value indicating whether the reservation ended before today
        /// </summary>
        public bool IsPast { get; set; }
    }
}
