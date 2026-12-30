using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Messages.Commands;
using Grand.Business.Messages.Commands.Handlers.Messages;
using Grand.Domain.Catalog;
using Grand.Domain.Localization;
using Grand.Domain.Messages;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Text;

namespace Grand.Business.Messages.Tests.Commands;

[TestClass]
public class GetReservationCalendarCommandHandlerTests
{
    //an hour ahead of UTC, with no clock changes
    private static readonly TimeZoneInfo StoreTimeZone =
        TimeZoneInfo.CreateCustomTimeZone("store", TimeSpan.FromHours(1), "store", "store");

    private readonly GetReservationCalendarCommandHandler _handler;
    private readonly Dictionary<string, Product> _products = new();

    public GetReservationCalendarCommandHandlerTests()
    {
        var productServiceMock = new Mock<IProductService>();
        productServiceMock.Setup(x => x.GetProductById(It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync((string id, bool _) => _products.GetValueOrDefault(id));
        var reservationServiceMock = new Mock<IProductReservationService>();
        reservationServiceMock.Setup(x => x.GetTimeZone(It.IsAny<Product>())).ReturnsAsync(StoreTimeZone);
        var translationServiceMock = new Mock<ITranslationService>();
        translationServiceMock.Setup(x =>
                x.GetResource("Order.Order#", "lang1", It.IsAny<string>(), It.IsAny<bool>()))
            .Returns("Order #");
        _handler = new GetReservationCalendarCommandHandler(productServiceMock.Object,
            reservationServiceMock.Object, translationServiceMock.Object);
    }

    private static GetReservationCalendarCommand Command(params OrderItem[] orderItems)
    {
        var order = new Order {
            OrderNumber = 7, CreatedOnUtc = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc)
        };
        foreach (var orderItem in orderItems)
            order.OrderItems.Add(orderItem);
        return new GetReservationCalendarCommand {
            Order = order,
            Store = new Store { Id = "store1", Name = "Outdoor shop", Url = "https://store.example/" },
            Language = new Language { Id = "lang1" }
        };
    }

    private void AddProduct(string id, IntervalUnit unit, int interval = 1, bool incBothDate = false,
        ProductType type = ProductType.Reservation)
    {
        _products[id] = new Product {
            Id = id, Name = id, ProductTypeId = type, IntervalUnitId = unit, Interval = interval,
            IncBothDate = incBothDate
        };
    }

    private static string[] Lines(EmailAttachment? calendar)
    {
        Assert.IsNotNull(calendar);
        Assert.AreEqual("reservations.ics", calendar.FileName);
        Assert.AreEqual("text/calendar; charset=utf-8; method=PUBLISH", calendar.ContentType);
        return Encoding.UTF8.GetString(calendar.Content).Split("\r\n");
    }

    [TestMethod]
    public async Task Handle_NoReservationItem_NoCalendar()
    {
        AddProduct("shirt", IntervalUnit.Day, type: ProductType.SimpleProduct);

        var calendar = await _handler.Handle(Command(new OrderItem { Id = "i1", ProductId = "shirt" }), default);

        Assert.IsNull(calendar);
    }

    [TestMethod]
    public async Task Handle_DayRangeBookingBothDates_StoreDatesToTheEndDateIncluded()
    {
        AddProduct("Tent", IntervalUnit.Day, incBothDate: true);
        //the store's midnights of 11 and 14 January
        var orderItem = new OrderItem {
            Id = "i1", ProductId = "Tent",
            RentalStartDateUtc = new DateTime(2027, 1, 10, 23, 0, 0, DateTimeKind.Utc),
            RentalEndDateUtc = new DateTime(2027, 1, 13, 23, 0, 0, DateTimeKind.Utc)
        };

        var lines = Lines(await _handler.Handle(Command(orderItem), default));

        CollectionAssert.Contains(lines, "UID:i1@store.example");
        CollectionAssert.Contains(lines, "DTSTART;VALUE=DATE:20270111");
        CollectionAssert.Contains(lines, "DTEND;VALUE=DATE:20270115");
        CollectionAssert.Contains(lines, "SUMMARY:Tent");
        CollectionAssert.Contains(lines, "LOCATION:Outdoor shop");
        CollectionAssert.Contains(lines, "DESCRIPTION:Order #7");
        CollectionAssert.Contains(lines, "DTSTAMP:20261203T100000Z");
    }

    [TestMethod]
    public async Task Handle_DayRangeBookingNights_EndDateNotIncluded()
    {
        AddProduct("Room", IntervalUnit.Day);
        //the store's midnights of 11 and 14 January: the nights of 11, 12 and 13
        var orderItem = new OrderItem {
            Id = "i1", ProductId = "Room",
            RentalStartDateUtc = new DateTime(2027, 1, 10, 23, 0, 0, DateTimeKind.Utc),
            RentalEndDateUtc = new DateTime(2027, 1, 13, 23, 0, 0, DateTimeKind.Utc)
        };

        var lines = Lines(await _handler.Handle(Command(orderItem), default));

        CollectionAssert.Contains(lines, "DTSTART;VALUE=DATE:20270111");
        CollectionAssert.Contains(lines, "DTEND;VALUE=DATE:20270114");
    }

    [TestMethod]
    public async Task Handle_DayWithoutEndDate_OneDay()
    {
        AddProduct("Tent", IntervalUnit.Day, incBothDate: true);
        var orderItem = new OrderItem {
            Id = "i1", ProductId = "Tent", RentalStartDateUtc = new DateTime(2027, 1, 10, 23, 0, 0, DateTimeKind.Utc)
        };

        var lines = Lines(await _handler.Handle(Command(orderItem), default));

        CollectionAssert.Contains(lines, "DTSTART;VALUE=DATE:20270111");
        CollectionAssert.Contains(lines, "DTEND;VALUE=DATE:20270112");
    }

    [TestMethod]
    public async Task Handle_HourSlot_InstantForTheProductsInterval()
    {
        AddProduct("Wall", IntervalUnit.Hour, 2);
        AddProduct("Kayak", IntervalUnit.Minute, 30);
        var wall = new OrderItem {
            Id = "i1", ProductId = "Wall", RentalStartDateUtc = new DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc)
        };
        var kayak = new OrderItem {
            Id = "i2", ProductId = "Kayak", RentalStartDateUtc = new DateTime(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc)
        };

        var lines = Lines(await _handler.Handle(Command(wall, kayak), default));

        Assert.AreEqual(2, lines.Count(x => x == "BEGIN:VEVENT"));
        CollectionAssert.Contains(lines, "DTSTART:20261215T090000Z");
        CollectionAssert.Contains(lines, "DTEND:20261215T110000Z");
        CollectionAssert.Contains(lines, "DTSTART:20261216T080000Z");
        CollectionAssert.Contains(lines, "DTEND:20261216T083000Z");
    }

    [TestMethod]
    public async Task Handle_OtherItemsAndDeletedProduct_OnlyTheReservations()
    {
        AddProduct("Wall", IntervalUnit.Hour);
        AddProduct("shirt", IntervalUnit.Day, type: ProductType.SimpleProduct);
        var date = new DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);

        var lines = Lines(await _handler.Handle(Command(
            new OrderItem { Id = "i1", ProductId = "Wall", RentalStartDateUtc = date },
            new OrderItem { Id = "i2", ProductId = "shirt" },
            new OrderItem { Id = "i3", ProductId = "deleted", RentalStartDateUtc = date }), default));

        Assert.AreEqual(1, lines.Count(x => x == "BEGIN:VEVENT"));
        CollectionAssert.Contains(lines, "UID:i1@store.example");
    }
}
