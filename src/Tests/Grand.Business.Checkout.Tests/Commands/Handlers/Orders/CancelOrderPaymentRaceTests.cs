using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Checkout.Queries.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Mediator;
using Grand.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

/// <summary>
///     A cancel and a payment of the same order, run by the real handlers against a store that hands out copies and
///     replaces the whole document on a save, as the database does
/// </summary>
[TestClass]
public class CancelOrderPaymentRaceTests
{
    private readonly Guid _orderGuid = Guid.NewGuid();
    private readonly CancelOrderCommandHandler _cancel;
    private readonly MarkAsPaidCommandHandler _markAsPaid;

    private Order _order;
    private PaymentTransaction _payment;

    //what a save of the order or a cancel waits for, to hold one of them half done
    private Task _beforePaidOrderIsSaved = Task.CompletedTask;
    private Task _afterCancelledStatusIsSaved = Task.CompletedTask;

    public CancelOrderPaymentRaceTests()
    {
        _order = new Order {
            Id = "o1",
            OrderGuid = _orderGuid,
            OrderStatusId = (int)OrderStatusSystem.Pending,
            PaymentStatusId = PaymentStatus.Pending,
            ShippingStatusId = ShippingStatus.Pending
        };
        _payment = new PaymentTransaction {
            Id = "t1", OrderGuid = _orderGuid, TransactionAmount = 100, TransactionStatus = TransactionStatus.Pending
        };

        var orderService = new Mock<IOrderService>();
        orderService.Setup(x => x.GetOrderById("o1")).ReturnsAsync(() => Copy(_order));
        orderService.Setup(x => x.GetOrderByGuid(_orderGuid)).ReturnsAsync(() => Copy(_order));
        orderService.Setup(x => x.UpdateOrder(It.IsAny<Order>())).Returns<Order>(SaveOrder);

        var paymentService = new Mock<IPaymentTransactionService>();
        paymentService.Setup(x => x.GetOrderByGuid(_orderGuid)).ReturnsAsync(() => Copy(_payment));
        paymentService.Setup(x => x.GetById("t1")).ReturnsAsync(() => Copy(_payment));
        paymentService.Setup(x => x.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()))
            .Callback<PaymentTransaction>(x => _payment = Copy(x))
            .Returns(Task.CompletedTask);

