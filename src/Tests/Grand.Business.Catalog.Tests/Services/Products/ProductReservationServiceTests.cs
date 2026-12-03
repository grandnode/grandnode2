using Grand.Business.Catalog.Services.Products;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Data;
using Grand.Data.Mongo;
using Grand.Data.Tests.LiteDb;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Orders;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Catalog.Tests.Services.Products;

[TestClass]
public class ProductReservationServiceTests
{
    private Mock<IMediator> _mediatorMock;
    private IRepository<ProductReservation> _repository;
    private ShoppingCartSettings _shoppingCartSettings;
    //UTC unless a test sets the store's zone: a stored day slot is then the UTC midnight of Day(d)
    private TimeZoneInfo _storeTimeZone = TimeZoneInfo.Utc;
    private readonly Mock<ISettingService> _settingServiceMock = new();
    private readonly Mock<IDateTimeService> _dateTimeServiceMock = new();

    private ProductReservationService _service;

    public ProductReservationServiceTests()
    {
        _repository = new MongoDBRepositoryTest<ProductReservation>();
        _mediatorMock = new Mock<IMediator>();
        _shoppingCartSettings = new ShoppingCartSettings { ReservationHoldMinutes = 10 };

        //every store has the zone of _storeTimeZone unless a test sets another
        _settingServiceMock.Setup(x => x.LoadSetting<DateTimeSettings>(It.IsAny<string?>()))
            .ReturnsAsync(() => new DateTimeSettings { DefaultStoreTimeZoneId = _storeTimeZone.Id });
        _dateTimeServiceMock.Setup(x => x.FindTimeZoneById(It.IsAny<string>())).Returns(() => _storeTimeZone);

        _service = new ProductReservationService(_repository, _mediatorMock.Object, new MongoResourceLockTest(),
            _shoppingCartSettings, _dateTimeServiceMock.Object, _settingServiceMock.Object);
    }

    [TestMethod]
    public async Task GetProductReservationsByProductIdTest()
    {
        //Arrange
        await _repository.InsertAsync(new ProductReservation { ProductId = "1" });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1" });
        await _repository.InsertAsync(new ProductReservation { ProductId = "2" });
        //Act
        var result = await _service.GetProductReservationsByProductId("1", null, null, null);

        Assert.HasCount(2, result);
    }

