using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Orders;
using Grand.Domain.Shipping;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class DeleteOrderCommandHandlerTests
{
    private Mock<IAuctionService> _auctionServiceMock;
    private Mock<IDiscountService> _discountServiceMock;
    private DeleteOrderCommandHandler _handler;
    private Mock<IInventoryManageService> _inventoryManageServiceMock;
    private Mock<IMediator> _mediatorMock;
    private Mock<IOrderService> _orderServiceMock;
    private OrderSettings _orderSettings;
    private Mock<IProductReservationService> _productReservationServiceMock;
    private Mock<IProductService> _productServiceMock;
    private Mock<IShipmentService> _shipmentServiceMock;

    public DeleteOrderCommandHandlerTests()
    {
        _mediatorMock = new Mock<IMediator>();
        _orderServiceMock = new Mock<IOrderService>();
        _shipmentServiceMock = new Mock<IShipmentService>();
        _productServiceMock = new Mock<IProductService>();
        _inventoryManageServiceMock = new Mock<IInventoryManageService>();
        _productReservationServiceMock = new Mock<IProductReservationService>();
        _auctionServiceMock = new Mock<IAuctionService>();
        _discountServiceMock = new Mock<IDiscountService>();

        _orderSettings = new OrderSettings();

        _handler = new DeleteOrderCommandHandler(_mediatorMock.Object, _orderServiceMock.Object,
            _shipmentServiceMock.Object, _productServiceMock.Object, _inventoryManageServiceMock.Object,
            _productReservationServiceMock.Object,
            _auctionServiceMock.Object, _discountServiceMock.Object, _orderSettings, new InMemoryResourceLock());
    }

    [TestMethod]
    public async Task HandleTest()
    {
        //Arrange
        var command = new DeleteOrderCommand {
            Order = new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Pending }
        };
        _orderServiceMock.Setup(c => c.GetOrderById("id")).ReturnsAsync(command.Order);
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder(It.IsAny<string>())).ReturnsAsync(new List<Shipment>());
        //Act
        var result = await _handler.Handle(command, CancellationToken.None);
        //Assert
        _orderServiceMock.Verify(c => c.UpdateOrder(It.IsAny<Order>()), Times.Once);
        _mediatorMock.Verify(c => c.Send(It.IsAny<ReturnBackRedeemedGiftVouchersCommand>(), CancellationToken.None),
            Times.Once);
    }

    [TestMethod]
    public async Task Handle_CancelledOrder_StillReturnsGiftVouchers()
    {
        //Arrange - a status change to Cancelled skips the cancel, so the gift vouchers may still be redeemed
        var command = new DeleteOrderCommand {
            Order = new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Cancelled }
        };
        _orderServiceMock.Setup(c => c.GetOrderById("id")).ReturnsAsync(command.Order);
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder(It.IsAny<string>())).ReturnsAsync(new List<Shipment>());
        //Act
        await _handler.Handle(command, CancellationToken.None);
        //Assert
        _mediatorMock.Verify(
            c => c.Send(It.IsAny<ReturnBackRedeemedGiftVouchersCommand>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _mediatorMock.Verify(
            c => c.Send(It.IsAny<ReturnBackRedeemedLoyaltyPointsCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _orderServiceMock.Verify(c => c.UpdateOrder(It.IsAny<Order>()), Times.Once);
    }

    //both callers read the order before either deleted it
    [TestMethod]
    public async Task Handle_ConcurrentDeletes_StockGivenBackOnce()
    {
        var deleted = false;
        Order Read()
        {
            var order = new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Pending, Deleted = deleted };
            order.OrderItems.Add(new OrderItem { ProductId = "p1", Quantity = 2 });
            return order;
        }

        _orderServiceMock.Setup(c => c.GetOrderById("id")).ReturnsAsync(Read);
        _orderServiceMock.Setup(c => c.UpdateOrder(It.IsAny<Order>()))
            .Callback<Order>(o => deleted = o.Deleted)
            .Returns(Task.CompletedTask);
        //lets the other caller run before this one saves anything
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder("id")).Returns(async () =>
        {
            await Task.Yield();
            return new List<Shipment>();
        });
        _productServiceMock.Setup(c => c.GetProductById("p1", false)).ReturnsAsync(new Product { Id = "p1" });

        var results = await Task.WhenAll(
            _handler.Handle(new DeleteOrderCommand { Order = Read() }, default),
            _handler.Handle(new DeleteOrderCommand { Order = Read() }, default));

        CollectionAssert.AreEquivalent(new[] { true, false }, results);
        _inventoryManageServiceMock.Verify(c => c.AdjustReserved(It.IsAny<Product>(), 2,
            It.IsAny<IList<CustomAttribute>>(), It.IsAny<string>()), Times.Once);
    }

    //a second tab or a stale list: the order is deleted already, its stock and points must not be given back again
    [TestMethod]
    public async Task Handle_StoredOrderDeletedMeanwhile_NothingGivenBackTwice()
    {
        var order = new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Pending };
        order.OrderItems.Add(new OrderItem { ProductId = "p1", Quantity = 2 });
        _orderServiceMock.Setup(c => c.GetOrderById("id")).ReturnsAsync(new Order { Id = "id", Deleted = true });
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder("id")).ReturnsAsync(new List<Shipment>());
        _productServiceMock.Setup(c => c.GetProductById("p1", false)).ReturnsAsync(new Product { Id = "p1" });

        var result = await _handler.Handle(new DeleteOrderCommand { Order = order }, default);

        Assert.IsFalse(result);
        _inventoryManageServiceMock.Verify(c => c.AdjustReserved(It.IsAny<Product>(), It.IsAny<int>(),
            It.IsAny<IList<CustomAttribute>>(), It.IsAny<string>()), Times.Never);
        _mediatorMock.Verify(c => c.Send(It.IsAny<ReturnBackRedeemedLoyaltyPointsCommand>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _orderServiceMock.Verify(c => c.UpdateOrder(It.IsAny<Order>()), Times.Never);
    }
}