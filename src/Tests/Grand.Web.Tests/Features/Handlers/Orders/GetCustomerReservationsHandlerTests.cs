using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Mediator;
using Grand.Web.Features.Handlers.Orders;
using Grand.Web.Features.Models.Orders;
using Grand.Web.Models.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Orders;

[TestClass]
public class GetCustomerReservationsHandlerTests
{
    private readonly List<Order> _orders = [];
    private readonly List<CustomerReservation> _reservations = [];
    private GetCustomerReservationsQuery? _query;
    private GetCustomerReservationsHandler _handler;

    public GetCustomerReservationsHandlerTests()
    {
        var mediator = new Mock<IMediator>();
        mediator.Setup(x => x.Send(It.IsAny<GetCustomerReservationsQuery>(), It.IsAny<CancellationToken>()))
            .Callback((IRequest<IPagedList<CustomerReservation>> query, CancellationToken _) =>
                _query = (GetCustomerReservationsQuery)query)
            .ReturnsAsync(() => new PagedList<CustomerReservation>(_reservations, 0, 10, _reservations.Count));
        var orders = new Mock<IOrderService>();
        orders.Setup(x => x.GetOrdersByIds(It.IsAny<string[]>()))
            .ReturnsAsync((string[] ids) => _orders.Where(o => ids.Contains(o.Id)).ToList());
        var products = new Mock<IProductService>();
        products.Setup(x => x.GetProductsByIds(It.IsAny<string[]>(), It.IsAny<CatalogAccess>()))
            .ReturnsAsync((string[] ids, CatalogAccess _) => ids.Contains("tent")
                ? [new Product { Id = "tent", Name = "Tent", SeName = "tent", Published = true }]
                : []);
        var reservations = new Mock<IProductReservationService>();
        reservations.Setup(x => x.GetTimeZone(It.IsAny<Product>())).ReturnsAsync(TimeZoneInfo.Utc);
        var dates = new Mock<IDateTimeService>();
        dates.Setup(x => x.CurrentTimeZone).Returns(TimeZoneInfo.Utc);

        _handler = new GetCustomerReservationsHandler(mediator.Object, orders.Object, products.Object,
            reservations.Object, dates.Object, new ShoppingCartSettings { ReservationDateFormat = "yyyy-MM-dd" });
    }

    private Task<CustomerReservationListModel> List(int pageNumber = 0)
    {
        return _handler.Handle(new GetCustomerReservations {
            Customer = new Customer { Id = "buyer" },
            Store = new Grand.Domain.Stores.Store { Id = "s1" },
            Language = new Language { Id = "en" },
            Command = new OrderPagingModel { PageNumber = pageNumber }
        }, CancellationToken.None);
    }

    private static Order Placed(string id, int number, params OrderItem[] items)
    {
        var order = new Order { Id = id, OrderNumber = number };
        foreach (var item in items)
            order.OrderItems.Add(item);
        return order;
    }

    [TestMethod]
    public async Task List_AsksForTheCustomersOwnInTheStore_UpcomingFromTheStartOfToday()
    {
        await List(2);

        Assert.IsNotNull(_query);
        Assert.AreEqual("buyer", _query.CustomerId);
        Assert.AreEqual("s1", _query.StoreId);
        Assert.AreEqual(DateTime.UtcNow.Date, _query.UpcomingFromUtc);
        Assert.AreEqual(1, _query.PageIndex);
        Assert.AreEqual(10, _query.PageSize);
    }

    [TestMethod]
    public async Task List_DayRange_ShowsTheDatesOfTheOrderItem()
    {
        _orders.Add(Placed("o1", 1001, new OrderItem {
            Id = "i1", ProductId = "tent", RentalStartDateUtc = new DateTime(2027, 1, 14),
            RentalEndDateUtc = new DateTime(2027, 1, 16)
        }));
        _reservations.Add(new CustomerReservation {
            OrderId = "o1", OrderItemId = "i1", ProductId = "tent", FirstDate = new DateTime(2027, 1, 14),
            LastDate = new DateTime(2027, 1, 15), Resource = "Tent 1"
        });

        var row = (await List()).Reservations.Single();

        Assert.AreEqual("Tent", row.ProductName);
        Assert.AreEqual("tent", row.ProductSeName);
        Assert.AreEqual("2027-01-14 - 2027-01-16", row.Date);
        Assert.AreEqual("Tent 1", row.Option);
        Assert.AreEqual("o1", row.OrderId);
        Assert.AreEqual(1001, row.OrderNumber);
        Assert.IsFalse(row.IsPast);
    }

    [TestMethod]
    public async Task List_HourSlot_ShowsItsStartAndParameter()
    {
        _orders.Add(Placed("o1", 1001, new OrderItem
            { Id = "i1", ProductId = "tent", RentalStartDateUtc = new DateTime(2027, 1, 14, 9, 0, 0) }));
        _reservations.Add(new CustomerReservation {
            OrderId = "o1", OrderItemId = "i1", ProductId = "tent", FirstDate = new DateTime(2027, 1, 14, 9, 0, 0),
            LastDate = new DateTime(2027, 1, 14, 9, 0, 0), Parameter = "Beginner"
        });

        var row = (await List()).Reservations.Single();

        Assert.AreEqual("2027-01-14", row.Date);
        Assert.AreEqual("Beginner", row.Option);
    }

    [TestMethod]
    public async Task List_SlotsBookedBeforeTheOrderItemWasKept_FoundByProduct()
    {
        _orders.Add(Placed("o1", 1001, new OrderItem
            { Id = "i1", ProductId = "tent", RentalStartDateUtc = new DateTime(2027, 1, 14) }));
        _reservations.Add(new CustomerReservation {
            OrderId = "o1", ProductId = "tent", FirstDate = new DateTime(2027, 1, 14),
            LastDate = new DateTime(2027, 1, 14)
        });

        var row = (await List()).Reservations.Single();

        Assert.AreEqual("2027-01-14", row.Date);
    }

    [TestMethod]
    public async Task List_EndedBeforeToday_IsPast()
    {
        var yesterday = DateTime.UtcNow.Date.AddDays(-1);
        _orders.Add(Placed("o1", 1001, new OrderItem
            { Id = "i1", ProductId = "tent", RentalStartDateUtc = yesterday }));
        _reservations.Add(new CustomerReservation
            { OrderId = "o1", OrderItemId = "i1", ProductId = "tent", FirstDate = yesterday, LastDate = yesterday });

        var row = (await List()).Reservations.Single();

        Assert.IsTrue(row.IsPast);
    }

    [TestMethod]
    public async Task List_DeletedProduct_RowWithoutItsName()
    {
        _orders.Add(Placed("o1", 1001, new OrderItem
            { Id = "i1", ProductId = "gone", RentalStartDateUtc = new DateTime(2027, 1, 14) }));
        _reservations.Add(new CustomerReservation {
            OrderId = "o1", OrderItemId = "i1", ProductId = "gone", FirstDate = new DateTime(2027, 1, 14),
            LastDate = new DateTime(2027, 1, 14)
        });

        var row = (await List()).Reservations.Single();

        Assert.IsNull(row.ProductName);
        Assert.IsNull(row.ProductSeName);
        Assert.AreEqual("2027-01-14", row.Date);
        Assert.AreEqual(1001, row.OrderNumber);
    }
}