        var mediator = new Mock<IMediator>();
        mediator.Setup(x => x.Send(It.IsAny<CanMarkPaymentTransactionAsPaidQuery>(), It.IsAny<CancellationToken>()))
            .Returns<IRequest<bool>, CancellationToken>((query, token) =>
                new CanMarkPaymentTransactionAsPaidQueryHandler().Handle((CanMarkPaymentTransactionAsPaidQuery)query,
                    token));
        //the part of the status change that writes the order
        mediator.Setup(x => x.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()))
            .Returns<IRequest<bool>, CancellationToken>(async (request, _) =>
            {
                var command = (SetOrderStatusCommand)request;
                command.Order.OrderStatusId = (int)command.Os;
                await orderService.Object.UpdateOrder(command.Order);
                await _afterCancelledStatusIsSaved;
                return true;
            });

        var shipmentService = new Mock<IShipmentService>();
        shipmentService.Setup(x => x.GetShipmentsByOrder("o1")).ReturnsAsync(new List<Shipment>());

        var resourceLock = new InMemoryResourceLock();
        _cancel = new CancelOrderCommandHandler(mediator.Object, orderService.Object, shipmentService.Object,
            new Mock<IProductService>().Object, new Mock<IInventoryManageService>().Object,
            new Mock<IProductReservationService>().Object, new Mock<IAuctionService>().Object,
            new Mock<IDiscountService>().Object, new Mock<IPaymentService>().Object, paymentService.Object,
            resourceLock, new Mock<ILogger<CancelOrderCommandHandler>>().Object);
        _markAsPaid = new MarkAsPaidCommandHandler(mediator.Object, orderService.Object, paymentService.Object,
            new Mock<IPaymentTransactionHistoryService>().Object, resourceLock);
    }

    //the expiry task or the customer read the order, then the gateway reported the payment
    [TestMethod]
    public async Task PaidAfterTheCallerReadTheOrder_UnpaidCancelIsRefused()
    {
        var callersCopy = Copy(_order);
        await MarkAsPaid();

        var cancelled = await _cancel.Handle(
            new CancelOrderCommand { Order = callersCopy, OnlyIfUnpaid = true }, default);

        Assert.IsFalse(cancelled);
        Assert.AreEqual((int)OrderStatusSystem.Pending, _order.OrderStatusId);
        Assert.AreEqual(PaymentStatus.Paid, _order.PaymentStatusId);
        Assert.AreEqual(100, _order.PaidAmount);
    }

    //staff may cancel a paid order, and the payment stays on it
    [TestMethod]
    public async Task PaidAfterTheCallerReadTheOrder_StaffCancelKeepsThePayment()
    {
        var callersCopy = Copy(_order);
        await MarkAsPaid();

        var cancelled = await _cancel.Handle(new CancelOrderCommand { Order = callersCopy }, default);

        Assert.IsTrue(cancelled);
        Assert.AreEqual((int)OrderStatusSystem.Cancelled, _order.OrderStatusId);
        Assert.AreEqual(PaymentStatus.Paid, _order.PaymentStatusId);
        Assert.AreEqual(100, _order.PaidAmount);
        Assert.IsNotNull(_order.PaidDateUtc);
        Assert.AreEqual(TransactionStatus.Paid, _payment.TransactionStatus);
        //the caller goes on with its own object
        Assert.AreEqual((int)OrderStatusSystem.Cancelled, callersCopy.OrderStatusId);
        Assert.AreEqual(PaymentStatus.Paid, callersCopy.PaymentStatusId);
        Assert.AreEqual(100, callersCopy.PaidAmount);
    }

    //the payment is on the transaction and not yet on the order
    [TestMethod]
    public async Task CancelWhileThePaymentIsBeingSaved_WaitsForIt()
    {
        var saving = new TaskCompletionSource();
        _beforePaidOrderIsSaved = saving.Task;
        var payment = MarkAsPaid();

        var cancel = _cancel.Handle(new CancelOrderCommand { Order = Copy(_order) }, default);
        Assert.IsFalse(cancel.IsCompleted);
        saving.SetResult();
        await payment;
        await cancel;

        Assert.AreEqual((int)OrderStatusSystem.Cancelled, _order.OrderStatusId);
        Assert.AreEqual(PaymentStatus.Paid, _order.PaymentStatusId);
    }

    [TestMethod]
    public async Task PaymentWhileTheOrderIsBeingCancelled_WaitsAndIsRefused()
    {
        var cancelling = new TaskCompletionSource();
        _afterCancelledStatusIsSaved = cancelling.Task;
        var cancel = _cancel.Handle(
            new CancelOrderCommand { Order = Copy(_order), OnlyIfUnpaid = true }, default);

        var payment = MarkAsPaid();
        Assert.IsFalse(payment.IsCompleted);
        cancelling.SetResult();

        Assert.IsTrue(await cancel);
        await Assert.ThrowsExactlyAsync<GrandException>(() => payment);
        Assert.AreEqual((int)OrderStatusSystem.Cancelled, _order.OrderStatusId);
        Assert.AreEqual(PaymentStatus.Pending, _order.PaymentStatusId);
        Assert.AreEqual(TransactionStatus.Canceled, _payment.TransactionStatus);
    }

    private Task<bool> MarkAsPaid()
    {
        return _markAsPaid.Handle(new MarkAsPaidCommand { PaymentTransaction = Copy(_payment) }, default);
    }

    private async Task SaveOrder(Order order)
    {
        var saved = Copy(order);
        if (saved.PaymentStatusId == PaymentStatus.Paid)
            await _beforePaidOrderIsSaved;
        _order = saved;
    }

    private static Order Copy(Order order)
    {
        return new Order {
            Id = order.Id,
            OrderGuid = order.OrderGuid,
            OrderStatusId = order.OrderStatusId,
            PaymentStatusId = order.PaymentStatusId,
            ShippingStatusId = order.ShippingStatusId,
            PaidAmount = order.PaidAmount,
            PaidDateUtc = order.PaidDateUtc
        };
    }

    private static PaymentTransaction Copy(PaymentTransaction payment)
    {
        return new PaymentTransaction {
            Id = payment.Id,
            OrderGuid = payment.OrderGuid,
            TransactionAmount = payment.TransactionAmount,
            PaidAmount = payment.PaidAmount,
            TransactionStatus = payment.TransactionStatus
        };
    }
}
