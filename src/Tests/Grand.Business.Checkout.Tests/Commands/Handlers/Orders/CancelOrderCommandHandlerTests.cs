using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Events.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Mediator;
using Grand.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class CancelOrderCommandHandlerTests
{
    private Mock<IAuctionService> _auctionMock;
    private Mock<IDiscountService> _discountServiceMock;
    private CancelOrderCommandHandler _handler;
    private Mock<IInventoryManageService> _inventoryMock;
    private Mock<IMediator> _mediatorMock;
    private Mock<IOrderService> _orderServiceMock;
    private Mock<IPaymentService> _paymentService;
    private Mock<IPaymentTransactionService> _paymentTransactionService;
    private Mock<IProductReservationService> _productReservationMock;
    private Mock<IProductService> _productServiceMock;
    private Mock<IShipmentService> _shipmentServiceMock;

    public CancelOrderCommandHandlerTests()
    {
        _mediatorMock = new Mock<IMediator>();
        _orderServiceMock = new Mock<IOrderService>();
        _shipmentServiceMock = new Mock<IShipmentService>();
        _productServiceMock = new Mock<IProductService>();
        _inventoryMock = new Mock<IInventoryManageService>();
        _productReservationMock = new Mock<IProductReservationService>();
        _auctionMock = new Mock<IAuctionService>();
        _discountServiceMock = new Mock<IDiscountService>();
        _paymentService = new Mock<IPaymentService>();
        _paymentTransactionService = new Mock<IPaymentTransactionService>();
        _handler = new CancelOrderCommandHandler(_mediatorMock.Object, _orderServiceMock.Object,
            _shipmentServiceMock.Object,
            _productServiceMock.Object, _inventoryMock.Object, _productReservationMock.Object, _auctionMock.Object,
            _discountServiceMock.Object, _paymentService.Object, _paymentTransactionService.Object,
            new Mock<ILogger<CancelOrderCommandHandler>>().Object);
    }

    [TestMethod]
    public void Handle_OrderNull_ThrowException()
    {
        var command = new CancelOrderCommand {
            Order = null!
        };
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _handler.Handle(command, default));
    }

    [TestMethod]
    public void Handle_AlreadyCancelled_ThrowException()
    {
        var command = new CancelOrderCommand {
            Order = new Order { OrderStatusId = (int)OrderStatusSystem.Cancelled }
        };
        Assert.ThrowsExactlyAsync<Exception>(async () => await _handler.Handle(command, default));
    }

    [TestMethod]
    public async Task Handle_InvokeExpectedMethods()
    {
        var command = new CancelOrderCommand {
            Order = new Order {
                Id = "id"
            }
        };
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder("id")).ReturnsAsync(new List<Shipment>());
        await _handler.Handle(command, default);

        _productReservationMock.Verify(c => c.CancelReservationsByOrderId("id"), Times.Once);
        _auctionMock.Verify(c => c.CancelBidByOrder("id"), Times.Once);
        _discountServiceMock.Verify(c => c.CancelDiscount("id"), Times.Once);
        _mediatorMock.Verify(c => c.Send(It.Is<ReturnBackRedeemedGiftVouchersCommand>(x => x.Order.Id == "id"),
            default), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<OrderCancelledEvent>(), default));
    }

    [TestMethod]
    public async Task Handle_PaymentMethodUninstalled_CompletesTheCancellationAndAddsANote()
    {
        var order = new Order { Id = "id", OrderGuid = Guid.NewGuid() };
        var payment = new PaymentTransaction { PaymentMethodSystemName = "Payments.Uninstalled" };
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder("id")).ReturnsAsync(new List<Shipment>());
        _paymentTransactionService.Setup(c => c.GetOrderByGuid(order.OrderGuid)).ReturnsAsync(payment);
        _paymentService.Setup(c => c.CancelPayment(payment))
            .ThrowsAsync(new GrandException("Payment method couldn't be loaded"));

        var result = await _handler.Handle(new CancelOrderCommand { Order = order }, default);

        Assert.IsTrue(result);
        _orderServiceMock.Verify(c => c.InsertOrderNote(It.Is<OrderNote>(x =>
            x.OrderId == "id" && !x.DisplayToCustomer && x.Note != null && x.Note.Contains("Payments.Uninstalled"))), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.Is<OrderCancelledEvent>(x => x.Order == order), default), Times.Once);
    }
}