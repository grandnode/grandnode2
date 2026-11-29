using Grand.Business.Catalog.Services.Products;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Catalog;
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
    private IRepository<CustomerReservationsHelper> _repositoryCustomerReservationsHelper;

    private ProductReservationService _service;

    public ProductReservationServiceTests()
    {
        _repository = new MongoDBRepositoryTest<ProductReservation>();
        _repositoryCustomerReservationsHelper = new MongoDBRepositoryTest<CustomerReservationsHelper>();
        _mediatorMock = new Mock<IMediator>();

        _service = new ProductReservationService(_repository, _repositoryCustomerReservationsHelper,
            _mediatorMock.Object, new MongoResourceLockTest());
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
    public async Task GetFirstVacantDates_SkipsExcludedSlots()
    {
        var from = new DateTime(2030, 3, 10, 0, 0, 0, DateTimeKind.Utc);
        await _repository.InsertAsync(new ProductReservation { Id = "inCart", ProductId = "1", Date = from, Parameter = "Room A" });
        await _repository.InsertAsync(new ProductReservation { Id = "next", ProductId = "1", Date = from.AddDays(1), Parameter = "Room A" });
        await _repository.InsertAsync(new ProductReservation { Id = "onlyB", ProductId = "1", Date = from, Parameter = "Room B" });

        var result = await _service.GetFirstVacantDates("1", from, ["inCart", "onlyB"]);

        CollectionAssert.AreEqual(new[] { new FirstVacantDate("Room A", from.AddDays(1)) }, result.ToArray());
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
    public async Task InsertCustomerReservationsHelperTest()
    {
        //Arrange
        var p = new CustomerReservationsHelper();
        //Act
        await _service.InsertCustomerReservationsHelper(p);
        //Assert
        Assert.AreEqual(1, _repositoryCustomerReservationsHelper.Table.Count());
    }

    [TestMethod]
    public async Task DeleteCustomerReservationsHelperTest()
    {
        //Arrange
        var p = new CustomerReservationsHelper();
        await _repositoryCustomerReservationsHelper.InsertAsync(p);
        //Act
        await _service.DeleteCustomerReservationsHelper(p);
        //Assert
        Assert.AreEqual(0, _repository.Table.Count());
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

    [TestMethod]
    public async Task GetCustomerReservationsHelperByIdTest()
    {
        //Arrange
        var p = new CustomerReservationsHelper { CustomerId = "1" };
        await _repositoryCustomerReservationsHelper.InsertAsync(p);
        //Act
        var result = await _service.GetCustomerReservationsHelperById(p.Id);
        //Assert
        Assert.IsNotNull(result);
        Assert.AreEqual("1", result.CustomerId);
    }

    [TestMethod]
    public async Task GetCustomerReservationsHelpersTest()
    {
        //Arrange
        await _repositoryCustomerReservationsHelper.InsertAsync(new CustomerReservationsHelper { CustomerId = "1" });
        await _repositoryCustomerReservationsHelper.InsertAsync(new CustomerReservationsHelper { CustomerId = "1" });
        await _repositoryCustomerReservationsHelper.InsertAsync(new CustomerReservationsHelper { CustomerId = "2" });
        //Act
        var result = await _service.GetCustomerReservationsHelpers("1");
        //Assert
        Assert.IsNotNull(result);
        Assert.HasCount(2, result);
    }

    [TestMethod]
    public async Task GetCustomerReservationsHelperBySciIdTest()
    {
        //Arrange
        await _repositoryCustomerReservationsHelper.InsertAsync(new CustomerReservationsHelper
            { ShoppingCartItemId = "1" });
        await _repositoryCustomerReservationsHelper.InsertAsync(new CustomerReservationsHelper
            { ShoppingCartItemId = "1" });
        await _repositoryCustomerReservationsHelper.InsertAsync(new CustomerReservationsHelper { CustomerId = "2" });
        //Act
        var result = await _service.GetCustomerReservationsHelperBySciId("1");
        //Assert
        Assert.IsNotNull(result);
        Assert.HasCount(2, result);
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

        var booked = await _service.TryBook(HourProduct, new ShoppingCartItem { ReservationId = slot.Id }, "o1");

        Assert.IsNotNull(booked);
        Assert.AreEqual(slot.Id, booked.Single().Id);
        Assert.AreEqual("o1", (await _repository.GetByIdAsync(slot.Id))!.OrderId);
    }

    [TestMethod]
    public async Task TryBook_SlotTaken_ReturnsNull()
    {
        var slot = await InsertSlot(Day(10).AddHours(9), orderId: "other");

        var booked = await _service.TryBook(HourProduct, new ShoppingCartItem { ReservationId = slot.Id }, "o1");

        Assert.IsNull(booked);
        Assert.AreEqual("other", (await _repository.GetByIdAsync(slot.Id))!.OrderId);
    }

    [TestMethod]
    public async Task TryBook_SlotOfAnotherProduct_ReturnsNull()
    {
        var slot = await InsertSlot(Day(10).AddHours(9), productId: "p2");

        var booked = await _service.TryBook(HourProduct, new ShoppingCartItem { ReservationId = slot.Id }, "o1");

        Assert.IsNull(booked);
        Assert.AreEqual("", (await _repository.GetByIdAsync(slot.Id))!.OrderId);
    }

    [TestMethod]
    public async Task TryBook_SameSlotTwice_SecondReturnsNull()
    {
        var slot = await InsertSlot(Day(10).AddHours(9));
        var item = new ShoppingCartItem { ReservationId = slot.Id };

        await _service.TryBook(HourProduct, item, "o1");
        var second = await _service.TryBook(HourProduct, item, "o1");

        Assert.IsNull(second);
    }

    [TestMethod]
    public async Task TryBook_DayRange_BooksOneResource()
    {
        var a10 = await InsertSlot(Day(10), "A");
        var a11 = await InsertSlot(Day(11), "A");
        var a12 = await InsertSlot(Day(12), "A");
        var b10 = await InsertSlot(Day(10), "B");

        var booked = await _service.TryBook(DayProduct, DayRange(10, 12), "o1");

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

        var booked = await _service.TryBook(DayProduct, DayRange(10, 12), "o1");

        Assert.IsNotNull(booked);
        CollectionAssert.AreEquivalent(new[] { b10.Id, b11.Id }, booked.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task TryBook_DayRangeOverlappingSecondLine_TakesAnotherResourceThenRefuses()
    {
        await InsertSlot(Day(10), "A");
        await InsertSlot(Day(10), "B");

        var first = await _service.TryBook(DayProduct, DayRange(10, 11), "o1");
        var second = await _service.TryBook(DayProduct, DayRange(10, 11), "o1");
        var third = await _service.TryBook(DayProduct, DayRange(10, 11), "o1");

        Assert.AreNotEqual(first!.Single().Resource, second!.Single().Resource);
        Assert.IsNull(third);
    }

    [TestMethod]
    public async Task TryBook_DayRangeNoResourceFree_ReturnsNull()
    {
        await InsertSlot(Day(10), "A");
        await InsertSlot(Day(11), "A", "other");

        var booked = await _service.TryBook(DayProduct, DayRange(10, 12), "o1");

        Assert.IsNull(booked);
        Assert.AreEqual(0, _repository.Table.Count(x => x.OrderId == "o1"));
    }

    private async Task Hold(ShoppingCartItem item, params ProductReservation[] slots)
    {
        foreach (var slot in slots)
            await _repositoryCustomerReservationsHelper.InsertAsync(new CustomerReservationsHelper
                { CustomerId = "c1", ShoppingCartItemId = item.Id, ReservationId = slot.Id });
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

        var booked = await _service.TryBook(DayProduct, item, "o1");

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

        var booked = await _service.TryBook(DayProduct, item, "o1");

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

        var booked = await _service.TryBook(DayProduct, DayRange(10, 12), "o1");

        Assert.IsNotNull(booked);
        CollectionAssert.AreEquivalent(new[] { a10.Id, a11.Id }, booked.Select(x => x.Id).ToList());
    }

    [TestMethod]
    public async Task TryBook_DayRange_PublishesAnEventPerSlot()
    {
        await InsertSlot(Day(10), "A");
        await InsertSlot(Day(11), "A");

        await _service.TryBook(DayProduct, DayRange(10, 12), "o1");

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

    [TestMethod]
    public async Task TryBook_NothingToBook_ReturnsNull()
    {
        await InsertSlot(Day(10), "A");

        Assert.IsNull(await _service.TryBook(HourProduct, new ShoppingCartItem(), "o1"));
        //an empty period covers no day
        Assert.IsNull(await _service.TryBook(DayProduct, DayRange(10, 10), "o1"));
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
        CollectionAssert.AreEqual(new[] { Monday(), Monday(2) }, slots.Select(x => x.Date.ToLocalTime()).ToArray());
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
        var times = _repository.Table.OrderBy(x => x.Date).ToList().Select(x => x.Date.ToLocalTime().TimeOfDay);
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
        Assert.IsTrue(_repository.Table.ToList().All(x => x.Date.ToLocalTime().Date == Monday(6)));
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

    [TestMethod]
    public async Task GenerateCalendar_SlotsByDays_RejectsAPlanByHours()
    {
        await _service.GenerateCalendar(DayProduct, Plan(IntervalUnit.Day, Monday(), Monday(), [DayOfWeek.Monday], resource: "A"));

        var result = await _service.GenerateCalendar(DayProduct,
            Plan(IntervalUnit.Hour, Monday(1), Monday(1), [DayOfWeek.Tuesday]));

        Assert.IsTrue(result.IntervalUnitChanged);
        Assert.AreEqual(1, _repository.Table.Count());
    }

    [TestMethod]
    public async Task GenerateCalendar_SlotsByHours_RejectsAPlanByDays()
    {
        await _service.GenerateCalendar(HourProduct, Plan(IntervalUnit.Hour, Monday(), Monday(), [DayOfWeek.Monday]));

        var result = await _service.GenerateCalendar(HourProduct,
            Plan(IntervalUnit.Day, Monday(1), Monday(1), [DayOfWeek.Tuesday], resource: "A"));

        Assert.IsTrue(result.IntervalUnitChanged);
        Assert.AreEqual(1, _repository.Table.Count());
    }

    [TestMethod]
    public async Task GenerateCalendar_NoSlotsYet_AcceptsAnotherUnit()
    {
        var result = await _service.GenerateCalendar(DayProduct,
            Plan(IntervalUnit.Hour, Monday(), Monday(), [DayOfWeek.Monday]));

        Assert.AreEqual(new ReservationCalendarResult(1, 0), result);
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
}
