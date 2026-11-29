using Grand.Business.Catalog.Services.Products;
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
        var result = await _service.GetProductReservationsByProductId("1", null, null);

        Assert.HasCount(2, result);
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
}
