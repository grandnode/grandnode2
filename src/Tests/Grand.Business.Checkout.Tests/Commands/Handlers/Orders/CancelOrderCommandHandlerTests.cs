using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Events.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Data;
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
    private Mock<IResourceLock> _resourceLockMock;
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
        _resourceLockMock = new Mock<IResourceLock>();
        _resourceLockMock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder(It.IsAny<string>())).ReturnsAsync(new List<Shipment>());
        _handler = new CancelOrderCommandHandler(_mediatorMock.Object, _orderServiceMock.Object,
            _shipmentServiceMock.Object,
            _productServiceMock.Object, _inventoryMock.Object, _productReservationMock.Object, _auctionMock.Object,
            _discountServiceMock.Object, _paymentService.Object, _paymentTransactionService.Object,
            _resourceLockMock.Object, new Mock<ILogger<CancelOrderCommandHandler>>().Object);
    }

    private void Stored(Order order)
    {
        _orderServiceMock.Setup(c => c.GetOrderById(order.Id)).ReturnsAsync(order);
    }

    private void Stored(PaymentTransaction payment, Order order)
    {
        _paymentTransactionService.Setup(c => c.GetOrderByGuid(order.OrderGuid)).ReturnsAsync(payment);
        _paymentTransactionService.Setup(c => c.GetById(payment.Id)).ReturnsAsync(payment);
    }

    //a double click, or the scheduled task and the staff: the second caller read the order before the first one
    //cancelled it
    [TestMethod]
    public async Task Handle_StoredOrderCancelledMeanwhile_NothingGivenBackTwice()
    {
        var order = new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Pending };
        order.OrderItems.Add(new OrderItem { ProductId = "p1", Quantity = 2 });
        _orderServiceMock.Setup(c => c.GetOrderById("id"))
            .ReturnsAsync(new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Cancelled });

        var result = await _handler.Handle(new CancelOrderCommand { Order = order }, default);

        Assert.IsFalse(result);
        _resourceLockMock.Verify(x => x.Acquire(It.Is<IEnumerable<string>>(k => k.Single() == "OrderCancel:id"),
            It.IsAny<CancellationToken>()), Times.Once);
        _mediatorMock.Verify(c => c.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediatorMock.Verify(c => c.Send(It.IsAny<ReturnBackRedeemedLoyaltyPointsCommand>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _mediatorMock.Verify(c => c.Send(It.IsAny<ReturnBackRedeemedGiftVouchersCommand>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _inventoryMock.Verify(c => c.AdjustReserved(It.IsAny<Grand.Domain.Catalog.Product>(), It.IsAny<int>(),
            It.IsAny<IList<Grand.Domain.Common.CustomAttribute>>(), It.IsAny<string>()), Times.Never);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<OrderCancelledEvent>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    //the status is saved, then its e-mail fails: the order cannot be cancelled again
    [TestMethod]
    public async Task Handle_FailureAfterTheStatusIsSaved_StillGivesEverythingBack()
    {
        var order = new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Pending };
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder("id")).ReturnsAsync(new List<Shipment>());
        _orderServiceMock.SetupSequence(c => c.GetOrderById("id"))
            .ReturnsAsync(new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Pending })
            .ReturnsAsync(new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Cancelled });
        _mediatorMock.Setup(c => c.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException());

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = order }, default));

        _mediatorMock.Verify(c => c.Send(It.IsAny<ReturnBackRedeemedLoyaltyPointsCommand>(),
            It.IsAny<CancellationToken>()), Times.Once);
        _discountServiceMock.Verify(c => c.CancelDiscount("id"), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<OrderCancelledEvent>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task Handle_StatusNotSaved_ThrowsAndGivesNothingBack()
    {
        var order = new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Pending };
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder("id")).ReturnsAsync(new List<Shipment>());
        _orderServiceMock.Setup(c => c.GetOrderById("id"))
            .ReturnsAsync(new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Pending });
        _mediatorMock.Setup(c => c.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException());

        await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
            _handler.Handle(new CancelOrderCommand { Order = order }, default));

        _mediatorMock.Verify(c => c.Send(It.IsAny<ReturnBackRedeemedLoyaltyPointsCommand>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _discountServiceMock.Verify(c => c.CancelDiscount(It.IsAny<string>()), Times.Never);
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
        Stored(command.Order);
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
        var payment = new PaymentTransaction { Id = "t1", PaymentMethodSystemName = "Payments.Uninstalled" };
        Stored(order);
        Stored(payment, order);
        _paymentService.Setup(c => c.CancelPayment(payment))
            .ThrowsAsync(new GrandException("Payment method couldn't be loaded"));

        var result = await _handler.Handle(new CancelOrderCommand { Order = order }, default);

        Assert.IsTrue(result);
        _orderServiceMock.Verify(c => c.InsertOrderNote(It.Is<OrderNote>(x =>
            x.OrderId == "id" && !x.DisplayToCustomer && x.Note != null && x.Note.Contains("Payments.Uninstalled"))), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.Is<OrderCancelledEvent>(x => x.Order == order), default), Times.Once);
    }

    //a provider that leaves its transaction Pending (a redirect session still open) must not let a late payment
    //mark the cancelled order paid
    [TestMethod]
    public async Task Handle_PaymentStillPending_CancelsTheStoredTransactionUnderThePaymentLock()
    {
        var order = new Order { Id = "id", OrderGuid = Guid.NewGuid() };
        Stored(order);
        var payment = new PaymentTransaction { Id = "t1", TransactionStatus = TransactionStatus.Pending };
        var stored = new PaymentTransaction { Id = "t1", TransactionStatus = TransactionStatus.Pending };
        _paymentTransactionService.Setup(c => c.GetOrderByGuid(order.OrderGuid)).ReturnsAsync(payment);
        _paymentTransactionService.Setup(c => c.GetById("t1")).ReturnsAsync(stored);

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = order }, default));

        _paymentService.Verify(c => c.CancelPayment(stored), Times.Once);
        Assert.AreEqual(TransactionStatus.Canceled, stored.TransactionStatus);
        _paymentTransactionService.Verify(c => c.UpdatePaymentTransaction(stored), Times.Once);
        _resourceLockMock.Verify(x => x.Acquire(It.Is<IEnumerable<string>>(k => k.Single() == "PaymentTransaction:t1"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    //a paid order cancelled before shipping (a withdrawal) must stay refundable; a payment the provider already
    //closed, or one recorded meanwhile by a webhook, is left as stored
    [TestMethod]
    [DataRow(TransactionStatus.Paid)]
    [DataRow(TransactionStatus.PartialPaid)]
    [DataRow(TransactionStatus.Authorized)]
    [DataRow(TransactionStatus.Canceled)]
    [DataRow(TransactionStatus.Voided)]
    public async Task Handle_PaymentNotPending_LeavesTheTransactionAsStored(TransactionStatus status)
    {
        var order = new Order { Id = "id", OrderGuid = Guid.NewGuid() };
        Stored(order);
        //the caller's copy was read while still Pending
        var payment = new PaymentTransaction { Id = "t1", TransactionStatus = TransactionStatus.Pending };
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder("id")).ReturnsAsync(new List<Shipment>());
        _paymentTransactionService.Setup(c => c.GetOrderByGuid(order.OrderGuid)).ReturnsAsync(payment);
        _paymentTransactionService.Setup(c => c.GetById("t1"))
            .ReturnsAsync(new PaymentTransaction { Id = "t1", TransactionStatus = status });

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = order }, default));

        _paymentTransactionService.Verify(c => c.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
    }

    //money taken or held, on the order or only on its transaction so far: nobody cancels that order as unpaid
    [TestMethod]
    [DataRow(PaymentStatus.Paid, TransactionStatus.Paid)]
    [DataRow(PaymentStatus.Authorized, TransactionStatus.Authorized)]
    [DataRow(PaymentStatus.PartiallyPaid, TransactionStatus.PartialPaid)]
    [DataRow(PaymentStatus.Paid, TransactionStatus.Pending)]
    [DataRow(PaymentStatus.Pending, TransactionStatus.Paid)]
    [DataRow(PaymentStatus.Pending, TransactionStatus.Authorized)]
    [DataRow(PaymentStatus.Pending, TransactionStatus.PartialPaid)]
    public async Task Handle_OnlyIfUnpaidAndMoneyTakenOrHeld_Refused(PaymentStatus paymentStatus,
        TransactionStatus transactionStatus)
    {
        var order = UnpaidOrder();
        var stored = UnpaidOrder();
        stored.PaymentStatusId = paymentStatus;
        stored.OrderGuid = order.OrderGuid;
        Stored(stored);
        Stored(new PaymentTransaction { Id = "t1", TransactionStatus = transactionStatus }, order);

        var result = await _handler.Handle(new CancelOrderCommand { Order = order, OnlyIfUnpaid = true }, default);

        AssertNothingCancelled(result);
    }

    [TestMethod]
    [DataRow((int)OrderStatusSystem.Processing, ShippingStatus.Pending)]
    [DataRow((int)OrderStatusSystem.Pending, ShippingStatus.Shipped)]
    public async Task Handle_OnlyIfUnpaidAndTheOrderMovedOn_Refused(int orderStatus, ShippingStatus shippingStatus)
    {
        var order = UnpaidOrder();
        var stored = UnpaidOrder();
        stored.OrderStatusId = orderStatus;
        stored.ShippingStatusId = shippingStatus;
        Stored(stored);

        var result = await _handler.Handle(new CancelOrderCommand { Order = order, OnlyIfUnpaid = true }, default);

        AssertNothingCancelled(result);
    }

    [TestMethod]
    public async Task Handle_OnlyIfUnpaidAndUnpaid_CancelsUnderTheOrderAndPaymentLocks()
    {
        var order = UnpaidOrder();
        order.OrderItems.Add(new OrderItem { ProductId = "p1", Quantity = 2, OpenQty = 2 });
        var payment = new PaymentTransaction { Id = "t1", TransactionStatus = TransactionStatus.Pending };
        Stored(order);
        Stored(payment, order);
        Order? saved = null;
        _mediatorMock.Setup(c => c.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<bool>, CancellationToken>((c, _) => saved = ((SetOrderStatusCommand)c).Order)
            .ReturnsAsync(true);

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = order, OnlyIfUnpaid = true }, default));

        //one save of the order, with nothing left open: a later one would replace what was saved meanwhile
        Assert.IsNotNull(saved);
        Assert.AreEqual(0, saved.OrderItems.Single().OpenQty);
        _orderServiceMock.Verify(c => c.UpdateOrder(It.IsAny<Order>()), Times.Never);
        Assert.AreEqual(TransactionStatus.Canceled, payment.TransactionStatus);
        _resourceLockMock.Verify(x => x.Acquire(It.Is<IEnumerable<string>>(k => k.Single() == "OrderCancel:id"),
            It.IsAny<CancellationToken>()), Times.Once);
        _resourceLockMock.Verify(x => x.Acquire(It.Is<IEnumerable<string>>(k => k.Single() == "PaymentTransaction:t1"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    private static Order UnpaidOrder()
    {
        return new Order {
            Id = "id",
            OrderGuid = Guid.NewGuid(),
            OrderStatusId = (int)OrderStatusSystem.Pending,
            PaymentStatusId = PaymentStatus.Pending,
            ShippingStatusId = ShippingStatus.Pending
        };
    }

    private void AssertNothingCancelled(bool result)
    {
        Assert.IsFalse(result);
        _mediatorMock.Verify(c => c.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediatorMock.Verify(c => c.Send(It.IsAny<ReturnBackRedeemedLoyaltyPointsCommand>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _paymentService.Verify(c => c.CancelPayment(It.IsAny<PaymentTransaction>()), Times.Never);
        _paymentTransactionService.Verify(c => c.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
        _discountServiceMock.Verify(c => c.CancelDiscount(It.IsAny<string>()), Times.Never);
    }

    //a tab opened before the order was deleted: deleting it gave everything back already
    [TestMethod]
    public async Task Handle_StoredOrderDeletedMeanwhile_NothingGivenBackTwice()
    {
        var order = new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Pending };
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder("id")).ReturnsAsync(new List<Shipment>());
        _orderServiceMock.Setup(c => c.GetOrderById("id")).ReturnsAsync(new Order {
            Id = "id", OrderStatusId = (int)OrderStatusSystem.Pending, Deleted = true
        });

        var result = await _handler.Handle(new CancelOrderCommand { Order = order }, default);

        Assert.IsFalse(result);
        _mediatorMock.Verify(c => c.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediatorMock.Verify(c => c.Send(It.IsAny<ReturnBackRedeemedLoyaltyPointsCommand>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }
}