using Grand.Business.Checkout.Events.ShoppingCart;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Domain.Orders;
using Grand.Infrastructure.Events;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Events.ShoppingCart;

[TestClass]
public class ShoppingCartItemDeletedEventHandlerTests
{
    private Mock<IProductReservationService> _productReservationServiceMock;
    private ShoppingCartItemDeletedEventHandler _shoppingCartItemDeletedEventHandler;

    public ShoppingCartItemDeletedEventHandlerTests()
    {
        _productReservationServiceMock = new Mock<IProductReservationService>();
        _shoppingCartItemDeletedEventHandler =
            new ShoppingCartItemDeletedEventHandler(_productReservationServiceMock.Object);
    }

    [TestMethod]
    public async Task Handle_ReservationItem_ReleasesItsHolds()
    {
        //Arrange
        var item = new ShoppingCartItem { RentalStartDateUtc = DateTime.UtcNow, RentalEndDateUtc = DateTime.UtcNow };
        //Act
        await _shoppingCartItemDeletedEventHandler.Handle(new EntityDeleted<ShoppingCartItem>(item),
            CancellationToken.None);
        //Assert
        _productReservationServiceMock.Verify(c => c.ReleaseHolds(item), Times.Once);
    }

    [TestMethod]
    public async Task Handle_OtherItem_ReleasesNothing()
    {
        //Act
        await _shoppingCartItemDeletedEventHandler.Handle(new EntityDeleted<ShoppingCartItem>(new ShoppingCartItem()),
            CancellationToken.None);
        //Assert
        _productReservationServiceMock.Verify(c => c.ReleaseHolds(It.IsAny<ShoppingCartItem>()), Times.Never);
    }
}