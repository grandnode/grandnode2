using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class AddCustomerReservationCommandHandlerTests
{
    private AddCustomerReservationCommandHandler _handler;
    private Mock<IProductReservationService> _productReservationServiceMock;

    public AddCustomerReservationCommandHandlerTests()
    {
        _productReservationServiceMock = new Mock<IProductReservationService>();
        _productReservationServiceMock.Setup(c => c.GetCustomerReservationsHelperBySciId(It.IsAny<string>()))
            .ReturnsAsync(new List<CustomerReservationsHelper>());
        _handler = new AddCustomerReservationCommandHandler(_productReservationServiceMock.Object);
    }

    [TestMethod]
    public async Task HandleTest()
    {
        //Arrange
        var command = new AddCustomerReservationCommand {
            Customer = new Customer(),
            RentalStartDate = DateTime.UtcNow.AddDays(1).Date,
            RentalEndDate = DateTime.UtcNow.AddDays(2).Date,
            Product = new Product {
                IncBothDate = true,
                IntervalUnitId = IntervalUnit.Day
            },
            ShoppingCartItem = new ShoppingCartItem()
        };

        _productReservationServiceMock
            .Setup(c => c.GetProductReservationsByProductId(It.IsAny<string>(), true, It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), 0, int.MaxValue)).Returns(
                () => Task.FromResult((IPagedList<ProductReservation>)
                    new PagedList<ProductReservation> {
                        new() { Date = DateTime.UtcNow.AddDays(4).Date, Resource = "" },
                        new() { Date = DateTime.UtcNow.AddDays(3).Date, Resource = "" },
                        new() { Date = DateTime.UtcNow.AddDays(2).Date, Resource = "" },
                        new() { Date = DateTime.UtcNow.AddDays(1).Date, Resource = "" },
                        new() { Date = DateTime.UtcNow.Date, Resource = "" }
                    }
                ));

        _productReservationServiceMock.Setup(c => c.GetCustomerReservationsHelpers(It.IsAny<string>()))
            .ReturnsAsync(new List<CustomerReservationsHelper>());
        //Act
        var result = await _handler.Handle(command, CancellationToken.None);

        //Assert
        _productReservationServiceMock.Verify(c =>
            c.InsertCustomerReservationsHelper(It.IsAny<CustomerReservationsHelper>()));
    }

    [TestMethod]
    public async Task Handle_EditedItem_ReplacesItsHeldSlot()
    {
        //Arrange
        var shoppingCartItem = new ShoppingCartItem { Id = "sci1" };
        var command = new AddCustomerReservationCommand {
            Customer = new Customer { Id = "c1" },
            Product = new Product { IntervalUnitId = IntervalUnit.Hour },
            ShoppingCartItem = shoppingCartItem,
            ReservationId = "advanced"
        };
        var oldHold = new CustomerReservationsHelper
            { CustomerId = "c1", ReservationId = "beginner", ShoppingCartItemId = "sci1" };
        var calls = new List<string>();
        _productReservationServiceMock.Setup(c => c.GetCustomerReservationsHelperBySciId("sci1"))
            .ReturnsAsync(new List<CustomerReservationsHelper> { oldHold });
        _productReservationServiceMock.Setup(c => c.DeleteCustomerReservationsHelper(oldHold))
            .Callback(() => calls.Add("delete")).Returns(Task.CompletedTask);
        _productReservationServiceMock.Setup(c => c.InsertCustomerReservationsHelper(
                It.Is<CustomerReservationsHelper>(h => h.ReservationId == "advanced" && h.ShoppingCartItemId == "sci1")))
            .Callback(() => calls.Add("insert")).Returns(Task.CompletedTask);

        //Act
        await _handler.Handle(command, CancellationToken.None);

        //Assert
        CollectionAssert.AreEqual(new[] { "delete", "insert" }, calls);
    }

    private static AddCustomerReservationCommand DayCommand(DateTime start, DateTime end)
    {
        return new AddCustomerReservationCommand {
            Customer = new Customer { Id = "c1" },
            RentalStartDate = start,
            RentalEndDate = end,
            Product = new Product { Id = "p1", IntervalUnitId = IntervalUnit.Day },
            ShoppingCartItem = new ShoppingCartItem { Id = "sci1" }
        };
    }

    [TestMethod]
    public async Task Handle_NoFreeResourceForTheNewDates_KeepsTheOldHolds()
    {
        //Arrange
        var day = DateTime.UtcNow.AddDays(10).Date;
        _productReservationServiceMock
            .Setup(c => c.GetProductReservationsByProductId("p1", true, day.AddDays(-1), day.AddDays(4), 0, int.MaxValue))
            .ReturnsAsync(new PagedList<ProductReservation> { new() { Id = "s1", Date = day, Resource = "Tent 1" } });
        var oldHold = new CustomerReservationsHelper { CustomerId = "c1", ReservationId = "s0", ShoppingCartItemId = "sci1" };
        _productReservationServiceMock.Setup(c => c.GetCustomerReservationsHelpers("c1"))
            .ReturnsAsync(new List<CustomerReservationsHelper> { oldHold });
        _productReservationServiceMock.Setup(c => c.GetCustomerReservationsHelperBySciId("sci1"))
            .ReturnsAsync(new List<CustomerReservationsHelper> { oldHold });

        //Act - two nights asked, one free
        var result = await _handler.Handle(DayCommand(day, day.AddDays(2)), CancellationToken.None);

        //Assert
        Assert.IsFalse(result);
        _productReservationServiceMock.Verify(c =>
            c.DeleteCustomerReservationsHelper(It.IsAny<CustomerReservationsHelper>()), Times.Never);
        _productReservationServiceMock.Verify(c =>
            c.InsertCustomerReservationsHelper(It.IsAny<CustomerReservationsHelper>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_EditedRange_CountsTheItemsOwnHoldsAsFree()
    {
        //Arrange - the item holds the 10th and 11th and moves one night on; another item holds the 12th of Tent 2
        var day = DateTime.UtcNow.AddDays(10).Date;
        _productReservationServiceMock
            .Setup(c => c.GetProductReservationsByProductId("p1", true, day, day.AddDays(5), 0, int.MaxValue))
            .ReturnsAsync(new PagedList<ProductReservation> {
                new() { Id = "t1-10", Date = day, Resource = "Tent 1" },
                new() { Id = "t1-11", Date = day.AddDays(1), Resource = "Tent 1" },
                new() { Id = "t1-12", Date = day.AddDays(2), Resource = "Tent 1" },
                new() { Id = "t2-11", Date = day.AddDays(1), Resource = "Tent 2" },
                new() { Id = "t2-12", Date = day.AddDays(2), Resource = "Tent 2" }
            });
        var own = new List<CustomerReservationsHelper> {
            new() { CustomerId = "c1", ReservationId = "t1-10", ShoppingCartItemId = "sci1" },
            new() { CustomerId = "c1", ReservationId = "t1-11", ShoppingCartItemId = "sci1" }
        };
        _productReservationServiceMock.Setup(c => c.GetCustomerReservationsHelpers("c1"))
            .ReturnsAsync(own.Append(new CustomerReservationsHelper
                { CustomerId = "c1", ReservationId = "t2-12", ShoppingCartItemId = "sci2" }).ToList());
        _productReservationServiceMock.Setup(c => c.GetCustomerReservationsHelperBySciId("sci1")).ReturnsAsync(own);
        var inserted = new List<string?>();
        _productReservationServiceMock.Setup(c => c.InsertCustomerReservationsHelper(It.IsAny<CustomerReservationsHelper>()))
            .Callback<CustomerReservationsHelper>(h => inserted.Add(h.ReservationId)).Returns(Task.CompletedTask);

        //Act
        var result = await _handler.Handle(DayCommand(day.AddDays(1), day.AddDays(3)), CancellationToken.None);

        //Assert - Tent 1 again, its 11th included
        Assert.IsTrue(result);
        CollectionAssert.AreEqual(new[] { "t1-11", "t1-12" }, inserted);
        _productReservationServiceMock.Verify(c =>
            c.DeleteCustomerReservationsHelper(It.IsAny<CustomerReservationsHelper>()), Times.Exactly(2));
    }
}