using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Messages.Commands.Tokens;
using Grand.Business.Messages.DotLiquidDrops;
using Grand.Domain.Orders;
using Grand.Mediator;
using System.Net;

namespace Grand.Business.Messages.Commands.Handlers.Messages;

public class GetReservationTokensCommandHandler : IRequestHandler<GetReservationTokensCommand, LiquidReservation>
{
    private readonly IProductReservationService _productReservationService;
    private readonly ISettingService _settingService;

    public GetReservationTokensCommandHandler(IProductReservationService productReservationService,
        ISettingService settingService)
    {
        _productReservationService = productReservationService;
        _settingService = settingService;
    }

    public async Task<LiquidReservation> Handle(GetReservationTokensCommand request,
        CancellationToken cancellationToken)
    {
        var url = (request.Host?.Url ?? request.Store.Url).Trim('/');
        return new LiquidReservation {
            ProductName = WebUtility.HtmlEncode(request.Product.GetTranslation(x => x.Name, request.Language.Id)),
            Date = await FormatDate(request),
            Resource = WebUtility.HtmlEncode(request.Reservation.Resource ?? ""),
            Parameter = WebUtility.HtmlEncode(request.Reservation.Parameter ?? ""),
            Duration = WebUtility.HtmlEncode(request.Reservation.Duration ?? ""),
            Url = $"{url}/account/reservations"
        };
    }

    //as the order and the customer's reservations show the dates: in the store's time, in the reservation date format
    private async Task<string> FormatDate(GetReservationTokensCommand request)
    {
        var timeZone = await _productReservationService.GetTimeZone(request.Product);
        var format = (await _settingService.LoadSetting<ShoppingCartSettings>(request.Store.Id)).ReservationDateFormat;
        var start = request.OrderItem.RentalStartDateUtc ?? request.Reservation.Date;
        var end = request.OrderItem.RentalEndDateUtc;
        return end.HasValue && end.Value != default
            ? start.FormatReservationDate(timeZone, format) + " - " + end.Value.FormatReservationDate(timeZone, format)
            : start.FormatReservationDate(timeZone, format);
    }
}
