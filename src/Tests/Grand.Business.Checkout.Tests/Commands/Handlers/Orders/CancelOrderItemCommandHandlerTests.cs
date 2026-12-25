using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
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
public class CancelOrderItemCommandHandlerTests
{
    private CancelOrderItemCommandHandler _handler;
    private Mock<IInventoryManageService> _inventoryMock;


    private Mock<IMediator> _mediatorMock;
    private Mock<IOrderService> _orderServiceMock;
    private Mock<IProductReservationService> _productReservationServiceMock;
    private Mock<IProductService> _productServiceMock;
    private Mock<IShipmentService> _shipmentServiceMock;

    public CancelOrderItemCommandHandlerTests()
    {
        _mediatorMock = new Mock<IMediator>();
        _orderServiceMock = new Mock<IOrderService>();
        _shipmentServiceMock = new Mock<IShipmentService>();
        _productServiceMock = new Mock<IProductService>();
        _inventoryMock = new Mock<IInventoryManageService>();
        _productReservationServiceMock = new Mock<IProductReservationService>();
        _handler = new CancelOrderItemCommandHandler(_mediatorMock.Object, _orderServiceMock.Object,
            _shipmentServiceMock.Object,
            _productServiceMock.Object, _inventoryMock.Object, _productReservationServiceMock.Object);
    }

    [TestMethod]
    public async Task HandleTest()
    {
        var command = new CancelOrderItemCommand {
            Order = new Order {
                Id = "id"
            },
            OrderItem = new OrderItem { OpenQty = 1, Status = OrderItemStatus.Open }
        };

        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder(It.IsAny<string>())).ReturnsAsync(new List<Shipment>());
        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false)).ReturnsAsync(() =>
            new Product { Id = "2", Published = true, Price = 10 });
        await _handler.Handle(command, default);

        _inventoryMock.Verify(
            c => c.AdjustReserved(It.IsAny<Product>(), It.IsAny<int>(), It.IsAny<IList<CustomAttribute>>(),
                It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_SetsCancelAmountToTheUnitPriceTimesTheCanceledQuantity()
    {
        SetupShipmentsAndProduct(ProductType.SimpleProduct);
        var command = new CancelOrderItemCommand {
            Order = new Order { Id = "id" },
            OrderItem = new OrderItem {
                Id = "item", Quantity = 4, OpenQty = 3, UnitPriceInclTax = 50, Status = OrderItemStatus.Open
            }
        };

        await _handler.Handle(command, default);

        Assert.AreEqual(3, command.OrderItem.CancelQty);
        Assert.AreEqual(150, command.OrderItem.CancelAmount);
    }

    [TestMethod]
    public async Task Handle_Reservation_FreesTheItemsSlotsAfterTheOrderIsSaved()
    {
        SetupShipmentsAndProduct(ProductType.Reservation);
        var saved = false;
        _orderServiceMock.Setup(c => c.UpdateOrder(It.IsAny<Order>())).Callback(() => saved = true);
        _productReservationServiceMock.Setup(c => c.CancelReservationsByOrderItemId("item"))
            .Callback(() => Assert.IsTrue(saved));

        await _handler.Handle(Command(openQty: 1), default);

        _productReservationServiceMock.Verify(c => c.CancelReservationsByOrderItemId("item"), Times.Once);
        //the other items of the order keep theirs
        _productReservationServiceMock.Verify(c => c.CancelReservationsByOrderId(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_NotAReservation_DoesNotTouchSlots()
    {
        SetupShipmentsAndProduct(ProductType.SimpleProduct);

        await _handler.Handle(Command(openQty: 1), default);

        _productReservationServiceMock.Verify(c => c.CancelReservationsByOrderItemId(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_Refused_KeepsTheItemsSlots()
    {
        SetupShipmentsAndProduct(ProductType.Reservation);

        var (error, _) = await _handler.Handle(Command(openQty: 0), default);

        Assert.IsTrue(error);
        _productReservationServiceMock.Verify(c => c.CancelReservationsByOrderItemId(It.IsAny<string>()), Times.Never);
    }

    private static CancelOrderItemCommand Command(int openQty)
    {
        return new CancelOrderItemCommand {
            Order = new Order { Id = "id" },
            OrderItem = new OrderItem { Id = "item", Quantity = 1, OpenQty = openQty, Status = OrderItemStatus.Open }
        };
    }

    private void SetupShipmentsAndProduct(ProductType productType)
    {
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder(It.IsAny<string>())).ReturnsAsync(new List<Shipment>());
        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false)).ReturnsAsync(() =>
            new Product { Id = "2", Published = true, Price = 10, ProductTypeId = productType });
    }
}