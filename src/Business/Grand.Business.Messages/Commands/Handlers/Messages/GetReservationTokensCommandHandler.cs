using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Messages.Commands.Tokens;
using Grand.Business.Messages.DotLiquidDrops;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Mediator;
using System.Globalization;
using System.Net;

namespace Grand.Business.Messages.Commands.Handlers.Messages;

public class GetReservationTokensCommandHandler : IRequestHandler<GetReservationTokensCommand, LiquidReservation>
{
    private readonly IGroupService _groupService;
    private readonly IProductReservationService _productReservationService;
    private readonly ISettingService _settingService;

    public GetReservationTokensCommandHandler(IProductReservationService productReservationService,
        ISettingService settingService, IGroupService groupService)
    {
        _productReservationService = productReservationService;
        _settingService = settingService;
        _groupService = groupService;
    }

    public async Task<LiquidReservation> Handle(GetReservationTokensCommand request,
        CancellationToken cancellationToken)
    {
        return new LiquidReservation {
            ProductName = WebUtility.HtmlEncode(request.Product.GetTranslation(x => x.Name, request.Language.Id)),
            Date = await FormatDate(request),
            Resource = WebUtility.HtmlEncode(request.Reservation.Resource ?? ""),
            Parameter = WebUtility.HtmlEncode(request.Reservation.Parameter ?? ""),
            Duration = WebUtility.HtmlEncode(request.Reservation.Duration ?? ""),
            Url = await ReservationsUrl(request)
        };
    }

    //the customer's reservations page: none for a guest, who cannot sign in to it, or when the store hides it
    private async Task<string> ReservationsUrl(GetReservationTokensCommand request)
    {
        if (request.Customer == null || !await _groupService.IsRegistered(request.Customer) ||
            (await _settingService.LoadSetting<CustomerSettings>(request.Store.Id)).HideReservationsTab)
            return "";

        return $"{(request.Host?.Url ?? request.Store.Url).Trim('/')}/account/reservations";
    }

    //as the order and the customer's reservations show the dates: in the store's time, in the reservation date format,
    //in the culture of the e-mail's language - a scheduled task has none of its own
    private async Task<string> FormatDate(GetReservationTokensCommand request)
    {
        var timeZone = await _productReservationService.GetTimeZone(request.Product);
        var format = (await _settingService.LoadSetting<ShoppingCartSettings>(request.Store.Id)).ReservationDateFormat;
        var culture = string.IsNullOrEmpty(request.Language.LanguageCulture)
            ? CultureInfo.CurrentCulture
            : CultureInfo.GetCultureInfo(request.Language.LanguageCulture);
        var start = request.OrderItem.RentalStartDateUtc ?? request.Reservation.Date;
        var end = request.OrderItem.RentalEndDateUtc;
        return end.HasValue && end.Value != default
            ? start.FormatReservationDate(timeZone, format, culture) + " - " +
              end.Value.FormatReservationDate(timeZone, format, culture)
            : start.FormatReservationDate(timeZone, format, culture);
    }
}
