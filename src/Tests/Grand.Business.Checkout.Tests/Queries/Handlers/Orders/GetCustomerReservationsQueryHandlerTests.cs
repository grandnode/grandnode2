using Grand.Business.Checkout.Queries.Handlers.Orders;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Data;
using Grand.Data.Tests.LiteDb;
using Grand.Data.Tests.MongoDb;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Business.Checkout.Tests.Queries.Handlers.Orders;

[TestClass]
public class GetCustomerReservationsQueryHandlerTests
{
    private static readonly DateTime Today = new(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);

    private GetCustomerReservationsQueryHandler _handler;
    private IRepository<Order> _orderRepository;
    private IRepository<ProductReservation> _reservationRepository;

    public GetCustomerReservationsQueryHandlerTests()
    {
        _orderRepository = new MongoDBRepositoryTest<Order>();
        _reservationRepository = new MongoDBRepositoryTest<ProductReservation>();
        _handler = new GetCustomerReservationsQueryHandler(_orderRepository, _reservationRepository);
    }

    private async Task Order(string id, string customerId = "c1", string storeId = "s1",
        OrderStatusSystem status = OrderStatusSystem.Pending, bool deleted = false)
    {
        await _orderRepository.InsertAsync(new Order {
            Id = id, CustomerId = customerId, StoreId = storeId, OrderStatusId = (int)status, Deleted = deleted,
            OrderItems = {
                new OrderItem { Id = id + "-i1", ProductId = "p1", RentalStartDateUtc = Today },
                new OrderItem { Id = id + "-i2", ProductId = "simple" }
            }
        });
    }

    private async Task Slot(string orderId, DateTime date, string? orderItemId = null, string? resource = null,
        string? parameter = null)
    {
        await _reservationRepository.InsertAsync(new ProductReservation {
            ProductId = "p1", Date = date, OrderId = orderId, OrderItemId = orderItemId ?? orderId + "-i1",
            Resource = resource, Parameter = parameter
        });
    }

    private Task<IPagedList<CustomerReservation>> Handle(int pageIndex = 0, int pageSize = int.MaxValue)
    {
        return _handler.Handle(new GetCustomerReservationsQuery {
            CustomerId = "c1", StoreId = "s1", UpcomingFromUtc = Today, PageIndex = pageIndex, PageSize = pageSize
        }, CancellationToken.None);
    }

    [TestMethod]
    public async Task Handle_ReturnsOnlyTheCustomersOwnInTheStore()
    {
        await Order("mine");
        await Order("other-customer", "c2");
        await Order("other-store", storeId: "s2");
        await Slot("mine", Today.AddDays(1));
        await Slot("other-customer", Today.AddDays(2));
        await Slot("other-store", Today.AddDays(3));

        var result = await Handle();

        Assert.AreEqual(1, result.TotalCount);
        Assert.AreEqual("mine", result[0].OrderId);
    }

    [TestMethod]
    public async Task Handle_CancelledOrDeletedOrder_NotListed()
    {
        await Order("cancelled", status: OrderStatusSystem.Cancelled);
        await Order("deleted", deleted: true);
        await Slot("cancelled", Today.AddDays(1));
        await Slot("deleted", Today.AddDays(2));

        var result = await Handle();

        Assert.AreEqual(0, result.TotalCount);
    }

    [TestMethod]
    public async Task Handle_SlotsOfOneItem_OneRowWithFirstAndLastDate()
    {
        await Order("o1");
        await Slot("o1", Today.AddDays(5), resource: "Tent 1");
        await Slot("o1", Today.AddDays(6), resource: "Tent 1");
        await Slot("o1", Today.AddDays(4), resource: "Tent 1");

        var result = await Handle();

        Assert.AreEqual(1, result.TotalCount);
        var row = result[0];
        Assert.AreEqual("o1-i1", row.OrderItemId);
        Assert.AreEqual("p1", row.ProductId);
        Assert.AreEqual(Today.AddDays(4), row.FirstDate.ToUniversalTime());
        Assert.AreEqual(Today.AddDays(6), row.LastDate.ToUniversalTime());
        Assert.AreEqual("Tent 1", row.Resource);
    }

