using Grand.Business.Checkout.Services.Orders;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Services.Orders;

[TestClass]
public class ReservationReminderServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc);

    private readonly Dictionary<string, int> _hoursBefore = new() { ["store1"] = 24 };
    private Mock<IOrderMessageProviderService> _messageServiceMock;
    private IRepository<Order> _orderRepository;
    private Mock<IOrderService> _orderServiceMock;
    private IRepository<ProductReservation> _reservationRepository;
    private ReservationReminderService _service;

    public ReservationReminderServiceTests()
    {
        _orderRepository = new MongoDBRepositoryTest<Order>();
        _reservationRepository = new MongoDBRepositoryTest<ProductReservation>();
        var storeServiceMock = new Mock<IStoreService>();
        storeServiceMock.Setup(x => x.GetAllStores())
            .ReturnsAsync(() => _hoursBefore.Keys.Select(x => new Store { Id = x }).ToList());
        var settingServiceMock = new Mock<ISettingService>();
        settingServiceMock.Setup(x => x.LoadSetting<ShoppingCartSettings>(It.IsAny<string>()))
            .ReturnsAsync((string storeId) =>
                new ShoppingCartSettings { ReservationReminderHoursBefore = _hoursBefore[storeId] });
        var productServiceMock = new Mock<IProductService>();
        productServiceMock.Setup(x => x.GetProductById(It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync((string id, bool _) => new Product { Id = id });
        var customerServiceMock = new Mock<ICustomerService>();
        customerServiceMock.Setup(x => x.GetCustomerById(It.IsAny<string>()))
            .ReturnsAsync((string id) => new Customer { Id = id });
        _orderServiceMock = new Mock<IOrderService>();
        _messageServiceMock = new Mock<IOrderMessageProviderService>();
        _messageServiceMock.Setup(x => x.SendReservationReminderCustomerMessage(It.IsAny<Order>(),
            It.IsAny<OrderItem>(), It.IsAny<Product>(), It.IsAny<ProductReservation>(), It.IsAny<Customer>(),
            It.IsAny<string>())).ReturnsAsync(1);

        var reservationServiceMock = new Mock<IProductReservationService>();
        reservationServiceMock.Setup(x => x.GetTimeZone(It.IsAny<Product>())).ReturnsAsync(TimeZoneInfo.Utc);

        _service = new ReservationReminderService(_reservationRepository, _orderRepository,
            storeServiceMock.Object, settingServiceMock.Object, productServiceMock.Object,
            reservationServiceMock.Object, customerServiceMock.Object, _orderServiceMock.Object,
            _messageServiceMock.Object,
            NullLogger<ReservationReminderService>.Instance);
    }

    //an order of one reservation item, placed three days ago unless said otherwise
    private async Task<Order> AddOrder(string id, DateTime start, DateTime? end = null, string storeId = "store1",
        OrderStatusSystem status = OrderStatusSystem.Pending, DateTime? createdOnUtc = null)
    {
        var order = new Order {
            Id = id,
            StoreId = storeId,
            CustomerId = "c1",
            CustomerLanguageId = "lang1",
            OrderStatusId = (int)status,
            OrderItems = {
                new OrderItem {
                    Id = id + "-i1", ProductId = "p1", RentalStartDateUtc = start, RentalEndDateUtc = end
                }
            }
        };
        await _orderRepository.InsertAsync(order);
        //the insert stamps the creation with the clock of today
        order.CreatedOnUtc = createdOnUtc ?? Now.AddDays(-3);
        await _orderRepository.UpdateField(order.Id, x => x.CreatedOnUtc, order.CreatedOnUtc);
        return order;
    }

    private async Task<ProductReservation> AddSlot(string? orderId, DateTime date, string? orderItemId = null)
    {
        var slot = new ProductReservation {
            ProductId = "p1", Date = date, OrderId = orderId,
            OrderItemId = string.IsNullOrEmpty(orderId) ? null : orderItemId ?? orderId + "-i1"
        };
        await _reservationRepository.InsertAsync(slot);
        return slot;
    }

    private void VerifyReminders(string orderId, Times times)
    {
        _messageServiceMock.Verify(x => x.SendReservationReminderCustomerMessage(
            It.Is<Order>(o => o.Id == orderId), It.IsAny<OrderItem>(), It.IsAny<Product>(),
            It.IsAny<ProductReservation>(), It.IsAny<Customer>(), "lang1"), times);
    }

    private async Task<DateTime?> ReminderOf(ProductReservation slot)
    {
        return (await _reservationRepository.GetByIdAsync(slot.Id))!.ReminderSentOnUtc;
    }

    [TestMethod]
    public async Task SendReservationReminders_DayRangeBeginsWithinTheWindow_OneReminderForTheItem()
    {
        var start = Now.AddHours(10);
        await AddOrder("o1", start, start.AddDays(2));
        var first = await AddSlot("o1", start);
        var second = await AddSlot("o1", start.AddDays(1));
        var third = await AddSlot("o1", start.AddDays(2));

        await _service.SendReservationReminders(Now);
        await _service.SendReservationReminders(Now.AddHours(20));

        _messageServiceMock.Verify(x => x.SendReservationReminderCustomerMessage(
            It.Is<Order>(o => o.Id == "o1"), It.Is<OrderItem>(i => i.Id == "o1-i1"), It.Is<Product>(p => p.Id == "p1"),
            It.Is<ProductReservation>(r => r.Id == first.Id), It.Is<Customer>(c => c.Id == "c1"), "lang1"),
            Times.Once);
        Assert.AreEqual(Now, await ReminderOf(first));
        Assert.AreEqual(Now, await ReminderOf(second));
        Assert.AreEqual(Now, await ReminderOf(third));
        _orderServiceMock.Verify(x => x.InsertOrderNote(It.Is<OrderNote>(n =>
            n.OrderId == "o1" && !n.DisplayToCustomer && n.Note == "Reservation reminder e-mail sent")), Times.Once);
    }

    [TestMethod]
    public async Task SendReservationReminders_BeginsAfterTheWindow_NotYet()
    {
        await AddOrder("o1", Now.AddHours(30));
        var slot = await AddSlot("o1", Now.AddHours(30));

        await _service.SendReservationReminders(Now);

        VerifyReminders("o1", Times.Never());
        Assert.IsNull(await ReminderOf(slot));
    }

    [TestMethod]
    public async Task SendReservationReminders_VacantOrPastSlots_NotReminded()
    {
        await AddOrder("o1", Now.AddHours(-1));
        await AddSlot("o1", Now.AddHours(-1));
        await AddSlot("", Now.AddHours(5));
        await AddSlot(null, Now.AddHours(6));

        await _service.SendReservationReminders(Now);

        _messageServiceMock.Verify(x => x.SendReservationReminderCustomerMessage(It.IsAny<Order>(),
            It.IsAny<OrderItem>(), It.IsAny<Product>(), It.IsAny<ProductReservation>(), It.IsAny<Customer>(),
            It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task SendReservationReminders_CancelledOrder_NotReminded()
    {
        await AddOrder("o1", Now.AddHours(10), status: OrderStatusSystem.Cancelled);
        var slot = await AddSlot("o1", Now.AddHours(10));

        await _service.SendReservationReminders(Now);

        VerifyReminders("o1", Times.Never());
        Assert.AreEqual(Now, await ReminderOf(slot));
    }

    [TestMethod]
    public async Task SendReservationReminders_OrderedWhenTheReminderWasDue_NotReminded()
    {
        await AddOrder("o1", Now.AddHours(10), createdOnUtc: Now.AddHours(-1));
        var slot = await AddSlot("o1", Now.AddHours(10));

        await _service.SendReservationReminders(Now);

        VerifyReminders("o1", Times.Never());
        Assert.AreEqual(Now, await ReminderOf(slot));
    }

    [TestMethod]
    public async Task SendReservationReminders_RangeBegunAlready_NotReminded()
    {
        //the first day is over, the second begins within the window
        var start = Now.AddHours(-14);
        await AddOrder("o1", start, start.AddDays(1));
        await AddSlot("o1", start);
        var second = await AddSlot("o1", start.AddDays(1));

        await _service.SendReservationReminders(Now);

        VerifyReminders("o1", Times.Never());
        Assert.AreEqual(Now, await ReminderOf(second));
    }

    [TestMethod]
    public async Task SendReservationReminders_RemindersOff_NothingSent()
    {
        _hoursBefore["store1"] = 0;
        await AddOrder("o1", Now.AddHours(10));
        var slot = await AddSlot("o1", Now.AddHours(10));

        await _service.SendReservationReminders(Now);

        VerifyReminders("o1", Times.Never());
        Assert.IsNull(await ReminderOf(slot));
    }

    [TestMethod]
    public async Task SendReservationReminders_EachStoreItsOwnWindow()
    {
        _hoursBefore["store2"] = 6;
        await AddOrder("o1", Now.AddHours(10));
        await AddSlot("o1", Now.AddHours(10));
        await AddOrder("o2", Now.AddHours(10), storeId: "store2");
        var notYet = await AddSlot("o2", Now.AddHours(10));
        await AddOrder("o3", Now.AddHours(5), storeId: "store2");
        await AddSlot("o3", Now.AddHours(5));

        await _service.SendReservationReminders(Now);

        VerifyReminders("o1", Times.Once());
        VerifyReminders("o2", Times.Never());
        VerifyReminders("o3", Times.Once());
        Assert.IsNull(await ReminderOf(notYet));
    }

    [TestMethod]
    public async Task SendReservationReminders_TemplateInactive_MarkedWithoutNote()
    {
        _messageServiceMock.Setup(x => x.SendReservationReminderCustomerMessage(It.IsAny<Order>(),
            It.IsAny<OrderItem>(), It.IsAny<Product>(), It.IsAny<ProductReservation>(), It.IsAny<Customer>(),
            It.IsAny<string>())).ReturnsAsync(0);
        await AddOrder("o1", Now.AddHours(10));
        var slot = await AddSlot("o1", Now.AddHours(10));

        await _service.SendReservationReminders(Now);

        Assert.AreEqual(Now, await ReminderOf(slot));
        _orderServiceMock.Verify(x => x.InsertOrderNote(It.IsAny<OrderNote>()), Times.Never);
    }

    [TestMethod]
    public async Task SendReservationReminders_SendFails_TriedAgainNextRun()
    {
        _messageServiceMock.SetupSequence(x => x.SendReservationReminderCustomerMessage(It.IsAny<Order>(),
                It.IsAny<OrderItem>(), It.IsAny<Product>(), It.IsAny<ProductReservation>(), It.IsAny<Customer>(),
                It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("smtp"))
            .ReturnsAsync(1);
        await AddOrder("o1", Now.AddHours(10));
        var slot = await AddSlot("o1", Now.AddHours(10));

        await _service.SendReservationReminders(Now);
        Assert.IsNull(await ReminderOf(slot));

        await _service.SendReservationReminders(Now.AddHours(1));

        VerifyReminders("o1", Times.Exactly(2));
        Assert.AreEqual(Now.AddHours(1), await ReminderOf(slot));
    }

    [TestMethod]
    public async Task SendReservationReminders_SlotBookedBeforeItKeptTheOrderItem_ItemOfItsProduct()
    {
        var start = Now.AddHours(10);
        await AddOrder("o1", start);
        var slot = new ProductReservation { ProductId = "p1", Date = start, OrderId = "o1" };
        await _reservationRepository.InsertAsync(slot);

        await _service.SendReservationReminders(Now);

        _messageServiceMock.Verify(x => x.SendReservationReminderCustomerMessage(It.IsAny<Order>(),
            It.Is<OrderItem>(i => i.Id == "o1-i1"), It.IsAny<Product>(), It.IsAny<ProductReservation>(),
            It.IsAny<Customer>(), It.IsAny<string>()), Times.Once);
        Assert.AreEqual(Now, await ReminderOf(slot));
    }

    [TestMethod]
    public async Task SendReservationReminders_TwoItemsOfAProductBookedBeforeTheyKeptTheOrderItem_EachItsOwn()
    {
        //an hour slot, and a day range of two nights from the next midnight
        var hour = Now.AddHours(10);
        var night = Now.Date.AddDays(1);
        var order = new Order {
            Id = "o1", StoreId = "store1", CustomerId = "c1", CustomerLanguageId = "lang1",
            OrderStatusId = (int)OrderStatusSystem.Pending,
            OrderItems = {
                new OrderItem { Id = "o1-i1", ProductId = "p1", RentalStartDateUtc = hour },
                new OrderItem {
                    Id = "o1-i2", ProductId = "p1", RentalStartDateUtc = night, RentalEndDateUtc = night.AddDays(2)
                }
            }
        };
        await _orderRepository.InsertAsync(order);
        await _orderRepository.UpdateField(order.Id, x => x.CreatedOnUtc, Now.AddDays(-3));
        var hourSlot = new ProductReservation { ProductId = "p1", Date = hour, OrderId = "o1" };
        var firstNight = new ProductReservation { ProductId = "p1", Date = night, OrderId = "o1" };
        var secondNight = new ProductReservation { ProductId = "p1", Date = night.AddDays(1), OrderId = "o1" };
        await _reservationRepository.InsertAsync(hourSlot);
        await _reservationRepository.InsertAsync(firstNight);
        await _reservationRepository.InsertAsync(secondNight);

        await _service.SendReservationReminders(Now);

        _messageServiceMock.Verify(x => x.SendReservationReminderCustomerMessage(It.IsAny<Order>(),
            It.Is<OrderItem>(i => i.Id == "o1-i1"), It.IsAny<Product>(),
            It.Is<ProductReservation>(r => r.Id == hourSlot.Id), It.IsAny<Customer>(), It.IsAny<string>()), Times.Once);
        _messageServiceMock.Verify(x => x.SendReservationReminderCustomerMessage(It.IsAny<Order>(),
            It.Is<OrderItem>(i => i.Id == "o1-i2"), It.IsAny<Product>(),
            It.Is<ProductReservation>(r => r.Id == firstNight.Id), It.IsAny<Customer>(), It.IsAny<string>()),
            Times.Once);
        //the second night is not within the window yet; begun when it is
        Assert.IsNull(await ReminderOf(secondNight));
        await _service.SendReservationReminders(night.AddHours(1));
        VerifyReminders("o1", Times.Exactly(2));
        Assert.AreEqual(night.AddHours(1), await ReminderOf(secondNight));
    }

    [TestMethod]
    public async Task SendReservationReminders_OrderNotSavedYet_TriedAgainNextRun()
    {
        //a checkout books the slots before it saves the order
        var slot = await AddSlot("o1", Now.AddHours(10));

        await _service.SendReservationReminders(Now);
        Assert.IsNull(await ReminderOf(slot));

        await AddOrder("o1", Now.AddHours(10));
        await _service.SendReservationReminders(Now.AddHours(1));

        VerifyReminders("o1", Times.Once());
        Assert.AreEqual(Now.AddHours(1), await ReminderOf(slot));
    }

    [TestMethod]
    public async Task SendReservationReminders_AwaitingApproval_RemindedOnceApproved()
    {
        await AddOrder("o1", Now.AddHours(10), status: OrderStatusSystem.AwaitingApproval);
        var slot = await AddSlot("o1", Now.AddHours(10));

        await _service.SendReservationReminders(Now);
        VerifyReminders("o1", Times.Never());
        Assert.IsNull(await ReminderOf(slot));

        await _orderRepository.UpdateField("o1", x => x.OrderStatusId, (int)OrderStatusSystem.Pending);
        await _service.SendReservationReminders(Now.AddHours(1));

        VerifyReminders("o1", Times.Once());
    }

    [TestMethod]
    public async Task SendReservationReminders_HoursBeyondTheMost_TheMostApplies()
    {
        _hoursBefore["store1"] = int.MaxValue;
        var start = Now.AddHours(ShoppingCartSettings.MaxReservationReminderHoursBefore - 1);
        await AddOrder("o1", start, createdOnUtc: Now.AddDays(-60));
        await AddSlot("o1", start);
        await AddOrder("o2", Now.AddHours(ShoppingCartSettings.MaxReservationReminderHoursBefore + 1));
        var notYet = await AddSlot("o2", Now.AddHours(ShoppingCartSettings.MaxReservationReminderHoursBefore + 1));

        await _service.SendReservationReminders(Now);

        VerifyReminders("o1", Times.Once());
        VerifyReminders("o2", Times.Never());
        Assert.IsNull(await ReminderOf(notYet));
    }
}
