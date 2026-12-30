using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;
using Grand.Domain.Shipping;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class DeleteOrderItemCommandHandlerTests
{
    private Mock<IGiftVoucherService> _giftVoucherServiceMock;
    private DeleteOrderItemCommandHandler _handler;
    private Mock<IInventoryManageService> _inventoryManageServiceMock;
    private Mock<IMediator> _mediatorMock;
    private Mock<IOrderService> _orderServiceMock;
    private Mock<IPaymentTransactionService> _paymentTransactionServiceMock;
    private Mock<IProductReservationService> _productReservationServiceMock;
    private Mock<IProductService> _productServiceMock;
    private Mock<IShipmentService> _shipmentServiceMock;

    public DeleteOrderItemCommandHandlerTests()
    {
        _mediatorMock = new Mock<IMediator>();
        _orderServiceMock = new Mock<IOrderService>();
        _shipmentServiceMock = new Mock<IShipmentService>();
        _productServiceMock = new Mock<IProductService>();
        _inventoryManageServiceMock = new Mock<IInventoryManageService>();
        _giftVoucherServiceMock = new Mock<IGiftVoucherService>();
        _productReservationServiceMock = new Mock<IProductReservationService>();
        _paymentTransactionServiceMock = new Mock<IPaymentTransactionService>();

        _handler = new DeleteOrderItemCommandHandler(_mediatorMock.Object, _orderServiceMock.Object,
            _shipmentServiceMock.Object, _productServiceMock.Object,
            _giftVoucherServiceMock.Object, _inventoryManageServiceMock.Object,
            _productReservationServiceMock.Object, _paymentTransactionServiceMock.Object);
    }

    [TestMethod]
    public async Task Handle_DeletesTheItem_PaymentTransactionFollowsTheNewOrderTotal()
    {
        var order = new Order { OrderStatusId = (int)OrderStatusSystem.Pending, OrderTotal = 100 };
        var item = new OrderItem { Id = "item", Quantity = 1, OpenQty = 1, Status = OrderItemStatus.Open, PriceInclTax = 40 };
        order.OrderItems.Add(item);
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder(It.IsAny<string>())).ReturnsAsync(new List<Shipment>());
        _giftVoucherServiceMock.Setup(c => c.GetGiftVouchersByPurchasedWithOrderItemId(It.IsAny<string>()))
            .ReturnsAsync(new List<GiftVoucher>());
        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false))
            .ReturnsAsync(new Product { Id = "2" });
        //the transaction is synced from the order as saved: the total is already 60 when it is
        var syncedTotal = -1d;
        _paymentTransactionServiceMock.Setup(c => c.SyncAmountWithOrder(order))
            .Callback<Order>(o => syncedTotal = o.OrderTotal).Returns(Task.CompletedTask);

        await _handler.Handle(new DeleteOrderItemCommand { Order = order, OrderItem = item }, CancellationToken.None);

        Assert.AreEqual(60, syncedTotal);
        _paymentTransactionServiceMock.Verify(c => c.SyncAmountWithOrder(order), Times.Once);
    }

    [TestMethod]
    public async Task Handle_ItemCannotBeDeleted_PaymentTransactionStaysAsItWas()
    {
        var command = new DeleteOrderItemCommand {
            Order = new Order { OrderStatusId = (int)OrderStatusSystem.Pending },
            OrderItem = new OrderItem { Id = "item", Quantity = 2, OpenQty = 1, Status = OrderItemStatus.Open }
        };
        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false))
            .ReturnsAsync(new Product { Id = "2" });

        var (error, _) = await _handler.Handle(command, CancellationToken.None);

        Assert.IsTrue(error);
        _paymentTransactionServiceMock.Verify(c => c.SyncAmountWithOrder(It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task HandleTest()
    {
        //Arrange
        var command = new DeleteOrderItemCommand {
            Order = new Order { OrderStatusId = (int)OrderStatusSystem.Pending },
            OrderItem = new OrderItem { Id = "item", Quantity = 1, OpenQty = 1, Status = OrderItemStatus.Open }
        };
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder(It.IsAny<string>())).ReturnsAsync(new List<Shipment>());
        _giftVoucherServiceMock.Setup(c => c.GetGiftVouchersByPurchasedWithOrderItemId(It.IsAny<string>()))
            .ReturnsAsync(new List<GiftVoucher>());
        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false)).ReturnsAsync(() =>
            new Product { Id = "2", Published = true, Price = 10 });
        //Act
        var result = await _handler.Handle(command, CancellationToken.None);
        //Assert
        _orderServiceMock.Verify(c => c.UpdateOrder(It.IsAny<Order>()), Times.Once);
        //not a reservation: no slot is looked for
        _productReservationServiceMock.Verify(c => c.CancelReservationsByOrderItemId(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_Reservation_FreesTheItemsSlots()
    {
        var command = new DeleteOrderItemCommand {
            Order = new Order { OrderStatusId = (int)OrderStatusSystem.Pending },
            OrderItem = new OrderItem { Id = "item", Quantity = 1, OpenQty = 1, Status = OrderItemStatus.Open }
        };
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder(It.IsAny<string>())).ReturnsAsync(new List<Shipment>());
        _giftVoucherServiceMock.Setup(c => c.GetGiftVouchersByPurchasedWithOrderItemId(It.IsAny<string>()))
            .ReturnsAsync(new List<GiftVoucher>());
        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false)).ReturnsAsync(() =>
            new Product { Id = "2", ProductTypeId = ProductType.Reservation });

        await _handler.Handle(command, CancellationToken.None);

        //the slots would stay booked by an item no order has
        _productReservationServiceMock.Verify(c => c.CancelReservationsByOrderItemId("item"), Times.Once);
    }
}