    [TestMethod]
    public async Task Handle_TwoItemsOfOneOrder_TwoRows()
    {
        await Order("o1");
        await Slot("o1", Today.AddDays(1), "o1-i1", parameter: "Beginner");
        await Slot("o1", Today.AddDays(2), "o1-i3", parameter: "Advanced");

        var result = await Handle();

        Assert.AreEqual(2, result.TotalCount);
        CollectionAssert.AreEqual(new[] { "Beginner", "Advanced" }, result.Select(x => x.Parameter).ToArray());
    }

    [TestMethod]
    public async Task Handle_UpcomingFirstSoonestFirst_ThenPastLatestFirst()
    {
        await Order("o1");
        await Slot("o1", Today.AddDays(-10), "past-old");
        await Slot("o1", Today.AddDays(9), "upcoming-late");
        await Slot("o1", Today.AddDays(-2), "past-recent");
        await Slot("o1", Today.AddDays(1), "upcoming-soon");
        //a range that began before today and lasts into it is still upcoming
        await Slot("o1", Today.AddDays(-1), "ongoing");
        await Slot("o1", Today, "ongoing");

        var result = await Handle();

        CollectionAssert.AreEqual(new[] { "ongoing", "upcoming-soon", "upcoming-late", "past-recent", "past-old" },
            result.Select(x => x.OrderItemId).ToArray());
    }

    [TestMethod]
    public async Task Handle_LiteDb_UpcomingFirst_ThenPast()
    {
        _orderRepository = new LiteDBRepositoryMock<Order>();
        _reservationRepository = new LiteDBRepositoryMock<ProductReservation>();
        _handler = new GetCustomerReservationsQueryHandler(_orderRepository, _reservationRepository);
        await Order("o1");
        await Order("cancelled", status: OrderStatusSystem.Cancelled);
        await Slot("o1", Today.AddDays(-2), "past");
        await Slot("o1", Today.AddDays(3), "upcoming", "Tent 1");
        await Slot("o1", Today.AddDays(4), "upcoming", "Tent 1");
        await Slot("cancelled", Today.AddDays(1));

        var result = await Handle();

        CollectionAssert.AreEqual(new[] { "upcoming", "past" }, result.Select(x => x.OrderItemId).ToArray());
        Assert.AreEqual("Tent 1", result[0].Resource);
    }

    [TestMethod]
    public async Task Handle_Paging_RunsFromUpcomingIntoPast()
    {
        await Order("o1");
        await Slot("o1", Today.AddDays(1), "u1");
        await Slot("o1", Today.AddDays(2), "u2");
        await Slot("o1", Today.AddDays(3), "u3");
        await Slot("o1", Today.AddDays(-1), "p1");
        await Slot("o1", Today.AddDays(-2), "p2");

        var first = await Handle(0, 2);
        var second = await Handle(1, 2);
        var third = await Handle(2, 2);

        CollectionAssert.AreEqual(new[] { "u1", "u2" }, first.Select(x => x.OrderItemId).ToArray());
        CollectionAssert.AreEqual(new[] { "u3", "p1" }, second.Select(x => x.OrderItemId).ToArray());
        CollectionAssert.AreEqual(new[] { "p2" }, third.Select(x => x.OrderItemId).ToArray());
        Assert.AreEqual(5, second.TotalCount);
        Assert.AreEqual(3, second.TotalPages);
    }

    [TestMethod]
    public async Task Handle_VacantSlotOfTheProduct_NotListed()
    {
        await Order("o1");
        await Slot("o1", Today.AddDays(1));
        await _reservationRepository.InsertAsync(new ProductReservation
            { ProductId = "p1", Date = Today.AddDays(2), OrderId = "" });

        var result = await Handle();

        Assert.AreEqual(1, result.TotalCount);
    }

    [TestMethod]
    public async Task Handle_NoOrders_Empty()
    {
        var result = await Handle();

        Assert.AreEqual(0, result.TotalCount);
        Assert.AreEqual(0, result.Count);
    }
}
