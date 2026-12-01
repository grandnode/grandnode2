using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;
using Grand.Mediator;
using Grand.Web.Features.Models.Orders;
using Grand.Web.Models.Orders;

namespace Grand.Web.Features.Handlers.Orders;

public class GetCustomerReservationsHandler : IRequestHandler<GetCustomerReservations, CustomerReservationListModel>
{
    private const int DefaultPageSize = 10;
    private const int MaxPageSize = 50;

    private readonly IDateTimeService _dateTimeService;
    private readonly IMediator _mediator;
    private readonly IOrderService _orderService;
    private readonly IProductReservationService _productReservationService;
    private readonly IProductService _productService;
    private readonly ShoppingCartSettings _shoppingCartSettings;

    public GetCustomerReservationsHandler(IMediator mediator, IOrderService orderService,
        IProductService productService, IProductReservationService productReservationService,
        IDateTimeService dateTimeService, ShoppingCartSettings shoppingCartSettings)
    {
        _mediator = mediator;
        _orderService = orderService;
        _productService = productService;
        _productReservationService = productReservationService;
        _dateTimeService = dateTimeService;
        _shoppingCartSettings = shoppingCartSettings;
    }

    public async Task<CustomerReservationListModel> Handle(GetCustomerReservations request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request.Customer);
        ArgumentNullException.ThrowIfNull(request.Store);

        var pageIndex = Math.Max(request.Command.PageNumber, 1) - 1;
        var pageSize = request.Command.PageSize <= 0 ? DefaultPageSize : Math.Min(request.Command.PageSize, MaxPageSize);

        //today's reservations stay upcoming until the day ends for the customer
        var timeZone = _dateTimeService.CurrentTimeZone;
        var upcomingFrom = DateTime.UtcNow.ToStoreTime(timeZone).Date.StoreTimeToUtc(timeZone);

        var reservations = await _mediator.Send(new GetCustomerReservationsQuery {
            CustomerId = request.Customer.Id,
            StoreId = request.Store.Id,
            UpcomingFromUtc = upcomingFrom,
            PageIndex = pageIndex,
            PageSize = pageSize
        }, cancellationToken);

        var model = new CustomerReservationListModel();
        model.PagingContext.LoadPagedList(reservations);

        var orders = new Dictionary<string, Order>();
        var orderIds = reservations.Select(x => x.OrderId).Distinct().ToArray();
        if (orderIds.Length > 0)
            foreach (var order in await _orderService.GetOrdersByIds(orderIds))
                orders[order.Id] = order;

        //a product taken off sale or hidden from the customer still names what they booked
        var products = new Dictionary<string, Product>();
        var productIds = reservations.Select(x => x.ProductId).Distinct().ToArray();
        if (productIds.Length > 0)
            foreach (var product in await _productService.GetProductsByIds(productIds, CatalogAccess.IncludingHidden()))
                products[product.Id] = product;

        foreach (var reservation in reservations)
        {
            var order = orders.GetValueOrDefault(reservation.OrderId);
            var product = products.GetValueOrDefault(reservation.ProductId);
            //slots booked before the order item was kept on them belong to the order's item of their product
            var orderItem = order?.OrderItems.FirstOrDefault(x => x.Id == reservation.OrderItemId) ??
                            order?.OrderItems.FirstOrDefault(x => x.ProductId == reservation.ProductId);

            model.Reservations.Add(new CustomerReservationListModel.ReservationRowModel {
                ProductName = product?.GetTranslation(x => x.Name, request.Language.Id),
                ProductSeName = product is { Published: true } ? product.GetSeName(request.Language.Id) : null,
                Date = await FormatDate(product, orderItem?.RentalStartDateUtc ?? reservation.FirstDate,
                    orderItem?.RentalEndDateUtc),
                Option = string.Join(", ",
                    new[] { reservation.Resource, reservation.Parameter }.Where(x => !string.IsNullOrEmpty(x))),
                OrderId = reservation.OrderId,
                OrderNumber = order?.OrderNumber ?? 0,
                IsPast = reservation.LastDate.ToUniversalTime() < upcomingFrom
            });
        }

        return model;
    }

    //as the order shows the dates: in the store's time, in the reservation date format
    private async Task<string> FormatDate(Product? product, DateTime start, DateTime? end)
    {
        var timeZone = product != null
            ? await _productReservationService.GetTimeZone(product)
            : _dateTimeService.CurrentTimeZone;
        var format = _shoppingCartSettings.ReservationDateFormat;
        return end.HasValue && end.Value != default
            ? start.FormatReservationDate(timeZone, format) + " - " + end.Value.FormatReservationDate(timeZone, format)
            : start.FormatReservationDate(timeZone, format);
    }
}
