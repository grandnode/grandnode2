using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Events.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Data;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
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
        _handler = new CancelOrderCommandHandler(_mediatorMock.Object, _orderServiceMock.Object,
            _shipmentServiceMock.Object,
            _productServiceMock.Object, _inventoryMock.Object, _productReservationMock.Object, _auctionMock.Object,
            _discountServiceMock.Object, _paymentService.Object, _paymentTransactionService.Object,
            _resourceLockMock.Object, new Mock<ILogger<CancelOrderCommandHandler>>().Object);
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

    //each caller reads its own copy of the order; the store keeps what was last saved
    private Order SetupStoredOrder()
    {
        var stored = NewOrder();
        _orderServiceMock.Setup(c => c.GetOrderById("id")).ReturnsAsync(() => stored);
        _orderServiceMock.Setup(c => c.UpdateOrder(It.IsAny<Order>())).Callback<Order>(saved =>
        {
            stored.OrderStatusId = saved.OrderStatusId;
            stored.PaymentStatusId = saved.PaymentStatusId;
            foreach (var item in saved.OrderItems)
                stored.OrderItems.First(x => x.Id == item.Id).OpenQty = item.OpenQty;
        }).Returns(Task.CompletedTask);
        _mediatorMock.Setup(c => c.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()))
            .Returns<SetOrderStatusCommand, CancellationToken>(async (command, _) =>
            {
                command.Order.OrderStatusId = (int)command.Os;
                await _orderServiceMock.Object.UpdateOrder(command.Order);
                return true;
            });
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder("id")).ReturnsAsync(new List<Shipment>());
        _productServiceMock.Setup(c => c.GetProductById(It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync((string id, bool _) => new Product { Id = id, Name = id });
        return stored;
    }

    private static Order NewOrder()
    {
        var order = new Order { Id = "id", OrderStatusId = (int)OrderStatusSystem.Pending };
        order.OrderItems.Add(new OrderItem { Id = "i1", ProductId = "p1", Quantity = 2, OpenQty = 2 });
        order.OrderItems.Add(new OrderItem { Id = "i2", ProductId = "p2", Quantity = 3, OpenQty = 3 });
        return order;
    }

    private void VerifyStockGivenBack(string productId, int quantity, Times times)
    {
        _inventoryMock.Verify(c => c.AdjustReserved(It.Is<Product>(p => p.Id == productId), quantity,
            It.IsAny<IList<CustomAttribute>>(), It.IsAny<string>()), times);
    }

    [TestMethod]
    public async Task Handle_InterruptedCancellation_CanBeRepeatedAndGivesTheStockBackOnce()
    {
        var stored = SetupStoredOrder();
        _auctionMock.SetupSequence(c => c.CancelBidByOrder("id"))
            .ThrowsAsync(new TimeoutException()).Returns(Task.CompletedTask);
        //the second caller read the order before the first one gave anything back
        var first = NewOrder();
        var second = NewOrder();

        await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
            _handler.Handle(new CancelOrderCommand { Order = first }, default));
        Assert.AreEqual((int)OrderStatusSystem.Pending, stored.OrderStatusId);

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = second }, default));

        Assert.AreEqual((int)OrderStatusSystem.Cancelled, stored.OrderStatusId);
        VerifyStockGivenBack("p1", 2, Times.Once());
        VerifyStockGivenBack("p2", 3, Times.Once());
        _mediatorMock.Verify(c => c.Publish(It.IsAny<OrderCancelledEvent>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task Handle_ProviderVoidsThePaymentOfTheStoredOrder_KeepsThePaymentStatus()
    {
        var stored = SetupStoredOrder();
        var payment = new PaymentTransaction { Id = "t1", TransactionStatus = TransactionStatus.Authorized };
        _paymentTransactionService.Setup(c => c.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(payment);
        _paymentService.Setup(c => c.CancelPayment(payment))
            .Callback(() => stored.PaymentStatusId = PaymentStatus.Voided).Returns(Task.CompletedTask);

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = NewOrder() }, default));

        Assert.AreEqual(PaymentStatus.Voided, stored.PaymentStatusId);
    }

    //the scheduled task read the order before it was paid
    [TestMethod]
    public async Task Handle_OrderPaidSinceTheCallerRead_InterruptedKeepsTheStoredStatusAndPoints()
    {
        var stored = SetupStoredOrder();
        stored.OrderStatusId = (int)OrderStatusSystem.Processing;
        stored.PaymentStatusId = PaymentStatus.Paid;
        stored.CalcLoyaltyPoints = 15;
        _auctionMock.Setup(c => c.CancelBidByOrder("id")).ThrowsAsync(new TimeoutException());
        var stale = NewOrder();

        await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
            _handler.Handle(new CancelOrderCommand { Order = stale }, default));

        Assert.AreEqual((int)OrderStatusSystem.Processing, stored.OrderStatusId);
        Assert.AreEqual(PaymentStatus.Paid, stored.PaymentStatusId);
        Assert.AreEqual(15, stale.CalcLoyaltyPoints);
    }

    //it may have failed after the stock was saved, so it is left to the staff instead of being tried again
    [TestMethod]
    public async Task Handle_StockOfOneItemFails_AddsANoteAndCancelsTheRest()
    {
        var stored = SetupStoredOrder();
        _inventoryMock.Setup(c => c.AdjustReserved(It.Is<Product>(p => p.Id == "p1"), 2,
            It.IsAny<IList<CustomAttribute>>(), It.IsAny<string>())).ThrowsAsync(new TimeoutException());

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = NewOrder() }, default));

        Assert.AreEqual((int)OrderStatusSystem.Cancelled, stored.OrderStatusId);
        VerifyStockGivenBack("p1", 2, Times.Once());
        VerifyStockGivenBack("p2", 3, Times.Once());
        _orderServiceMock.Verify(c => c.InsertOrderNote(It.Is<OrderNote>(x =>
            x.OrderId == "id" && !x.DisplayToCustomer && x.Note != null && x.Note.Contains("p1"))), Times.Once);
    }

    //nothing was given back yet, so the item stays open and the next attempt gives it back
    [TestMethod]
    [DataRow("product")]
    [DataRow("save")]
    [DataRow("lock")]
    public async Task Handle_FailureBeforeTheStockIsTouched_NextAttemptGivesItBack(string failing)
    {
        var stored = SetupStoredOrder();
        var fail = true;
        if (failing == "product")
            _productServiceMock.Setup(c => c.GetProductById("p1", It.IsAny<bool>()))
                .Returns(() => fail ? throw new TimeoutException() : Task.FromResult<Product?>(new Product { Id = "p1" }));
        if (failing == "save")
            //the order is written, then a handler of its updated event fails
            _orderServiceMock.Setup(c => c.UpdateOrder(It.Is<Order>(o => o.OrderItems.First().OpenQty == 0)))
                .Returns<Order>(saved =>
                {
                    stored.OrderStatusId = saved.OrderStatusId;
                    foreach (var item in saved.OrderItems)
                        stored.OrderItems.First(x => x.Id == item.Id).OpenQty = item.OpenQty;
                    return fail ? throw new TimeoutException() : Task.CompletedTask;
                });
        var given = 0;
        _inventoryMock.Setup(c => c.AdjustReserved(It.Is<Product>(p => p.Id == "p1"), 2,
            It.IsAny<IList<CustomAttribute>>(), It.IsAny<string>())).Returns(() =>
        {
            if (failing == "lock" && fail)
                throw new ResourceLockTimeoutException("p1");
            given++;
            return Task.CompletedTask;
        });

        try
        {
            await _handler.Handle(new CancelOrderCommand { Order = NewOrder() }, default);
            Assert.Fail("The cancellation must not go on");
        }
        catch (TimeoutException)
        {
            //a lock timeout is one as well
        }

        Assert.AreEqual((int)OrderStatusSystem.Pending, stored.OrderStatusId);
        Assert.AreEqual(2, stored.OrderItems.First().OpenQty);
        fail = false;

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = NewOrder() }, default));

        Assert.AreEqual(1, given);
        VerifyStockGivenBack("p2", 3, Times.Once());
    }

    [TestMethod]
    public async Task Handle_RecordsTheStart_BeforeThePaymentIsCancelled()
    {
        SetupStoredOrder();
        var started = false;
        _orderServiceMock.Setup(c => c.StartCancellation(It.IsAny<Order>())).Callback(() => started = true)
            .Returns(Task.CompletedTask);
        _paymentTransactionService.Setup(c => c.GetOrderByGuid(It.IsAny<Guid>()))
            .ReturnsAsync(new PaymentTransaction { Id = "t1" });
        _paymentService.Setup(c => c.CancelPayment(It.IsAny<PaymentTransaction>()))
            .Callback(() => Assert.IsTrue(started)).Returns(Task.CompletedTask);

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = NewOrder() }, default));

        _orderServiceMock.Verify(c => c.StartCancellation(It.IsAny<Order>()), Times.Once);
        _orderServiceMock.Verify(c => c.InsertOrderNote(It.Is<OrderNote>(x => x.Note!.Contains("payment"))),
            Times.Never);
    }

    //the e-mail of the cancellation fails once the order is saved as cancelled: nothing can repeat the rest
    [TestMethod]
    public async Task Handle_FailureAfterTheStatusIsSaved_StillPublishesTheEvent()
    {
        var stored = SetupStoredOrder();
        _mediatorMock.Setup(c => c.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()))
            .Callback(() => stored.OrderStatusId = (int)OrderStatusSystem.Cancelled)
            .ThrowsAsync(new TimeoutException());

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = NewOrder() }, default));

        _mediatorMock.Verify(c => c.Publish(It.IsAny<OrderCancelledEvent>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _orderServiceMock.Verify(c => c.InsertOrderNote(It.Is<OrderNote>(x =>
            x.OrderId == "id" && !x.DisplayToCustomer && x.Note!.Contains("a later step failed"))), Times.Once);
    }

    [TestMethod]
    public async Task Handle_FailureAfterTheStatusIsSaved_ANoteThatFailsTooDoesNotStopTheEvent()
    {
        var stored = SetupStoredOrder();
        _mediatorMock.Setup(c => c.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()))
            .Callback(() => stored.OrderStatusId = (int)OrderStatusSystem.Cancelled)
            .ThrowsAsync(new TimeoutException());
        _orderServiceMock.Setup(c => c.InsertOrderNote(It.IsAny<OrderNote>())).ThrowsAsync(new TimeoutException());

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = NewOrder() }, default));

        _mediatorMock.Verify(c => c.Publish(It.IsAny<OrderCancelledEvent>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task Handle_StatusNotSaved_ThrowsAndPublishesNothing()
    {
        SetupStoredOrder();
        _mediatorMock.Setup(c => c.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException());

        await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
            _handler.Handle(new CancelOrderCommand { Order = NewOrder() }, default));

        _mediatorMock.Verify(c => c.Publish(It.IsAny<OrderCancelledEvent>(), It.IsAny<CancellationToken>()),
            Times.Never);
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

    //a provider that leaves its transaction Pending (a redirect session still open) must not let a late payment
    //mark the cancelled order paid
    [TestMethod]
    public async Task Handle_PaymentStillPending_CancelsTheStoredTransactionUnderThePaymentLock()
    {
        var order = new Order { Id = "id", OrderGuid = Guid.NewGuid() };
        var payment = new PaymentTransaction { Id = "t1", TransactionStatus = TransactionStatus.Pending };
        var stored = new PaymentTransaction { Id = "t1", TransactionStatus = TransactionStatus.Pending };
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder("id")).ReturnsAsync(new List<Shipment>());
        _paymentTransactionService.Setup(c => c.GetOrderByGuid(order.OrderGuid)).ReturnsAsync(payment);
        _paymentTransactionService.Setup(c => c.GetById("t1")).ReturnsAsync(stored);

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = order }, default));

        _paymentService.Verify(c => c.CancelPayment(payment), Times.Once);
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
        //the caller's copy was read while still Pending
        var payment = new PaymentTransaction { Id = "t1", TransactionStatus = TransactionStatus.Pending };
        _shipmentServiceMock.Setup(c => c.GetShipmentsByOrder("id")).ReturnsAsync(new List<Shipment>());
        _paymentTransactionService.Setup(c => c.GetOrderByGuid(order.OrderGuid)).ReturnsAsync(payment);
        _paymentTransactionService.Setup(c => c.GetById("t1"))
            .ReturnsAsync(new PaymentTransaction { Id = "t1", TransactionStatus = status });

        Assert.IsTrue(await _handler.Handle(new CancelOrderCommand { Order = order }, default));

        _paymentTransactionService.Verify(c => c.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
    }
}