    [TestMethod]
    public async Task GetProductReservationsByProductId_Range_IncludesFromExcludesTo()
    {
        var from = new DateTime(2030, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = from.AddMonths(1);
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from.AddDays(-1) });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = to.AddMinutes(-1) });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = to });

        var result = await _service.GetProductReservationsByProductId("1", null, from, to);

        CollectionAssert.AreEqual(new[] { from, to.AddMinutes(-1) }, result.Select(x => x.Date).ToArray());
    }

    [TestMethod]
    public async Task GetProductReservationsByProductId_Parameter_KeepsOnlyThatParameter()
    {
        await _repository.InsertAsync(new ProductReservation { Id = "a", ProductId = "1", Parameter = "Room A" });
        await _repository.InsertAsync(new ProductReservation { Id = "b", ProductId = "1", Parameter = "Room B" });

        var result = await _service.GetProductReservationsByProductId("1", null, null, null, parameter: "Room A");

        CollectionAssert.AreEqual(new[] { "a" }, result.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public async Task GetFirstVacantDates_OneEntryPerParameterOfLaterVacantSlots_EarliestFirst()
    {
        var from = new DateTime(2030, 3, 10, 0, 0, 0, DateTimeKind.Utc);
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from.AddHours(3), Parameter = "Room A" });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from.AddHours(2), Parameter = "Room A" });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from.AddHours(1), Parameter = "Room B" });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from.AddHours(5), Parameter = "" });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from.AddHours(4), Parameter = null });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from.AddHours(-1), Parameter = "Past" });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from, Parameter = "Booked", OrderId = "o1" });
        await _repository.InsertAsync(new ProductReservation { ProductId = "2", Date = from, Parameter = "Other" });

        var result = await _service.GetFirstVacantDates("1", from);

        CollectionAssert.AreEqual(new[] {
            new FirstVacantDate("Room B", from.AddHours(1)),
            new FirstVacantDate("Room A", from.AddHours(2)),
            new FirstVacantDate("", from.AddHours(4))
        }, result.ToArray());
    }

    [TestMethod]
    public async Task GetFirstVacantDates_SameFirstDate_OrderedByParameter()
    {
        var from = new DateTime(2030, 3, 10, 0, 0, 0, DateTimeKind.Utc);
        foreach (var parameter in new[] { "Beginner", "Advanced", "Expert" })
            await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from, Parameter = parameter });

        var result = await _service.GetFirstVacantDates("1", from);

        CollectionAssert.AreEqual(new[] { "Advanced", "Beginner", "Expert" },
            result.Select(x => x.Parameter).ToArray());
    }

    [TestMethod]
    public async Task GetFirstVacantDates_SkipsSlotsHeldInACart()
    {
        var from = new DateTime(2030, 3, 10, 0, 0, 0, DateTimeKind.Utc);
        await _repository.InsertAsync(new ProductReservation
            { ProductId = "1", Date = from, Parameter = "Room A", HeldUntilUtc = DateTime.UtcNow.AddMinutes(5) });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from.AddDays(1), Parameter = "Room A" });
        await _repository.InsertAsync(new ProductReservation
            { ProductId = "1", Date = from, Parameter = "Room B", HeldUntilUtc = DateTime.UtcNow.AddMinutes(5) });
        //a hold that ran out leaves the slot free again
        await _repository.InsertAsync(new ProductReservation
            { ProductId = "1", Date = from.AddDays(2), Parameter = "Room C", HeldUntilUtc = DateTime.UtcNow.AddMinutes(-1) });

        var result = await _service.GetFirstVacantDates("1", from);

        CollectionAssert.AreEqual(new[] {
            new FirstVacantDate("Room A", from.AddDays(1)), new FirstVacantDate("Room C", from.AddDays(2))
        }, result.ToArray());
    }

    //tent A of the 10th–14th: the 11th held by another customer's item, the 13th by the customer's item "mine"
    private async Task<Customer> GivenDaySlotsWithHolds()
    {
        var held = DateTime.UtcNow.AddMinutes(5);
        await _repository.InsertAsync(new ProductReservation { ProductId = "p1", Date = Day(10), Resource = "A" });
        await _repository.InsertAsync(new ProductReservation {
            ProductId = "p1", Date = Day(11), Resource = "A", ShoppingCartItemId = "other", HeldByCustomerId = "c2",
            HeldUntilUtc = held
        });
        //a range books a resource whatever the parameter of its slots
        await _repository.InsertAsync(new ProductReservation
            { ProductId = "p1", Date = Day(12), Resource = "A", Parameter = "Other" });
        await _repository.InsertAsync(new ProductReservation {
            ProductId = "p1", Date = Day(13), Resource = "A", ShoppingCartItemId = "mine", HeldByCustomerId = "c1",
            HeldUntilUtc = held
        });
        //after the last date: a range is followed only within the dates read
        await _repository.InsertAsync(new ProductReservation { ProductId = "p1", Date = Day(14), Resource = "A" });
        await _repository.InsertAsync(new ProductReservation
            { ProductId = "p1", Date = Day(10), Resource = "B", OrderId = "o1" });
        await _repository.InsertAsync(new ProductReservation { ProductId = "2", Date = Day(11), Resource = "A" });

        var customer = new Customer { Id = "c1" };
        customer.ShoppingCartItems.Add(new ShoppingCartItem { Id = "mine", ProductId = "p1" });
        return customer;
    }

    private static string[] LastEndDates(IEnumerable<ReservationAvailableDate> dates) =>
        dates.Select(x => $"{x.Date:MM-dd}>{x.LastEndDate:MM-dd}").ToArray();

    [TestMethod]
    public async Task GetAvailability_DayProduct_ItemEdited_KeepsItsHold()
    {
        var customer = await GivenDaySlotsWithHolds();

        var dates = await _service.GetAvailability(DayProduct, customer, Day(10), Day(13), "Room A", "mine");

        CollectionAssert.AreEqual(new[] { "01-10>01-11", "01-12>01-14", "01-13>01-14" }, LastEndDates(dates));
    }

    [TestMethod]
    public async Task GetAvailability_DayProduct_NewItem_TheCustomersOtherItemHoldsItsSlots()
    {
        var customer = await GivenDaySlotsWithHolds();

        var dates = await _service.GetAvailability(DayProduct, customer, Day(10), Day(13), null, null);

        //the cart would not give a new item the 13th: it is held by "mine"
        CollectionAssert.AreEqual(new[] { "01-10>01-11", "01-12>01-13" }, LastEndDates(dates));
    }

    [TestMethod]
    public async Task GetAvailability_DayProduct_ItemOfAnotherCustomer_KeepsNothing()
    {
        var customer = await GivenDaySlotsWithHolds();

        var dates = await _service.GetAvailability(DayProduct, customer, Day(10), Day(13), null, "other");

        CollectionAssert.AreEqual(new[] { "01-10>01-11", "01-12>01-13" }, LastEndDates(dates));
    }

    [TestMethod]
    public async Task GetAvailability_HourProduct_FreeSlotsOfTheParameter_WithoutCartSlots()
    {
        var product = new Product {
            Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour
        };
        var day = Day(10);
        await _repository.InsertAsync(new ProductReservation
            { Id = "a1", ProductId = "1", Date = day.AddHours(10), Parameter = "Room A", Duration = "1 h" });
        await _repository.InsertAsync(new ProductReservation
            { Id = "inCart", ProductId = "1", Date = day.AddHours(11), Parameter = "Room A" });
        await _repository.InsertAsync(new ProductReservation {
            Id = "heldByOther", ProductId = "1", Date = day.AddHours(12), Parameter = "Room A",
            HeldByCustomerId = "c2", HeldUntilUtc = DateTime.UtcNow.AddMinutes(5)
        });
        await _repository.InsertAsync(new ProductReservation
            { Id = "b1", ProductId = "1", Date = day.AddHours(10), Parameter = "Room B" });
        var customer = new Customer { Id = "c1" };
        customer.ShoppingCartItems.Add(new ShoppingCartItem { Id = "item", ReservationId = "inCart" });

        var dates = await _service.GetAvailability(product, customer, day, day, "Room A", null);
        //the item edited may keep its slot
        var edited = await _service.GetAvailability(product, customer, day, day, "Room A", "item");

        Assert.HasCount(1, dates);
        Assert.AreEqual(day, dates[0].Date);
        Assert.AreEqual(new ReservationAvailableSlot("a1", day.AddHours(10), "Room A", "1 h"), dates[0].Slots.Single());
        CollectionAssert.AreEqual(new[] { "a1", "inCart" }, edited.Single().Slots.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public async Task GetAvailability_HourProduct_StartsFromNow()
    {
        var product = new Product {
            Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour
        };
        var now = DateTime.UtcNow;
        await _repository.InsertAsync(new ProductReservation { Id = "past", ProductId = "1", Date = now.AddDays(-1) });
        await _repository.InsertAsync(new ProductReservation { Id = "next", ProductId = "1", Date = now.AddDays(1) });

        var dates = await _service.GetAvailability(product, new Customer { Id = "c1" }, now.AddDays(-1),
            now.AddDays(1), null, null);

        CollectionAssert.AreEqual(new[] { "next" }, dates.SelectMany(x => x.Slots).Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public async Task GetAvailability_DayProductWithRules_StartsWithinTheHorizonRunsPastIt()
    {
        var product = new Product {
            Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day,
            ReservationMinimumDays = 2, ReservationHorizonDays = 2
        };
        var today = DateTime.UtcNow.Date;
        for (var day = 1; day <= 6; day++)
            await _repository.InsertAsync(new ProductReservation
                { ProductId = "1", Date = today.AddDays(day), Resource = "A" });

        var dates = await _service.GetAvailability(product, new Customer { Id = "c1" }, today.AddDays(1),
            today.AddDays(3), null, null);

        //the 3rd day is past the horizon, but a range starting before it runs on, read past the last date asked
        //by the minimum: the slots up to the 5th, a range ending on the 6th
        CollectionAssert.AreEqual(
            new[] { (today.AddDays(1), today.AddDays(3), today.AddDays(6)), (today.AddDays(2), today.AddDays(4), today.AddDays(6)) },
            dates.Select(x => (x.Date, x.FirstEndDate!.Value, x.LastEndDate!.Value)).ToArray());
    }

    [TestMethod]
    public async Task GetAvailability_DatesPastTheHorizon_ReturnsEmpty()
    {
        var product = new Product {
            Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day,
            ReservationMinimumDays = 2, ReservationHorizonDays = 2
        };
        var today = DateTime.UtcNow.Date;
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = today.AddDays(3) });

        var dates = await _service.GetAvailability(product, new Customer { Id = "c1" }, today.AddDays(3),
            today.AddDays(5), null, null);

        Assert.IsEmpty(dates);
    }

    [TestMethod]
    public async Task GetAvailability_HourProductWithRules_SlotsAfterTheLeadTimeWithinTheHorizon()
    {
        var product = new Product {
            Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour,
            ReservationLeadTimeHours = 3, ReservationHorizonDays = 2
        };
        var now = DateTime.UtcNow;
        await _repository.InsertAsync(new ProductReservation { Id = "soon", ProductId = "1", Date = now.AddHours(1) });
        await _repository.InsertAsync(new ProductReservation { Id = "next", ProductId = "1", Date = now.AddDays(1) });
        await _repository.InsertAsync(new ProductReservation { Id = "late", ProductId = "1", Date = now.AddDays(5) });

        var dates = await _service.GetAvailability(product, new Customer { Id = "c1" }, now.Date,
            now.Date.AddDays(6), null, null);

        CollectionAssert.AreEqual(new[] { "next" }, dates.SelectMany(x => x.Slots).Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public async Task GetAvailability_DatesInThePast_ReturnsEmpty()
    {
        var product = new Product {
            Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day
        };
        var yesterday = DateTime.UtcNow.Date.AddDays(-1);
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = yesterday });

        var dates = await _service.GetAvailability(product, new Customer { Id = "c1" }, yesterday.AddDays(-7),
            yesterday, null, null);

        Assert.IsEmpty(dates);
    }

    [TestMethod]
    public async Task GetFirstVacantDates_NoVacantSlot_ReturnsEmpty()
    {
        var from = new DateTime(2030, 3, 10, 0, 0, 0, DateTimeKind.Utc);
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from.AddDays(-1) });
        await _repository.InsertAsync(new ProductReservation { ProductId = "1", Date = from.AddDays(1), OrderId = "o1" });

        var result = await _service.GetFirstVacantDates("1", from);

        Assert.IsEmpty(result);
    }

    [TestMethod]
    public async Task InsertProductReservationTest()
    {
        //Arrange
        var p = new ProductReservation { ProductId = "1" };
        //Act
        await _service.InsertProductReservation(p);
        //Assert
        Assert.AreEqual(1, _repository.Table.Count());
    }

    [TestMethod]
    public async Task UpdateProductReservationTest()
    {
        //Arrange
        var p = new ProductReservation { ProductId = "1" };
        await _repository.InsertAsync(p);
        //Act
        p.ProductId = "2";
        await _service.UpdateProductReservation(p);

        Assert.AreEqual("2", _repository.Table.First().ProductId);
    }

    [TestMethod]
    public async Task DeleteProductReservationTest()
    {
        //Arrange
        var p = new ProductReservation { ProductId = "1" };
        await _repository.InsertAsync(p);
        //Act
        await _service.DeleteProductReservation(p);
        //Assert
        Assert.AreEqual(0, _repository.Table.Count());
    }

    [TestMethod]
    public async Task GetProductReservationTest()
    {
        //Arrange
        var p = new ProductReservation { ProductId = "1" };
        await _repository.InsertAsync(p);
        //Act
        var result = await _service.GetProductReservation(p.Id);
        //Assert
        Assert.IsNotNull(result);
        Assert.AreEqual("1", result.ProductId);
    }

    [TestMethod]
    public async Task CancelReservationsByOrderIdTest()
    {
        //Arrange
        await _repository.InsertAsync(new ProductReservation { OrderId = "1" });
        await _repository.InsertAsync(new ProductReservation { OrderId = "2" });
        //Act
        await _service.CancelReservationsByOrderId("1");
        //Assert
        Assert.AreEqual(0, _repository.Table.Where(x => x.OrderId == "1").Count());
    }

    private static readonly Product HourProduct = new() {
        Id = "p1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour
    };

    private static readonly Product DayProduct = new() {
        Id = "p1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day
    };

    //UTC, as stored slots are read back: a local date would come back shifted by the offset
    private static DateTime Day(int day)
    {
        return new DateTime(2030, 1, day, 0, 0, 0, DateTimeKind.Utc);
    }

    private async Task<ProductReservation> InsertSlot(DateTime date, string? resource = null, string? orderId = "",
        string productId = "p1")
    {
        var slot = new ProductReservation { ProductId = productId, Date = date, Resource = resource, OrderId = orderId };
        await _repository.InsertAsync(slot);
        return slot;
    }

    private static ShoppingCartItem DayRange(int fromDay, int toDay)
    {
        return new ShoppingCartItem {
            ProductId = "p1",
            RentalStartDateUtc = Day(fromDay),
            RentalEndDateUtc = Day(toDay)
        };
    }

    [TestMethod]
    public async Task TryBook_VacantSlot_BooksIt()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));

        var booked = await _service.TryBook(HourProduct, new ShoppingCartItem { ReservationId = slot.Id }, "o1", "oi1");

        Assert.IsNotNull(booked);
        Assert.AreEqual(slot.Id, booked.Single().Id);
        Assert.AreEqual("o1", (await _repository.GetByIdAsync(slot.Id))!.OrderId);
    }

    [TestMethod]
    public async Task TryBook_SlotRemindedForACancelledOrder_RemindedAgain()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        await _repository.UpdateField(slot.Id, x => x.ReminderSentOnUtc, Day(9));

        var booked = await _service.TryBook(HourProduct, new ShoppingCartItem { ReservationId = slot.Id }, "o1", "oi1");

        Assert.IsNull(booked!.Single().ReminderSentOnUtc);
        Assert.IsNull((await _repository.GetByIdAsync(slot.Id))!.ReminderSentOnUtc);
    }

    [TestMethod]
    public async Task TryBook_SlotTaken_ReturnsNull()
    {
        var slot = await InsertSlot(Day(10).AddHours(9), orderId: "other");

        var booked = await _service.TryBook(HourProduct, new ShoppingCartItem { ReservationId = slot.Id }, "o1", "oi1");

        Assert.IsNull(booked);
        Assert.AreEqual("other", (await _repository.GetByIdAsync(slot.Id))!.OrderId);
    }

    [TestMethod]
    public async Task TryBook_SlotOfAnotherProduct_ReturnsNull()
    {
        var slot = await InsertSlot(Day(10).AddHours(9), productId: "p2");

        var booked = await _service.TryBook(HourProduct, new ShoppingCartItem { ReservationId = slot.Id }, "o1", "oi1");

        Assert.IsNull(booked);
        Assert.AreEqual("", (await _repository.GetByIdAsync(slot.Id))!.OrderId);
    }

    [TestMethod]
    public async Task TryBook_SameSlotTwice_SecondReturnsNull()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        var item = new ShoppingCartItem { ReservationId = slot.Id };

        await _service.TryBook(HourProduct, item, "o1", "oi1");
        var second = await _service.TryBook(HourProduct, item, "o1", "oi1");

        Assert.IsNull(second);
    }

    [TestMethod]
    public async Task TryBook_DayRange_BooksOneResource()
    {
        var a10 = await InsertSlot(Day(10), "A");
        var a11 = await InsertSlot(Day(11), "A");
        var a12 = await InsertSlot(Day(12), "A");
        var b10 = await InsertSlot(Day(10), "B");

        var booked = await _service.TryBook(DayProduct, DayRange(10, 12), "o1", "oi1");

        Assert.IsNotNull(booked);
        CollectionAssert.AreEquivalent(new[] { a10.Id, a11.Id }, booked.Select(x => x.Id).ToList());
        Assert.AreEqual(2, _repository.Table.Count(x => x.OrderId == "o1"));
        Assert.AreEqual("", (await _repository.GetByIdAsync(a12.Id))!.OrderId);
        Assert.AreEqual("", (await _repository.GetByIdAsync(b10.Id))!.OrderId);
    }

    [TestMethod]
    public async Task TryBook_DayRangeResourceTaken_BooksNextResource()
    {
        await InsertSlot(Day(10), "A");
        await InsertSlot(Day(11), "A", "other");
        var b10 = await InsertSlot(Day(10), "B");
        var b11 = await InsertSlot(Day(11), "B");

        var booked = await _service.TryBook(DayProduct, DayRange(10, 12), "o1", "oi1");

        Assert.IsNotNull(booked);
        CollectionAssert.AreEquivalent(new[] { b10.Id, b11.Id }, booked.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task TryBook_DayRangeOverlappingSecondLine_TakesAnotherResourceThenRefuses()
    {
        await InsertSlot(Day(10), "A");
        await InsertSlot(Day(10), "B");

        var first = await _service.TryBook(DayProduct, DayRange(10, 11), "o1", "oi1");
        var second = await _service.TryBook(DayProduct, DayRange(10, 11), "o1", "oi1");
        var third = await _service.TryBook(DayProduct, DayRange(10, 11), "o1", "oi1");

        Assert.AreNotEqual(first!.Single().Resource, second!.Single().Resource);
        Assert.IsNull(third);
    }

    [TestMethod]
    public async Task TryBook_DayRangeNoResourceFree_ReturnsNull()
    {
        await InsertSlot(Day(10), "A");
        await InsertSlot(Day(11), "A", "other");

        var booked = await _service.TryBook(DayProduct, DayRange(10, 12), "o1", "oi1");

        Assert.IsNull(booked);
        Assert.AreEqual(0, _repository.Table.Count(x => x.OrderId == "o1"));
    }

    private async Task Hold(ShoppingCartItem item, params ProductReservation[] slots)
    {
        await Hold(item, DateTime.UtcNow.AddMinutes(5), slots);
    }

    private async Task Hold(ShoppingCartItem item, DateTime heldUntilUtc, params ProductReservation[] slots)
    {
        foreach (var slot in slots)
        {
            slot.ShoppingCartItemId = item.Id;
            slot.HeldByCustomerId = "c1";
            slot.HeldUntilUtc = heldUntilUtc;
            await _repository.UpdateAsync(slot);
        }
    }

    [TestMethod]
    public async Task TryBook_DayRange_BooksTheHeldResource()
    {
        await InsertSlot(Day(10), "A");
        await InsertSlot(Day(11), "A");
        var b10 = await InsertSlot(Day(10), "B");
        var b11 = await InsertSlot(Day(11), "B");
        var item = DayRange(10, 12);
        item.Id = "sci1";
        await Hold(item, b10, b11);

        var booked = await _service.TryBook(DayProduct, item, "o1", "oi1");

        Assert.IsNotNull(booked);
        CollectionAssert.AreEquivalent(new[] { b10.Id, b11.Id }, booked.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task TryBook_DayRangeHeldSlotTaken_BooksAnotherResource()
    {
        var a10 = await InsertSlot(Day(10), "A");
        var a11 = await InsertSlot(Day(11), "A");
        var b10 = await InsertSlot(Day(10), "B");
        var b11 = await InsertSlot(Day(11), "B", "other");
        var item = DayRange(10, 12);
        item.Id = "sci1";
        await Hold(item, b10, b11);

        var booked = await _service.TryBook(DayProduct, item, "o1", "oi1");

        Assert.IsNotNull(booked);
        CollectionAssert.AreEquivalent(new[] { a10.Id, a11.Id }, booked.Select(x => x.Id).ToList());
        Assert.AreEqual("", (await _repository.GetByIdAsync(b10.Id))!.OrderId);
    }

    [TestMethod]
    public async Task TryBook_DayRange_TakesTheResourceFirstByDate()
    {
        //B was added first, but A's slots come earlier in the day - the order the cart sees them in
        await InsertSlot(Day(10).AddHours(1), "B");
        await InsertSlot(Day(11).AddHours(1), "B");
        var a10 = await InsertSlot(Day(10), "A");
        var a11 = await InsertSlot(Day(11), "A");

        var booked = await _service.TryBook(DayProduct, DayRange(10, 12), "o1", "oi1");

        Assert.IsNotNull(booked);
        CollectionAssert.AreEquivalent(new[] { a10.Id, a11.Id }, booked.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task TryBook_DayRange_PublishesAnEventPerSlot()
    {
        await InsertSlot(Day(10), "A");
        await InsertSlot(Day(11), "A");

        await _service.TryBook(DayProduct, DayRange(10, 12), "o1", "oi1");

        _mediatorMock.Verify(x => x.Publish(It.Is<EntityUpdated<ProductReservation>>(e => e.Entity.OrderId == "o1"),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [TestMethod]
    public async Task CancelReservationsByOrderId_PublishesAnEventPerSlot()
    {
        await InsertSlot(Day(10), "A", "o1");
        await InsertSlot(Day(11), "A", "o1");
        await InsertSlot(Day(12), "A", "o2");

        await _service.CancelReservationsByOrderId("o1");

        Assert.AreEqual(0, _repository.Table.Count(x => x.OrderId == "o1"));
        Assert.AreEqual(1, _repository.Table.Count(x => x.OrderId == "o2"));
        _mediatorMock.Verify(x => x.Publish(It.Is<EntityUpdated<ProductReservation>>(e => e.Entity.OrderId == ""),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    private async Task InsertSlotsInEveryState()
    {
        await _repository.InsertAsync(new ProductReservation { Id = "free", ProductId = "1", Date = Day(10), Resource = "Tent 1" });
        await _repository.InsertAsync(new ProductReservation {
            Id = "expired", ProductId = "1", Date = Day(11), Resource = "Tent 2", HeldUntilUtc = DateTime.UtcNow.AddMinutes(-1)
        });
        await _repository.InsertAsync(new ProductReservation {
            Id = "held", ProductId = "1", Date = Day(12), Resource = "Tent 1", HeldUntilUtc = DateTime.UtcNow.AddMinutes(10)
        });
        await _repository.InsertAsync(new ProductReservation { Id = "booked", ProductId = "1", Date = Day(13), OrderId = "o1" });
        await _repository.InsertAsync(new ProductReservation { Id = "other", ProductId = "2", Date = Day(10) });
    }

    private async Task<string[]> SearchIds(ReservationState? state = null, string? resource = null,
        DateTime? from = null, DateTime? to = null)
    {
        var result = await _service.SearchProductReservations("1", from, to, state, resource);
        return result.Select(x => x.Id).ToArray();
    }

    [TestMethod]
    public async Task SearchProductReservations_ByState_KeepsTheSlotsInThatStateNow()
    {
        await InsertSlotsInEveryState();

        CollectionAssert.AreEqual(new[] { "free", "expired", "held", "booked" }, await SearchIds());
        //a hold that ended leaves the slot free
        CollectionAssert.AreEqual(new[] { "free", "expired" }, await SearchIds(ReservationState.Free));
        CollectionAssert.AreEqual(new[] { "held" }, await SearchIds(ReservationState.Held));
        CollectionAssert.AreEqual(new[] { "booked" }, await SearchIds(ReservationState.Booked));
    }

    [TestMethod]
    public async Task SearchProductReservations_ResourceAndRange_KeepOnlyThoseSlots()
    {
        await InsertSlotsInEveryState();

        CollectionAssert.AreEqual(new[] { "free", "held" }, await SearchIds(resource: "Tent 1"));
        CollectionAssert.AreEqual(new[] { "expired", "held" }, await SearchIds(from: Day(11), to: Day(13)));
    }

    [TestMethod]
    public async Task SearchProductReservations_LiteDb_BookedAndFree()
    {
        _repository = new LiteDBRepositoryMock<ProductReservation>();
        _service = new ProductReservationService(_repository, _mediatorMock.Object, new MongoResourceLockTest(),
            _shoppingCartSettings, _dateTimeServiceMock.Object, _settingServiceMock.Object);
        //LiteDB stores the empty OrderId as null; no holds, as the mock reads dates back in local time
        await _repository.InsertAsync(new ProductReservation { Id = "free", ProductId = "1", Date = Day(10), OrderId = "" });
        await _repository.InsertAsync(new ProductReservation { Id = "booked", ProductId = "1", Date = Day(11), OrderId = "o1" });
        await _repository.InsertAsync(new ProductReservation { Id = "other", ProductId = "2", Date = Day(10) });

        CollectionAssert.AreEqual(new[] { "free" }, await SearchIds(ReservationState.Free));
        CollectionAssert.AreEqual(new[] { "booked" }, await SearchIds(ReservationState.Booked));
        CollectionAssert.AreEqual(Array.Empty<string>(), await SearchIds(ReservationState.Held));
    }

    [TestMethod]
    public Task DeleteVacantReservations_DeletesOnlyTheProductsUnbookedSlots()
    {
        return DeletesOnlyTheProductsUnbookedSlots();
    }

    [TestMethod]
    public Task DeleteVacantReservations_LiteDb_DeletesOnlyTheProductsUnbookedSlots()
    {
        _repository = new LiteDBRepositoryMock<ProductReservation>();
        _service = new ProductReservationService(_repository, _mediatorMock.Object, new MongoResourceLockTest(),
            _shoppingCartSettings, _dateTimeServiceMock.Object, _settingServiceMock.Object);

        return DeletesOnlyTheProductsUnbookedSlots();
    }

    private async Task DeletesOnlyTheProductsUnbookedSlots()
    {
        await _repository.InsertAsync(new ProductReservation { Id = "free", ProductId = "1", Date = Day(10), OrderId = "" });
        await _repository.InsertAsync(new ProductReservation {
            Id = "held", ProductId = "1", Date = Day(11), OrderId = "", HeldByCustomerId = "c1"
        });
        await _repository.InsertAsync(new ProductReservation { Id = "booked", ProductId = "1", Date = Day(12), OrderId = "o1" });
        await _repository.InsertAsync(new ProductReservation { Id = "foreign", ProductId = "2", Date = Day(10), OrderId = "" });
        await _repository.InsertAsync(new ProductReservation { Id = "unselected", ProductId = "1", Date = Day(13), OrderId = "" });

        var deleted = await _service.DeleteVacantReservations("1", ["free", "held", "booked", "foreign", "missing"]);

        Assert.AreEqual(2, deleted);
        CollectionAssert.AreEquivalent(new[] { "booked", "foreign", "unselected" },
            _repository.Table.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public async Task DeleteVacantReservations_NoIds_DeletesNothing()
    {
        await _repository.InsertAsync(new ProductReservation { Id = "free", ProductId = "1", Date = Day(10), OrderId = "" });

        Assert.AreEqual(0, await _service.DeleteVacantReservations("1", []));
        Assert.AreEqual(1, _repository.Table.Count());
    }

    [TestMethod]
    public Task CancelReservationsByOrderItemId_FreesOnlyThatItemsSlots()
    {
        return FreesOnlyThatItemsSlots();
    }

    [TestMethod]
    public Task CancelReservationsByOrderItemId_LiteDb_FreesOnlyThatItemsSlots()
    {
        _repository = new LiteDBRepositoryMock<ProductReservation>();
        _service = new ProductReservationService(_repository, _mediatorMock.Object, new MongoResourceLockTest(),
            _shoppingCartSettings, _dateTimeServiceMock.Object, _settingServiceMock.Object);

        return FreesOnlyThatItemsSlots();
    }

    private async Task FreesOnlyThatItemsSlots()
    {
        await _repository.InsertAsync(new ProductReservation { Date = Day(10), OrderId = "o1", OrderItemId = "i1" });
        await _repository.InsertAsync(new ProductReservation { Date = Day(11), OrderId = "o1", OrderItemId = "i1" });
        await _repository.InsertAsync(new ProductReservation { Date = Day(12), OrderId = "o1", OrderItemId = "i2" });

        await _service.CancelReservationsByOrderItemId("i1");

        var slots = _repository.Table.OrderBy(x => x.Date).ToList();
        //LiteDB stores the empty OrderId as null
        Assert.IsTrue(slots.Take(2).All(x => string.IsNullOrEmpty(x.OrderId) && x.OrderItemId == null));
        //the other item of the order keeps its slot
        Assert.AreEqual("o1", slots[2].OrderId);
        Assert.AreEqual("i2", slots[2].OrderItemId);
    }

    [TestMethod]
    public async Task CancelReservationsByOrderItemId_EmptyId_FreesNothing()
    {
        //a slot booked before items were recorded on it has no OrderItemId
        await _repository.InsertAsync(new ProductReservation { Date = Day(10), OrderId = "o1" });

        await _service.CancelReservationsByOrderItemId("");

        Assert.AreEqual("o1", _repository.Table.Single().OrderId);
    }

    [TestMethod]
    public async Task TryBook_NothingToBook_ReturnsNull()
    {
        await InsertSlot(Day(10), "A");

        Assert.IsNull(await _service.TryBook(HourProduct, new ShoppingCartItem(), "o1", "oi1"));
        //an empty period covers no day
        Assert.IsNull(await _service.TryBook(DayProduct, DayRange(10, 10), "o1", "oi1"));
    }

    [TestMethod]
    public async Task TryBook_SlotHeldByAnotherItem_ReturnsNull()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        await Hold(new ShoppingCartItem { Id = "other" }, slot);

        var booked = await _service.TryBook(HourProduct, new ShoppingCartItem { ReservationId = slot.Id }, "o1", "oi1");

        Assert.IsNull(booked);
        Assert.AreEqual("", (await _repository.GetByIdAsync(slot.Id))!.OrderId);
    }

    [TestMethod]
    public async Task TryBook_ItsOwnHold_BooksItForTheOrderItemAndEndsTheHold()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        var item = new ShoppingCartItem { Id = "sci1", ReservationId = slot.Id };
        await Hold(item, slot);

        var booked = await _service.TryBook(HourProduct, item, "o1", "oi1");

        Assert.IsNotNull(booked);
        var stored = (await _repository.GetByIdAsync(slot.Id))!;
        Assert.AreEqual("o1", stored.OrderId);
        Assert.AreEqual("oi1", stored.OrderItemId);
        Assert.IsNull(stored.ShoppingCartItemId);
        Assert.IsNull(stored.HeldByCustomerId);
        Assert.IsNull(stored.HeldUntilUtc);
    }

    [TestMethod]
    public async Task TryBook_ExpiredHoldOfAnotherItem_BooksIt()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        await Hold(new ShoppingCartItem { Id = "other" }, DateTime.UtcNow.AddMinutes(-1), slot);

        var booked = await _service.TryBook(HourProduct, new ShoppingCartItem { ReservationId = slot.Id }, "o1", "oi1");

        Assert.IsNotNull(booked);
    }

    [TestMethod]
    public async Task CancelReservationsByOrderId_ClearsTheOrderItem()
    {
        var slot = await InsertSlot(Day(10), "A", "o1");
        slot.OrderItemId = "oi1";
        await _repository.UpdateAsync(slot);

        await _service.CancelReservationsByOrderId("o1");

        Assert.IsNull((await _repository.GetByIdAsync(slot.Id))!.OrderItemId);
    }

    // --- TryHold / ReleaseHolds -----------------------------------------------------------------------

    [TestMethod]
    public async Task TryHold_HourSlot_HoldsItForTheItemAndCustomer()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        var item = new ShoppingCartItem { Id = "sci1", ProductId = "p1", ReservationId = slot.Id };

        var held = await _service.TryHold(HourProduct, item, "c1");

        Assert.IsTrue(held);
        var stored = (await _repository.GetByIdAsync(slot.Id))!;
        Assert.AreEqual("sci1", stored.ShoppingCartItemId);
        Assert.AreEqual("c1", stored.HeldByCustomerId);
        var until = stored.HeldUntilUtc!.Value.ToUniversalTime();
        Assert.IsTrue(until > DateTime.UtcNow.AddMinutes(9) && until <= DateTime.UtcNow.AddMinutes(10));
    }

    [TestMethod]
    public async Task TryHold_SlotHeldByAnotherItem_RefusesAndKeepsThatHold()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        await Hold(new ShoppingCartItem { Id = "other" }, slot);

        var held = await _service.TryHold(HourProduct,
            new ShoppingCartItem { Id = "sci1", ProductId = "p1", ReservationId = slot.Id }, "c2");

        Assert.IsFalse(held);
        Assert.AreEqual("other", (await _repository.GetByIdAsync(slot.Id))!.ShoppingCartItemId);
    }

    [TestMethod]
    public async Task TryHold_SlotBooked_Refuses()
    {
        var slot = await InsertSlot(Day(10).AddHours(9), orderId: "o1");

        Assert.IsFalse(await _service.TryHold(HourProduct,
            new ShoppingCartItem { Id = "sci1", ProductId = "p1", ReservationId = slot.Id }, "c1"));
    }

    [TestMethod]
    public async Task TryHold_ExpiredHoldOfAnotherItem_TakesIt()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        await Hold(new ShoppingCartItem { Id = "other" }, DateTime.UtcNow.AddMinutes(-1), slot);

        var held = await _service.TryHold(HourProduct,
            new ShoppingCartItem { Id = "sci1", ProductId = "p1", ReservationId = slot.Id }, "c2");

        Assert.IsTrue(held);
        var stored = (await _repository.GetByIdAsync(slot.Id))!;
        Assert.AreEqual("sci1", stored.ShoppingCartItemId);
        Assert.AreEqual("c2", stored.HeldByCustomerId);
    }

    [TestMethod]
    public async Task TryHold_ItsOwnExpiredHold_Renews()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        var item = new ShoppingCartItem { Id = "sci1", ProductId = "p1", ReservationId = slot.Id };
        await Hold(item, DateTime.UtcNow.AddMinutes(-30), slot);

        Assert.IsTrue(await _service.TryHold(HourProduct, item, "c1"));
        Assert.IsTrue((await _repository.GetByIdAsync(slot.Id))!.HeldUntilUtc!.Value.ToUniversalTime() > DateTime.UtcNow);
    }

    [TestMethod]
    public async Task TryHold_NoHoldMinutes_LeavesTheSlotFreeForOthers()
    {
        _shoppingCartSettings.ReservationHoldMinutes = 0;
        var slot = await InsertSlot(Day(10).AddHours(9));

        Assert.IsTrue(await _service.TryHold(HourProduct,
            new ShoppingCartItem { Id = "sci1", ProductId = "p1", ReservationId = slot.Id }, "c1"));
        Assert.IsTrue(await _service.TryHold(HourProduct,
            new ShoppingCartItem { Id = "sci2", ProductId = "p1", ReservationId = slot.Id }, "c2"));
        //nothing is held, so nothing is written
        Assert.IsNull((await _repository.GetByIdAsync(slot.Id))!.ShoppingCartItemId);
    }

    [TestMethod]
    public async Task TryHold_NoHoldMinutes_StillRefusesATakenSlot()
    {
        _shoppingCartSettings.ReservationHoldMinutes = 0;
        var slot = await InsertSlot(Day(10).AddHours(9), orderId: "o1");

        Assert.IsFalse(await _service.TryHold(HourProduct,
            new ShoppingCartItem { Id = "sci1", ProductId = "p1", ReservationId = slot.Id }, "c1"));
    }

    [TestMethod]
    public async Task TryHold_FreshOwnHold_WritesNothing()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        var item = new ShoppingCartItem { Id = "sci1", ProductId = "p1", ReservationId = slot.Id };
        var heldUntil = DateTime.UtcNow.AddMinutes(9);
        await Hold(item, heldUntil, slot);

        Assert.IsTrue(await _service.TryHold(HourProduct, item, "c1"));

        //more than half of the 10 minutes left: kept as it is, no write and no event
        var stored = (await _repository.GetByIdAsync(slot.Id))!.HeldUntilUtc!.Value.ToUniversalTime();
        Assert.IsTrue(Math.Abs((stored - heldUntil).TotalSeconds) < 1);
        _mediatorMock.Verify(x => x.Publish(It.IsAny<EntityUpdated<ProductReservation>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task TryHold_RangeShortenedWithinAFreshHold_ReleasesTheDroppedDays()
    {
        var a10 = await InsertSlot(Day(10), "A");
        var a11 = await InsertSlot(Day(11), "A");
        var a12 = await InsertSlot(Day(12), "A");
        var item = DayRange(10, 13);
        await Hold(item, DateTime.UtcNow.AddMinutes(9), a10, a11, a12);

        item.RentalEndDateUtc = Day(12);
        Assert.IsTrue(await _service.TryHold(DayProduct, item, "c1"));

        Assert.IsNull((await _repository.GetByIdAsync(a12.Id))!.ShoppingCartItemId);
        Assert.AreEqual(item.Id, (await _repository.GetByIdAsync(a10.Id))!.ShoppingCartItemId);
        Assert.AreEqual(item.Id, (await _repository.GetByIdAsync(a11.Id))!.ShoppingCartItemId);
    }

    [TestMethod]
    public async Task TryHold_PublishesAnEventPerHeldAndReleasedSlot()
    {
        var a10 = await InsertSlot(Day(10), "A");
        var a11 = await InsertSlot(Day(11), "A");
        await InsertSlot(Day(12), "A");
        var item = DayRange(10, 12);
        await Hold(item, a10, a11);

        item.RentalStartDateUtc = Day(11);
        item.RentalEndDateUtc = Day(13);
        await _service.TryHold(DayProduct, item, "c1");

        _mediatorMock.Verify(x => x.Publish(It.Is<EntityUpdated<ProductReservation>>(e =>
            e.Entity.Id == a10.Id && e.Entity.ShoppingCartItemId == null), It.IsAny<CancellationToken>()), Times.Once);
        _mediatorMock.Verify(x => x.Publish(It.Is<EntityUpdated<ProductReservation>>(e =>
            e.Entity.ShoppingCartItemId == item.Id), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [TestMethod]
    public async Task MoveHolds_MovesTheItemsHoldsToTheNewItemAndCustomer()
    {
        var a10 = await InsertSlot(Day(10), "A");
        var takenSince = await InsertSlot(Day(11), "A");
        var guestItem = DayRange(10, 12);
        var heldUntil = DateTime.UtcNow.AddMinutes(5);
        await Hold(guestItem, heldUntil, a10);
        //another cart took the second slot after the guest's hold ran out
        await Hold(new ShoppingCartItem { Id = "other" }, takenSince);
        var accountItem = DayRange(10, 12);

        await _service.MoveHolds(guestItem, accountItem, "c9");

        var moved = (await _repository.GetByIdAsync(a10.Id))!;
        Assert.AreEqual(accountItem.Id, moved.ShoppingCartItemId);
        Assert.AreEqual("c9", moved.HeldByCustomerId);
        Assert.IsTrue(Math.Abs((moved.HeldUntilUtc!.Value.ToUniversalTime() - heldUntil).TotalSeconds) < 1);
        Assert.AreEqual("other", (await _repository.GetByIdAsync(takenSince.Id))!.ShoppingCartItemId);
        _mediatorMock.Verify(x => x.Publish(It.Is<EntityUpdated<ProductReservation>>(e =>
            e.Entity.Id == a10.Id && e.Entity.HeldByCustomerId == "c9"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task TryHold_DayRangeOfASecondItem_HoldsAnotherResource()
    {
        await InsertSlot(Day(10), "A");
        await InsertSlot(Day(11), "A");
        await InsertSlot(Day(10), "B");
        await InsertSlot(Day(11), "B");
        var first = DayRange(10, 12);
        var second = DayRange(10, 12);

        Assert.IsTrue(await _service.TryHold(DayProduct, first, "c1"));
        Assert.IsTrue(await _service.TryHold(DayProduct, second, "c1"));
        Assert.IsFalse(await _service.TryHold(DayProduct, DayRange(10, 12), "c1"));

        var resources = _repository.Table.Where(x => x.ShoppingCartItemId == second.Id).Select(x => x.Resource)
            .Distinct().ToList();
        Assert.AreEqual("B", resources.Single());
    }

    [TestMethod]
    public async Task TryHold_ItsHeldResource_KeepsIt()
    {
        await InsertSlot(Day(10), "A");
        await InsertSlot(Day(11), "A");
        var b10 = await InsertSlot(Day(10), "B");
        var b11 = await InsertSlot(Day(11), "B");
        var item = DayRange(10, 12);
        await Hold(item, b10, b11);

        Assert.IsTrue(await _service.TryHold(DayProduct, item, "c1"));

        CollectionAssert.AreEquivalent(new[] { b10.Id, b11.Id },
            _repository.Table.Where(x => x.ShoppingCartItemId == item.Id).Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task TryHold_NewRange_ReleasesTheSlotsOutsideIt()
    {
        var a10 = await InsertSlot(Day(10), "A");
        var a11 = await InsertSlot(Day(11), "A");
        var a12 = await InsertSlot(Day(12), "A");
        var item = DayRange(10, 12);
        await Hold(item, a10, a11);

        item.RentalStartDateUtc = Day(11);
        item.RentalEndDateUtc = Day(13);
        Assert.IsTrue(await _service.TryHold(DayProduct, item, "c1"));

        CollectionAssert.AreEquivalent(new[] { a11.Id, a12.Id },
            _repository.Table.Where(x => x.ShoppingCartItemId == item.Id).Select(x => x.Id).ToList());
        var released = (await _repository.GetByIdAsync(a10.Id))!;
        Assert.IsNull(released.HeldByCustomerId);
        Assert.IsNull(released.HeldUntilUtc);
    }

    [TestMethod]
    public async Task TryHold_NothingFree_KeepsTheOldHolds()
    {
        var a10 = await InsertSlot(Day(10).AddHours(9));
        var taken = await InsertSlot(Day(10).AddHours(10), orderId: "o1");
        var item = new ShoppingCartItem { Id = "sci1", ProductId = "p1", ReservationId = a10.Id };
        await Hold(item, a10);

        item.ReservationId = taken.Id;
        Assert.IsFalse(await _service.TryHold(HourProduct, item, "c1"));

        Assert.AreEqual("sci1", (await _repository.GetByIdAsync(a10.Id))!.ShoppingCartItemId);
    }

    [TestMethod]
    public async Task CanBook_ChecksWithoutHolding()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        var heldByOther = await InsertSlot(Day(10).AddHours(10));
        await Hold(new ShoppingCartItem { Id = "other" }, heldByOther);

        Assert.IsTrue(await _service.CanBook(HourProduct, new ShoppingCartItem { ReservationId = slot.Id }));
        Assert.IsFalse(await _service.CanBook(HourProduct, new ShoppingCartItem { ReservationId = heldByOther.Id }));
        Assert.IsNull((await _repository.GetByIdAsync(slot.Id))!.HeldUntilUtc);
    }

    [TestMethod]
    public async Task ReleaseHolds_ClearsOnlyTheVacantSlotsOfTheItem()
    {
        var mine = await InsertSlot(Day(10), "A");
        var booked = await InsertSlot(Day(11), "A", "o1");
        var others = await InsertSlot(Day(10), "B");
        var item = DayRange(10, 12);
        await Hold(item, mine, booked);
        await Hold(new ShoppingCartItem { Id = "other" }, others);

        await _service.ReleaseHolds(item);

        Assert.IsNull((await _repository.GetByIdAsync(mine.Id))!.ShoppingCartItemId);
        _mediatorMock.Verify(x => x.Publish(It.Is<EntityUpdated<ProductReservation>>(e => e.Entity.Id == mine.Id),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.AreEqual(item.Id, (await _repository.GetByIdAsync(booked.Id))!.ShoppingCartItemId);
        Assert.AreEqual("other", (await _repository.GetByIdAsync(others.Id))!.ShoppingCartItemId);
    }

    [TestMethod]
    public async Task GetHeldUntil_HeldItem_ReturnsTheEarliestEnd()
    {
        var a10 = await InsertSlot(Day(10), "A");
        var a11 = await InsertSlot(Day(11), "A");
        var item = DayRange(10, 12);
        var first = DateTime.UtcNow.AddMinutes(5);
        await Hold(item, first, a10);
        await Hold(item, first.AddMinutes(3), a11);

        var heldUntil = await _service.GetHeldUntil(item);

        //a stored date keeps milliseconds only
        Assert.IsLessThan(TimeSpan.FromMilliseconds(1), (heldUntil!.Value - first).Duration());
    }

    [TestMethod]
    public async Task GetHeldUntil_HoldEnded_ReturnsNull()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        var item = new ShoppingCartItem { ProductId = "p1", ReservationId = slot.Id };
        await Hold(item, DateTime.UtcNow.AddMinutes(-1), slot);

        Assert.IsNull(await _service.GetHeldUntil(item));
    }

    [TestMethod]
    public async Task GetHeldUntil_NoHoldOfTheItem_ReturnsNull()
    {
        var booked = await InsertSlot(Day(10), "A", "o1");
        var others = await InsertSlot(Day(11), "A");
        var item = DayRange(10, 12);
        await Hold(item, booked);
        await Hold(new ShoppingCartItem { Id = "other" }, others);

        Assert.IsNull(await _service.GetHeldUntil(item));
    }

    // --- GenerateCalendar ------------------------------------------------------------------------------

    //2030-01-07 is a Monday; unspecified kind, as the admin form posts the dates
    private static DateTime Monday(int addDays = 0) => new DateTime(2030, 1, 7).AddDays(addDays);

    private static ReservationCalendarPlan Plan(IntervalUnit unit, DateTime start, DateTime end,
        DayOfWeek[] weekDays, int interval = 1, string from = "08:00", string to = "08:00", int quantity = 1,
        string? resource = null, string? parameter = null) =>
        new(start, end, TimeSpan.Parse(from), TimeSpan.Parse(to), unit, interval, weekDays, quantity, resource,
            parameter, $"{interval} {unit}");

    [TestMethod]
    public async Task GenerateCalendar_Day_CreatesASlotPerSelectedDayForTheResource()
    {
        var plan = Plan(IntervalUnit.Day, Monday(), Monday(6), [DayOfWeek.Monday, DayOfWeek.Wednesday],
            quantity: 5, resource: "A", parameter: "ignored");

        var result = await _service.GenerateCalendar(DayProduct, plan);

        Assert.AreEqual(new ReservationCalendarResult(2, 0), result);
        var slots = _repository.Table.OrderBy(x => x.Date).ToList();
        CollectionAssert.AreEqual(new[] { Monday(), Monday(2) }, slots.Select(x => x.Date.ToUniversalTime()).ToArray());
        Assert.IsTrue(slots.All(x => x is { ProductId: "p1", Resource: "A", Parameter: "", OrderId: "", Duration: "1 Day" }));
        _mediatorMock.Verify(x => x.Publish(It.IsAny<EntityInserted<ProductReservation>>(),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [TestMethod]
    public async Task GenerateCalendar_Minutes_StartAtTheStartTimeAndEndAtTheEndTimeIncluded()
    {
        var plan = Plan(IntervalUnit.Minute, Monday(), Monday(), [DayOfWeek.Monday], 90, "08:00", "11:00",
            quantity: 2, resource: "ignored", parameter: "P");

        var result = await _service.GenerateCalendar(HourProduct, plan);

        Assert.AreEqual(new ReservationCalendarResult(6, 0), result);
        var times = _repository.Table.OrderBy(x => x.Date).ToList().Select(x => x.Date.ToUniversalTime().TimeOfDay);
        CollectionAssert.AreEqual(
            new[] { "08:00", "08:00", "09:30", "09:30", "11:00", "11:00" }.Select(TimeSpan.Parse).ToArray(),
            times.ToArray());
        Assert.IsTrue(_repository.Table.ToList().All(x => x is { Resource: "", Parameter: "P" }));
    }

    [TestMethod]
    public async Task GenerateCalendar_Hours_SkipTheDaysOfTheWeekNotSelected()
    {
        var plan = Plan(IntervalUnit.Hour, Monday(), Monday(6), [DayOfWeek.Sunday], 1, "08:00", "09:00");

        var result = await _service.GenerateCalendar(HourProduct, plan);

        Assert.AreEqual(new ReservationCalendarResult(2, 0), result);
        Assert.IsTrue(_repository.Table.ToList().All(x => x.Date.ToUniversalTime().Date == Monday(6)));
    }

    [TestMethod]
    public async Task GenerateCalendar_RunAgain_AddsOnlyTheMissingQuantity()
    {
        var plan = Plan(IntervalUnit.Hour, Monday(), Monday(), [DayOfWeek.Monday], 1, "08:00", "10:00",
            quantity: 2, parameter: "P");
        await _service.GenerateCalendar(HourProduct, plan);

        var again = await _service.GenerateCalendar(HourProduct, plan);
        var more = await _service.GenerateCalendar(HourProduct, plan with { Quantity = 3 });

        Assert.AreEqual(new ReservationCalendarResult(0, 6), again);
        Assert.AreEqual(new ReservationCalendarResult(3, 6), more);
        Assert.AreEqual(9, _repository.Table.Count());
    }

    [TestMethod]
    public async Task GenerateCalendar_RunAgain_ASlotOfAnotherParameterOrResourceIsNotADuplicate()
    {
        var hours = Plan(IntervalUnit.Hour, Monday(), Monday(), [DayOfWeek.Monday], parameter: "P");
        await _service.GenerateCalendar(HourProduct, hours);
        var days = Plan(IntervalUnit.Day, Monday(), Monday(1), [DayOfWeek.Monday, DayOfWeek.Tuesday], resource: "A");
        var dayProduct = new Product { Id = "p2", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day };
        await _service.GenerateCalendar(dayProduct, days with { EndDate = Monday() });

        var otherParameter = await _service.GenerateCalendar(HourProduct, hours with { Parameter = "Q" });
        var otherResource = await _service.GenerateCalendar(dayProduct, days with { Resource = "B" });
        var sameResource = await _service.GenerateCalendar(dayProduct, days);

        Assert.AreEqual(new ReservationCalendarResult(1, 0), otherParameter);
        Assert.AreEqual(new ReservationCalendarResult(2, 0), otherResource);
        Assert.AreEqual(new ReservationCalendarResult(1, 1), sameResource);
    }

    [TestMethod]
    public async Task GenerateCalendar_MoreSlotsThanTheLimit_CreatesNothing()
    {
        //a slot every minute of a day: 1440
        var plan = Plan(IntervalUnit.Minute, Monday(), Monday(), [DayOfWeek.Monday], 1, "00:00", "23:59");

        var result = await _service.GenerateCalendar(HourProduct, plan);

        Assert.IsTrue(result.LimitReached);
        Assert.AreEqual(0, result.Created);
        Assert.AreEqual(0, _repository.Table.Count());
    }

    // --- IntervalUnitChangeRefused ----------------------------------------------------------------------

    [TestMethod]
    public async Task IntervalUnitChangeRefused_SlotsByDays_RefusesHours()
    {
        await InsertSlot(Day(10), "A");

        Assert.IsTrue(await _service.IntervalUnitChangeRefused(DayProduct, IntervalUnit.Hour));
    }

    [TestMethod]
    public async Task IntervalUnitChangeRefused_SlotsByHours_RefusesDays()
    {
        await InsertSlot(Day(10).AddHours(9));

        Assert.IsTrue(await _service.IntervalUnitChangeRefused(HourProduct, IntervalUnit.Day));
    }

    [TestMethod]
    public async Task IntervalUnitChangeRefused_SlotsByHours_AcceptsMinutes()
    {
        await InsertSlot(Day(10).AddHours(9));

        Assert.IsFalse(await _service.IntervalUnitChangeRefused(HourProduct, IntervalUnit.Minute));
    }

    [TestMethod]
    public async Task IntervalUnitChangeRefused_NoSlotsOfTheProduct_AcceptsAnotherUnit()
    {
        await InsertSlot(Day(10), "A", productId: "other");

        Assert.IsFalse(await _service.IntervalUnitChangeRefused(DayProduct, IntervalUnit.Hour));
    }

    //FindGroupToBook groups by the stored resource: a slot without one must stay null, as slots generated before
    [TestMethod]
    public async Task GenerateCalendar_NoResourceOrParameter_StoresNullAsBefore()
    {
        await _service.GenerateCalendar(DayProduct, Plan(IntervalUnit.Day, Monday(), Monday(), [DayOfWeek.Monday]));
        var hourProduct = new Product { Id = "p2", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour };
        await _service.GenerateCalendar(hourProduct, Plan(IntervalUnit.Hour, Monday(), Monday(), [DayOfWeek.Monday]));

        var day = _repository.Table.Single(x => x.ProductId == "p1");
        var hour = _repository.Table.Single(x => x.ProductId == "p2");
        Assert.IsNull(day.Resource);
        Assert.AreEqual("", day.Parameter);
        Assert.AreEqual("", hour.Resource);
        Assert.IsNull(hour.Parameter);
    }

    [TestMethod]
    public async Task GenerateCalendar_TwiceAtOnce_CreatesThePlanOnce()
    {
        var plan = Plan(IntervalUnit.Hour, Monday(), Monday(6), [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday],
            1, "08:00", "17:00", quantity: 2, parameter: "P");

        var results = await Task.WhenAll(_service.GenerateCalendar(HourProduct, plan),
            _service.GenerateCalendar(HourProduct, plan));

        Assert.AreEqual(60, _repository.Table.Count());
        Assert.AreEqual(60, results.Sum(x => x.Created));
    }

    [TestMethod]
    public async Task GenerateCalendar_LastDayOfTheCalendar_DoesNotOverflow()
    {
        var last = DateTime.MaxValue.Date;

        var result = await _service.GenerateCalendar(DayProduct,
            Plan(IntervalUnit.Day, last, last, [last.DayOfWeek], resource: "A"));

        Assert.AreEqual(new ReservationCalendarResult(1, 0), result);
    }

    // --- store time zone -------------------------------------------------------------------------------

    private static readonly TimeZoneInfo Warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    [TestMethod]
    public async Task GenerateCalendar_Day_StoresTheStoreMidnightAsUtc()
    {
        _storeTimeZone = Warsaw;

        await _service.GenerateCalendar(DayProduct, Plan(IntervalUnit.Day, Monday(), Monday(), [DayOfWeek.Monday], resource: "A"));

        Assert.AreEqual(new DateTime(2030, 1, 6, 23, 0, 0, DateTimeKind.Utc), _repository.Table.Single().Date.ToUniversalTime());
    }

    [TestMethod]
    public async Task GenerateCalendar_Hours_StoreWallTimesAsUtc()
    {
        _storeTimeZone = Warsaw;

        await _service.GenerateCalendar(HourProduct, Plan(IntervalUnit.Hour, Monday(), Monday(), [DayOfWeek.Monday]));

        Assert.AreEqual(new DateTime(2030, 1, 7, 7, 0, 0, DateTimeKind.Utc), _repository.Table.Single().Date.ToUniversalTime());
    }

    [TestMethod]
    public async Task GenerateCalendar_HoursInTheSpringGap_AreSkipped()
    {
        _storeTimeZone = Warsaw;
        //clocks go from 02:00 to 03:00 on Sunday 2030-03-31 in Warsaw
        var sunday = new DateTime(2030, 3, 31);

        var result = await _service.GenerateCalendar(HourProduct,
            Plan(IntervalUnit.Minute, sunday, sunday, [DayOfWeek.Sunday], 30, "01:00", "04:00"));

        Assert.AreEqual(new ReservationCalendarResult(5, 0), result);
        var times = _repository.Table.OrderBy(x => x.Date).ToList().Select(x => x.Date.ToStoreTime(Warsaw).TimeOfDay);
        CollectionAssert.AreEqual(new[] { "01:00", "01:30", "03:00", "03:30", "04:00" }.Select(TimeSpan.Parse).ToArray(),
            times.ToArray());
    }

    [TestMethod]
    public async Task GenerateCalendar_RunAgain_InStoreZone_SkipsAll()
    {
        _storeTimeZone = Warsaw;
        var days = Plan(IntervalUnit.Day, Monday(), Monday(6), [DayOfWeek.Monday, DayOfWeek.Sunday], resource: "A");
        await _service.GenerateCalendar(DayProduct, days);

        var again = await _service.GenerateCalendar(DayProduct, days);

        Assert.AreEqual(new ReservationCalendarResult(0, 2), again);
    }

    [TestMethod]
    public async Task TryBook_DayRange_WarsawSlots_BooksTheStoreDays()
    {
        _storeTimeZone = Warsaw;
        var slots = new List<ProductReservation>();
        for (var day = 9; day <= 12; day++)
            slots.Add(await InsertSlot(new DateTime(2030, 1, day).StoreTimeToUtc(Warsaw), "A"));
        //the 10th to the 12th as the cart stores them: the store's midnights in UTC
        var item = new ShoppingCartItem {
            ProductId = "p1",
            RentalStartDateUtc = new DateTime(2030, 1, 9, 23, 0, 0, DateTimeKind.Utc),
            RentalEndDateUtc = new DateTime(2030, 1, 11, 23, 0, 0, DateTimeKind.Utc)
        };

        var booked = await _service.TryBook(DayProduct, item, "o1", "oi1");

        Assert.IsNotNull(booked);
        CollectionAssert.AreEquivalent(new[] { slots[1].Id, slots[2].Id }, booked.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task GenerateCalendar_HoursInTheSpringGap_AreSkippedWhateverTheKindOfThePlanDates()
    {
        _storeTimeZone = Warsaw;
        //a plan built in code may carry UTC dates: they are still the store's wall-clock dates
        var sunday = new DateTime(2030, 3, 31, 0, 0, 0, DateTimeKind.Utc);

        var result = await _service.GenerateCalendar(HourProduct,
            Plan(IntervalUnit.Minute, sunday, sunday, [DayOfWeek.Sunday], 30, "01:00", "04:00"));

        Assert.AreEqual(new ReservationCalendarResult(5, 0), result);
    }

    [TestMethod]
    public async Task GenerateCalendar_HoursOnTheAutumnChange_OneSlotPerWallTime()
    {
        _storeTimeZone = Warsaw;
        //clocks go back from 03:00 to 02:00 on Sunday 2030-10-27 in Warsaw: 02:00 and 02:30 happen twice
        var sunday = new DateTime(2030, 10, 27);

        var result = await _service.GenerateCalendar(HourProduct,
            Plan(IntervalUnit.Minute, sunday, sunday, [DayOfWeek.Sunday], 30, "01:00", "04:00"));

        Assert.AreEqual(new ReservationCalendarResult(7, 0), result);
        var times = _repository.Table.OrderBy(x => x.Date).ToList().Select(x => x.Date.ToStoreTime(Warsaw).TimeOfDay);
        CollectionAssert.AreEqual(
            new[] { "01:00", "01:30", "02:00", "02:30", "03:00", "03:30", "04:00" }.Select(TimeSpan.Parse).ToArray(),
            times.ToArray());
    }

    // --- time zone of a product -------------------------------------------------------------------------

    private void GivenStoreZones(string globalZoneId, params (string StoreId, string ZoneId)[] storeZones)
    {
        _settingServiceMock.Setup(x => x.LoadSetting<DateTimeSettings>(It.IsAny<string?>()))
            .ReturnsAsync((string? storeId) => new DateTimeSettings {
                DefaultStoreTimeZoneId = storeZones.Where(z => z.StoreId == storeId).Select(z => z.ZoneId)
                    .DefaultIfEmpty(globalZoneId).First()
            });
        _dateTimeServiceMock.Setup(x => x.FindTimeZoneById(It.IsAny<string>()))
            .Returns((string id) => TimeZoneInfo.FindSystemTimeZoneById(id));
    }

    [TestMethod]
    public async Task GetTimeZone_ProductOfOneStore_UsesThatStoresZone()
    {
        GivenStoreZones("UTC", ("s2", "Europe/Warsaw"));
        var product = new Product { LimitedToStores = true, Stores = ["s2"] };

        Assert.AreEqual(Warsaw.BaseUtcOffset, (await _service.GetTimeZone(product)).BaseUtcOffset);
    }

    [TestMethod]
    public async Task GetTimeZone_ProductOfSeveralStores_UsesTheZoneOfAllStores()
    {
        //each store sees the same days of a product it shares
        GivenStoreZones("UTC", ("s1", "Europe/Warsaw"), ("s2", "Europe/Warsaw"));
        var product = new Product { LimitedToStores = true, Stores = ["s1", "s2"] };

        Assert.AreEqual(TimeSpan.Zero, (await _service.GetTimeZone(product)).BaseUtcOffset);
    }

    [TestMethod]
    public async Task GetTimeZone_ProductOfEveryStore_UsesTheZoneOfAllStores()
    {
        GivenStoreZones("Europe/Warsaw", ("s1", "UTC"));

        Assert.AreEqual(Warsaw.BaseUtcOffset, (await _service.GetTimeZone(new Product())).BaseUtcOffset);
    }

    // --- Blocked by staff ------------------------------------------------------------------------------

    private async Task<ProductReservation> InsertBlockedSlot(DateTime date, string? resource = null,
        string? parameter = null, string id = "blocked")
    {
        var slot = new ProductReservation {
            Id = id, ProductId = "p1", Date = date, Resource = resource, Parameter = parameter, OrderId = "",
            IsBlocked = true, BlockedNote = "Repair"
        };
        await _repository.InsertAsync(slot);
        return slot;
    }

    [TestMethod]
    public async Task GetAvailability_HourProduct_SkipsBlockedSlots()
    {
        var day = Day(10);
        await _repository.InsertAsync(new ProductReservation
            { Id = "free", ProductId = "p1", Date = day.AddHours(10), OrderId = "" });
        await InsertBlockedSlot(day.AddHours(11));

        var dates = await _service.GetAvailability(HourProduct, new Customer { Id = "c1" }, day, day, null, null);

        CollectionAssert.AreEqual(new[] { "free" }, dates.SelectMany(x => x.Slots).Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public async Task GetAvailability_DayProduct_BlockedDayBreaksTheRun()
    {
        await InsertSlot(Day(10), "A");
        await InsertBlockedSlot(Day(11), "A");
        await InsertSlot(Day(12), "A");

        var dates = await _service.GetAvailability(DayProduct, new Customer { Id = "c1" }, Day(10), Day(12), null,
            null);

        CollectionAssert.AreEqual(new[] { "01-10>01-11", "01-12>01-13" }, LastEndDates(dates));
    }

    [TestMethod]
    public async Task GetFirstVacantDates_SkipsBlockedSlots()
    {
        await InsertBlockedSlot(Day(10));
        await InsertSlot(Day(11));

        var result = await _service.GetFirstVacantDates("p1", Day(1));

        CollectionAssert.AreEqual(new[] { new FirstVacantDate("", Day(11)) }, result.ToArray());
    }

    [TestMethod]
    public async Task TryHold_BlockedHourSlot_Refuses()
    {
        var slot = await InsertBlockedSlot(Day(10).AddHours(9));

        Assert.IsFalse(await _service.TryHold(HourProduct,
            new ShoppingCartItem { Id = "sci1", ProductId = "p1", ReservationId = slot.Id }, "c1"));
        Assert.IsNull((await _repository.GetByIdAsync(slot.Id))!.ShoppingCartItemId);
    }

    [TestMethod]
    public async Task TryBook_BlockedHourSlot_ReturnsNull()
    {
        var slot = await InsertBlockedSlot(Day(10).AddHours(9));

        Assert.IsNull(await _service.TryBook(HourProduct, new ShoppingCartItem { ReservationId = slot.Id }, "o1",
            "oi1"));
        Assert.AreEqual("", (await _repository.GetByIdAsync(slot.Id))!.OrderId);
    }

    [TestMethod]
    public async Task TryBook_DayRangeWithABlockedDay_BooksAnotherResource()
    {
        await InsertSlot(Day(10), "A");
        await InsertBlockedSlot(Day(11), "A");
        var b10 = await InsertSlot(Day(10), "B");
        var b11 = await InsertSlot(Day(11), "B");

        var booked = await _service.TryBook(DayProduct, DayRange(10, 12), "o1", "oi1");

        Assert.IsNotNull(booked);
        CollectionAssert.AreEquivalent(new[] { b10.Id, b11.Id }, booked.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task SearchProductReservations_ByState_Blocked()
    {
        await InsertSlotsInEveryState();
        await _repository.InsertAsync(new ProductReservation
            { Id = "blocked", ProductId = "1", Date = Day(14), IsBlocked = true, BlockedNote = "Repair" });

        CollectionAssert.AreEqual(new[] { "free", "expired" }, await SearchIds(ReservationState.Free));
        CollectionAssert.AreEqual(new[] { "blocked" }, await SearchIds(ReservationState.Blocked));
        CollectionAssert.AreEqual(new[] { "booked" }, await SearchIds(ReservationState.Booked));
    }

    [TestMethod]
    public async Task BlockReservations_FreeAndHeld_BlocksAndEndsTheHold()
    {
        var free = await InsertSlot(Day(10));
        var held = await InsertSlot(Day(11));
        await Hold(new ShoppingCartItem { Id = "sci1" }, held);

        var blocked = await _service.BlockReservations("p1", [free.Id, held.Id], "Repair");

        Assert.AreEqual(2, blocked);
        foreach (var slot in _repository.Table.ToList())
        {
            Assert.IsTrue(slot.IsBlocked);
            Assert.AreEqual("Repair", slot.BlockedNote);
            Assert.IsNull(slot.ShoppingCartItemId);
            Assert.IsNull(slot.HeldByCustomerId);
            Assert.IsNull(slot.HeldUntilUtc);
        }
    }

    [TestMethod]
    public async Task BlockReservations_BookedMeanwhile_StaysBooked()
    {
        var booked = await InsertSlot(Day(10), orderId: "o1");

        Assert.AreEqual(0, await _service.BlockReservations("p1", [booked.Id], "Repair"));
        var stored = (await _repository.GetByIdAsync(booked.Id))!;
        Assert.IsFalse(stored.IsBlocked);
        Assert.IsNull(stored.BlockedNote);
        Assert.AreEqual("o1", stored.OrderId);
    }

    [TestMethod]
    public async Task BlockReservations_SlotOfAnotherProduct_Untouched()
    {
        var foreign = await InsertSlot(Day(10), productId: "p2");

        Assert.AreEqual(0, await _service.BlockReservations("p1", [foreign.Id], "Repair"));
        Assert.IsNull((await _repository.GetByIdAsync(foreign.Id))!.BlockedNote);
    }

    [TestMethod]
    public async Task BlockReservations_AlreadyBlocked_ReplacesTheNote()
    {
        var slot = await InsertBlockedSlot(Day(10));

        Assert.AreEqual(1, await _service.BlockReservations("p1", [slot.Id], "Phone booking"));
        Assert.AreEqual("Phone booking", (await _repository.GetByIdAsync(slot.Id))!.BlockedNote);
    }

    [TestMethod]
    public async Task BlockReservations_PublishesAnEventPerSlot()
    {
        var a = await InsertSlot(Day(10));
        var b = await InsertSlot(Day(11));

        await _service.BlockReservations("p1", [a.Id, b.Id], "Repair");

        _mediatorMock.Verify(x => x.Publish(It.Is<EntityUpdated<ProductReservation>>(e =>
            e.Entity.BlockedNote == "Repair"), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [TestMethod]
    public async Task BlockReservations_OneDayOfAHeldRange_EndsTheHoldOnTheOtherDays()
    {
        var a10 = await InsertSlot(Day(10), "A");
        var a11 = await InsertSlot(Day(11), "A");
        var a12 = await InsertSlot(Day(12), "A");
        var b10 = await InsertSlot(Day(10), "B");
        var item = DayRange(10, 13);
        await Hold(item, a10, a11, a12);
        await Hold(new ShoppingCartItem { Id = "other" }, b10);

        Assert.AreEqual(1, await _service.BlockReservations("p1", [a11.Id], "Repair"));

        foreach (var id in new[] { a10.Id, a12.Id })
        {
            var stored = (await _repository.GetByIdAsync(id))!;
            Assert.IsNull(stored.ShoppingCartItemId);
            Assert.IsNull(stored.HeldUntilUtc);
            Assert.IsNull(stored.BlockedNote);
        }
        Assert.AreEqual("other", (await _repository.GetByIdAsync(b10.Id))!.ShoppingCartItemId);
        Assert.IsNull(await _service.GetHeldUntil(item));
        _mediatorMock.Verify(x => x.Publish(It.Is<EntityUpdated<ProductReservation>>(e =>
            e.Entity.Id == a10.Id && e.Entity.ShoppingCartItemId == null), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task BlockReservations_StoresTheNoteTrimmed()
    {
        var slot = await InsertSlot(Day(10));

        await _service.BlockReservations("p1", [slot.Id], "  Repair ");

        Assert.AreEqual("Repair", (await _repository.GetByIdAsync(slot.Id))!.BlockedNote);
    }

    [TestMethod]
    public async Task BlockReservations_NoteTooLong_ThrowsAndBlocksNothing()
    {
        var slot = await InsertSlot(Day(10));

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => _service.BlockReservations("p1", [slot.Id],
            new string('x', ProductReservationExtensions.MaxBlockedNoteLength + 1)));
        Assert.IsNull((await _repository.GetByIdAsync(slot.Id))!.BlockedNote);
    }

    [TestMethod]
    public async Task UnblockReservations_ClearsTheNoteOfTheProductsSlotsOnly()
    {
        var blocked = await InsertBlockedSlot(Day(10));
        var free = await InsertSlot(Day(11));
        var foreign = new ProductReservation
            { Id = "foreign", ProductId = "p2", Date = Day(10), OrderId = "", IsBlocked = true, BlockedNote = "Repair" };
        await _repository.InsertAsync(foreign);

        var unblocked = await _service.UnblockReservations("p1", [blocked.Id, free.Id, foreign.Id]);

        Assert.AreEqual(1, unblocked);
        var stored = (await _repository.GetByIdAsync(blocked.Id))!;
        Assert.IsFalse(stored.IsBlocked);
        Assert.IsNull(stored.BlockedNote);
        Assert.IsTrue((await _repository.GetByIdAsync(foreign.Id))!.IsBlocked);
        _mediatorMock.Verify(x => x.Publish(It.Is<EntityUpdated<ProductReservation>>(e =>
            e.Entity.Id == blocked.Id && !e.Entity.IsBlocked && e.Entity.BlockedNote == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task BlockAndUnblock_LiteDb()
    {
        _repository = new LiteDBRepositoryMock<ProductReservation>();
        _service = new ProductReservationService(_repository, _mediatorMock.Object, new MongoResourceLockTest(),
            _shoppingCartSettings, _dateTimeServiceMock.Object, _settingServiceMock.Object);
        //LiteDB stores the empty OrderId as null
        await _repository.InsertAsync(new ProductReservation { Id = "free", ProductId = "p1", Date = Day(10), OrderId = "" });
        await _repository.InsertAsync(new ProductReservation { Id = "booked", ProductId = "p1", Date = Day(11), OrderId = "o1" });

        Assert.AreEqual(1, await _service.BlockReservations("p1", ["free", "booked"], "Repair"));
        Assert.IsTrue((await _repository.GetByIdAsync("free"))!.IsBlocked);
        Assert.IsFalse((await _repository.GetByIdAsync("booked"))!.IsBlocked);
        CollectionAssert.AreEqual(new[] { "free" }, await IdsInState(ReservationState.Blocked));
        Assert.IsEmpty(await IdsInState(ReservationState.Free));

        Assert.AreEqual(1, await _service.UnblockReservations("p1", ["free", "booked"]));
        Assert.IsFalse((await _repository.GetByIdAsync("free"))!.IsBlocked);
        CollectionAssert.AreEqual(new[] { "free" }, await IdsInState(ReservationState.Free));
    }

    [TestMethod]
    public async Task ClearCalendar_DeletesFreeAndHeld_KeepsBookedBlockedAndOtherProducts()
    {
        var free = await InsertSlot(Day(10));
        var held = await InsertSlot(Day(11));
        await Hold(new ShoppingCartItem { Id = "sci1" }, held);
        var booked = await InsertSlot(Day(12), orderId: "o1");
        var blocked = await InsertBlockedSlot(Day(13));
        var foreign = await InsertSlot(Day(10), productId: "p2");

        var cleared = await _service.ClearCalendar("p1");

        Assert.AreEqual(new ReservationCalendarCleared(2, 1), cleared);
        CollectionAssert.AreEquivalent(new[] { booked.Id, blocked.Id, foreign.Id },
            _repository.Table.Select(x => x.Id).ToList());
        Assert.IsNull(await _repository.GetByIdAsync(free.Id));
    }

    [TestMethod]
    public async Task ClearCalendar_LiteDb()
    {
        _repository = new LiteDBRepositoryMock<ProductReservation>();
        _service = new ProductReservationService(_repository, _mediatorMock.Object, new MongoResourceLockTest(),
            _shoppingCartSettings, _dateTimeServiceMock.Object, _settingServiceMock.Object);
        //LiteDB stores the empty OrderId as null
        await _repository.InsertAsync(new ProductReservation { Id = "free", ProductId = "p1", Date = Day(10), OrderId = "" });
        await _repository.InsertAsync(new ProductReservation { Id = "booked", ProductId = "p1", Date = Day(11), OrderId = "o1" });
        await _repository.InsertAsync(new ProductReservation
            { Id = "blocked", ProductId = "p1", Date = Day(12), OrderId = "", IsBlocked = true, BlockedNote = "Repair" });

        Assert.AreEqual(new ReservationCalendarCleared(1, 1), await _service.ClearCalendar("p1"));
        CollectionAssert.AreEquivalent(new[] { "booked", "blocked" }, _repository.Table.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task SlotStoredBeforeIsBlocked_IsFree()
    {
        await InsertSlot(Day(10));
        var collection = ((MongoRepository<ProductReservation>)_repository).Collection;
        var raw = collection.Database.GetCollection<MongoDB.Bson.BsonDocument>(
            collection.CollectionNamespace.CollectionName);
        var result = await raw.UpdateManyAsync(MongoDB.Driver.FilterDefinition<MongoDB.Bson.BsonDocument>.Empty,
            MongoDB.Driver.Builders<MongoDB.Bson.BsonDocument>.Update.Unset(nameof(ProductReservation.IsBlocked)));
        Assert.AreEqual(1, result.ModifiedCount);

        Assert.HasCount(1, await IdsInState(ReservationState.Free));
        Assert.IsEmpty(await IdsInState(ReservationState.Blocked));
    }

    [TestMethod]
    public async Task SlotStoredBeforeIsBlocked_IsFree_LiteDb()
    {
        var repository = new LiteDbRepositoryOfOldSlots();
        _repository = repository;
        _service = new ProductReservationService(_repository, _mediatorMock.Object, new MongoResourceLockTest(),
            _shoppingCartSettings, _dateTimeServiceMock.Object, _settingServiceMock.Object);
        await _repository.InsertAsync(new ProductReservation { Id = "old", ProductId = "p1", Date = Day(10), OrderId = "" });
        repository.RemoveIsBlocked();

        CollectionAssert.AreEqual(new[] { "old" }, await IdsInState(ReservationState.Free));
        Assert.IsEmpty(await IdsInState(ReservationState.Blocked));
    }

    private async Task<List<string>> IdsInState(ReservationState state)
    {
        return (await _service.SearchProductReservations("p1", state: state)).Select(x => x.Id).ToList();
    }

    //a slot stored before IsBlocked was added has no such field
    private sealed class LiteDbRepositoryOfOldSlots : LiteDBRepositoryMock<ProductReservation>
    {
        public void RemoveIsBlocked()
        {
            var raw = Database.GetCollection(nameof(ProductReservation));
            foreach (var doc in raw.FindAll().ToList())
            {
                doc.Remove(nameof(ProductReservation.IsBlocked));
                raw.Update(doc);
            }
        }
    }

    [TestMethod]
    public async Task DeleteVacantReservations_DeletesBlockedSlots()
    {
        var slot = await InsertBlockedSlot(Day(10));

        Assert.AreEqual(1, await _service.DeleteVacantReservations("p1", [slot.Id]));
        Assert.AreEqual(0, _repository.Table.Count());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Gone/Zone")]
    public async Task GetTimeZone_NoZoneOrUnknownZone_UsesTheServerZone(string zoneId)
    {
        //as DateTimeService.CurrentTimeZone does
        GivenStoreZones(zoneId);
        _dateTimeServiceMock.Setup(x => x.FindTimeZoneById("Gone/Zone")).Throws<TimeZoneNotFoundException>();

        Assert.AreEqual(TimeZoneInfo.Local, await _service.GetTimeZone(new Product()));
    }
}
