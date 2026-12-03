using Grand.Web.Common.Binders;
using Grand.Web.Common.Models;
using Microsoft.AspNetCore.Mvc;

namespace Grand.Web.AdminShared.Models.Orders;

public record AddProductToOrderModel(
    string OrderId,
    string ProductId,
    double UnitPriceInclTax,
    double UnitPriceExclTax,
    int Quantity,
    int TaxRate)
{
    public GiftvoucherModel? Giftvoucher { get; set; }

    //a reservation product: the slot of one by minutes or hours, the store dates (yyyy-MM-dd) of a range by days
    public string? ReservationId { get; set; }
    //the store date the slot was picked on, only to show it again
    public string? ReservationDate { get; set; }
    public string? ReservationStartDate { get; set; }
    public string? ReservationEndDate { get; set; }

    [ModelBinder(BinderType = typeof(CustomAttributesBinder))]
    public IList<CustomAttributeModel> SelectedAttributes { get; set; } = new List<CustomAttributeModel>();
}

public record GiftvoucherModel(
    string RecipientName,
    string RecipientEmail,
    string SenderName,
    string SenderEmail,
    string Message);