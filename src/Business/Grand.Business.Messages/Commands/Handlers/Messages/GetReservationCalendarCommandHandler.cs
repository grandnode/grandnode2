using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Messages.Calendar;
using Grand.Business.Messages.Commands;
using Grand.Domain.Catalog;
using Grand.Domain.Messages;
using Grand.Domain.Orders;
using Grand.Mediator;
using System.Text;

namespace Grand.Business.Messages.Commands.Handlers.Messages;

public class GetReservationCalendarCommandHandler : IRequestHandler<GetReservationCalendarCommand, EmailAttachment?>
{
    private readonly IProductReservationService _productReservationService;
    private readonly IProductService _productService;
    private readonly ITranslationService _translationService;

    public GetReservationCalendarCommandHandler(IProductService productService,
        IProductReservationService productReservationService, ITranslationService translationService)
    {
        _productService = productService;
        _productReservationService = productReservationService;
        _translationService = translationService;
    }

    public async Task<EmailAttachment?> Handle(GetReservationCalendarCommand request,
        CancellationToken cancellationToken)
    {
        var events = new List<CalendarEvent>();
        foreach (var orderItem in request.Order.OrderItems.Where(x => x.RentalStartDateUtc.HasValue))
        {
            var product = await _productService.GetProductById(orderItem.ProductId);
            if (product is not { ProductTypeId: ProductType.Reservation })
                continue;

            events.Add(await Event(request, orderItem, product));
        }

        if (events.Count == 0)
            return null;

        return new EmailAttachment {
            FileName = "reservations.ics",
            ContentType = CalendarFileWriter.ContentType,
            Content = Encoding.UTF8.GetBytes(CalendarFileWriter.Write(events, request.Order.CreatedOnUtc))
        };
    }

    private async Task<CalendarEvent> Event(GetReservationCalendarCommand request, OrderItem orderItem,
        Product product)
    {
        var (start, end, allDay) = product.IntervalUnitId == IntervalUnit.Day
            ? await Days(orderItem, product)
            : Slot(orderItem, product);

        return new CalendarEvent(
            $"{orderItem.Id}@{StoreHost(request)}",
            product.GetTranslation(x => x.Name, request.Language.Id) ?? product.Name,
            start, end, allDay,
            request.Store.GetTranslation(x => x.Name, request.Language.Id),
            _translationService.GetResource("Order.Order#", request.Language.Id) + request.Order.OrderNumber);
    }

    //the days the order item books, in the store's time zone: the end date only when the product books both dates
    private async Task<(DateTime, DateTime?, bool)> Days(OrderItem orderItem, Product product)
    {
        var timeZone = await _productReservationService.GetTimeZone(product);
        var start = orderItem.RentalStartDateUtc!.Value.ToStoreTime(timeZone).Date;
        if (orderItem.RentalEndDateUtc is not { } rentalEnd || rentalEnd == default)
            return (start, start.AddDays(1), true);

        var end = rentalEnd.ToStoreTime(timeZone).Date;
        var endExclusive = product.IncBothDate ? end.AddDays(1) : end;
        return (start, endExclusive > start ? endExclusive : start.AddDays(1), true);
    }

    //the slot's instant, lasting the product's interval
    private static (DateTime, DateTime?, bool) Slot(OrderItem orderItem, Product product)
    {
        var start = orderItem.RentalStartDateUtc!.Value;
        if (product.Interval <= 0)
            return (start, null, false);

        var length = product.IntervalUnitId == IntervalUnit.Hour
            ? TimeSpan.FromHours(product.Interval)
            : TimeSpan.FromMinutes(product.Interval);
        return (start, start + length, false);
    }

    private static string StoreHost(GetReservationCalendarCommand request)
    {
        return Uri.TryCreate(request.Store.Url, UriKind.Absolute, out var url) ? url.Host : request.Store.Id;
    }
}
