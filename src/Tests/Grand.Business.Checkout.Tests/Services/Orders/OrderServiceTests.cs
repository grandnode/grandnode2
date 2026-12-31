using Grand.Business.Checkout.Services.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Data;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Grand.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Linq.Expressions;

namespace Grand.Business.Checkout.Tests.Services.Orders;

[TestClass]
public class OrderServiceTests
{
    private Mock<IMediator> _mediatorMock;
    private Mock<IRepository<OrderNote>> _orderNoteRepositoryMock;
    private Mock<IRepository<Order>> _orderRepositoryMock;
    private List<OrderApproval> _orderApprovals;
    private Mock<IRepository<OrderApproval>> _orderApprovalRepositoryMock;
    private OrderService _service;

    public OrderServiceTests()
    {
        _orderRepositoryMock = new Mock<IRepository<Order>>();
        _orderNoteRepositoryMock = new Mock<IRepository<OrderNote>>();
        _mediatorMock = new Mock<IMediator>();
        _orderApprovals = [];
        _orderApprovalRepositoryMock = new Mock<IRepository<OrderApproval>>();
        _orderApprovalRepositoryMock.Setup(c => c.Table).Returns(() => _orderApprovals.AsQueryable());
        _orderRepositoryMock.Setup(c => c.GetByIdAsync(It.IsAny<string>()))
            .Returns<string>(id => Task.FromResult(_orderRepositoryMock.Object.Table.FirstOrDefault(x => x.Id == id)));
        _service = new OrderService(_orderRepositoryMock.Object, _orderNoteRepositoryMock.Object,
            _orderApprovalRepositoryMock.Object, _mediatorMock.Object, new Mock<ILogger<OrderService>>().Object,
            _resourceLockMock.Object);
    }

    private readonly Mock<IResourceLock> _resourceLockMock = NewResourceLock();

    private static Mock<IResourceLock> NewResourceLock()
    {
        var resourceLock = new Mock<IResourceLock>();
        resourceLock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        return resourceLock;
    }

    private void OrderWithDownloads(int downloadCount)
    {
        var order = new Order { Id = "o1", OrderItems = { new OrderItem { Id = "i1", DownloadCount = downloadCount } } };
        _orderRepositoryMock.Setup(c => c.Table).Returns(new List<Order> { order }.AsQueryable());
        _orderRepositoryMock.Setup(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<Order>>(), It.IsAny<CancellationToken>()))
            .Returns<IQueryable<Order>, CancellationToken>((query, _) => Task.FromResult(query.FirstOrDefault()));
    }

    [TestMethod]
    public async Task CountDownload_BelowLimit_WritesOrderItemOnlyUnderLock()
    {
        OrderWithDownloads(2);

        Assert.IsTrue(await _service.CountDownload("i1", 3));

        _resourceLockMock.Verify(x => x.Acquire(new[] { "OrderItemDownload:i1" }, It.IsAny<CancellationToken>()),
            Times.Once);
        _orderRepositoryMock.Verify(c => c.UpdateCollectionFieldItem("o1",
            It.IsAny<Expression<Func<Order, IEnumerable<OrderItem>>>>(),
            It.IsAny<Expression<Func<OrderItem, bool>>>(), It.Is<OrderItem>(x => x.Id == "i1" && x.DownloadCount == 3)),
            Times.Once);
        _orderRepositoryMock.Verify(c => c.UpdateAsync(It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task CountDownload_LimitReached_NotCounted()
    {
        OrderWithDownloads(3);

        Assert.IsFalse(await _service.CountDownload("i1", 3));

        _orderRepositoryMock.Verify(c => c.UpdateCollectionFieldItem(It.IsAny<string>(),
            It.IsAny<Expression<Func<Order, IEnumerable<OrderItem>>>>(),
            It.IsAny<Expression<Func<OrderItem, bool>>>(), It.IsAny<OrderItem>()), Times.Never);
    }

    [TestMethod]
    public async Task CountDownload_Unlimited_Counted()
    {
        OrderWithDownloads(100);

        Assert.IsTrue(await _service.CountDownload("i1", null));
    }

    [TestMethod]
    public async Task CountDownload_UnknownOrderItem_NotCounted()
    {
        OrderWithDownloads(0);

        Assert.IsFalse(await _service.CountDownload("missing", null));
    }

    [TestMethod]
    public async Task InsertOrder_AssignsNextOrderNumber()
    {
        _orderRepositoryMock.Setup(c => c.Table).Returns(new List<Order>().AsQueryable());
        _orderRepositoryMock.Setup(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(41);

        var order = new Order();
        await _service.InsertOrder(order);

        Assert.AreEqual(42, order.OrderNumber);
        _orderRepositoryMock.Verify(c => c.InsertAsync(It.IsAny<Order>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<Order>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task InsertOrder_NoOrdersYet_AssignsFirstOrderNumber()
    {
        _orderRepositoryMock.Setup(c => c.Table).Returns(new List<Order>().AsQueryable());
        _orderRepositoryMock.Setup(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var order = new Order();
        await _service.InsertOrder(order);

        Assert.AreEqual(1, order.OrderNumber);
    }

    [TestMethod]
    public async Task InsertOrder_OrderNumberTakenByAnotherCheckout_ReadsItAgainAndRetries()
    {
        _orderRepositoryMock.Setup(c => c.Table).Returns(new List<Order>().AsQueryable());
        _orderRepositoryMock.SetupSequence(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(41)
            .ReturnsAsync(42);

        var order = new Order();
        _orderRepositoryMock.SetupSequence(c => c.InsertAsync(It.IsAny<Order>()))
            .Throws(new DuplicateKeyGrandException())
            .ReturnsAsync(order);

        await _service.InsertOrder(order);

        Assert.AreEqual(43, order.OrderNumber);
        _orderRepositoryMock.Verify(c => c.InsertAsync(It.IsAny<Order>()), Times.Exactly(2));
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<Order>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task InsertOrder_OrderNumberTakenOnEveryAttempt_ThrowsAndDoesNotNotify()
    {
        _orderRepositoryMock.Setup(c => c.Table).Returns(new List<Order>().AsQueryable());
        _orderRepositoryMock.Setup(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(41);
        _orderRepositoryMock.Setup(c => c.InsertAsync(It.IsAny<Order>()))
            .Throws(new DuplicateKeyGrandException());

        await Assert.ThrowsExactlyAsync<DuplicateKeyGrandException>(async () =>
            await _service.InsertOrder(new Order()));

        _orderRepositoryMock.Verify(c => c.InsertAsync(It.IsAny<Order>()), Times.Exactly(5));
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<Order>>(), default), Times.Never);
    }

    [TestMethod]
    public async Task InsertOrder_NullArguments_ThrowException()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _service.InsertOrder(null!));
    }

    [TestMethod]
    public async Task UpdateOrder_InvokeExpectedMethods()
    {
        await _service.UpdateOrder(new Order());
        _orderRepositoryMock.Verify(c => c.UpdateAsync(It.IsAny<Order>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityUpdated<Order>>(), default), Times.Once);
    }

    [TestMethod]
    public void UpdateOrder_NullArguments_ThrowException()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _service.UpdateOrder(null!));
    }

    [TestMethod]
    public async Task InsertOrderNote_InvokeExpectedMethods()
    {
        await _service.InsertOrderNote(new OrderNote());
        _orderNoteRepositoryMock.Verify(c => c.InsertAsync(It.IsAny<OrderNote>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<OrderNote>>(), default), Times.Once);
    }

    [TestMethod]
    public void InsertOrderNote_NullArguments_ThrowException()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _service.InsertOrderNote(null!));
    }

    [TestMethod]
    public async Task DeleteOrderNote_InvokeExpectedMethods()
    {
        await _service.DeleteOrderNote(new OrderNote());
        _orderNoteRepositoryMock.Verify(c => c.DeleteAsync(It.IsAny<OrderNote>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityDeleted<OrderNote>>(), default), Times.Once);
    }

    [TestMethod]
    public void DeleteOrderNote_NullArguments_ThrowException()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _service.DeleteOrderNote(null!));
    }

    [TestMethod]
    public async Task CancelExpiredOrders_CancelledAfterTheFirstOrder_LeavesTheRestPending()
    {
        var orders = new List<Order> {
            NewExpiredOrder("1"),
            NewExpiredOrder("2")
        };
        _orderRepositoryMock.Setup(c => c.Table).Returns(orders.AsQueryable());
        using var cts = new CancellationTokenSource();
        //the order being cancelled is cancelled completely - the token is not passed into it
        _mediatorMock.Setup(c => c.Send(It.IsAny<CancelOrderCommand>(), CancellationToken.None))
            .Callback(() => cts.Cancel())
            .ReturnsAsync(true);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
            _service.CancelExpiredOrders(DateTime.UtcNow, cts.Token));

        _mediatorMock.Verify(c => c.Send(It.Is<CancelOrderCommand>(x => x.Order != null && x.Order.Id == "1"),
            It.IsAny<CancellationToken>()), Times.Once);
        _mediatorMock.Verify(c => c.Send(It.Is<CancelOrderCommand>(x => x.Order != null && x.Order.Id == "2"),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task CancelExpiredOrders_OneOrderFails_CancelsTheRest()
    {
        _orderRepositoryMock.Setup(c => c.Table)
            .Returns(new List<Order> { NewExpiredOrder("1"), NewExpiredOrder("2") }.AsQueryable());
        _mediatorMock.Setup(c => c.Send(It.Is<CancelOrderCommand>(x => x.Order != null && x.Order.Id == "1"),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new GrandException("Payment method couldn't be loaded"));

        await _service.CancelExpiredOrders(DateTime.UtcNow.AddDays(-7));

        _mediatorMock.Verify(c => c.Send(It.Is<CancelOrderCommand>(x => x.Order != null && x.Order.Id == "2"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task CancelExpiredOrders_CancelledWhileCancellingAnOrder_IsNotSwallowed()
    {
        //the last order: only the catch itself can let the cancellation out, no later token check would
        _orderRepositoryMock.Setup(c => c.Table).Returns(new List<Order> { NewExpiredOrder("1") }.AsQueryable());
        using var cts = new CancellationTokenSource();
        _mediatorMock.Setup(c => c.Send(It.IsAny<CancelOrderCommand>(), It.IsAny<CancellationToken>()))
            .Callback(() => cts.Cancel())
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
            _service.CancelExpiredOrders(DateTime.UtcNow.AddDays(-7), cts.Token));
    }

    [TestMethod]
    public async Task CancelExpiredOrders_OrderWithoutApproval_IsCancelled()
    {
        _orderRepositoryMock.Setup(c => c.Table).Returns(new List<Order> { NewExpiredOrder("1") }.AsQueryable());

        await _service.CancelExpiredOrders(DateTime.UtcNow.AddDays(-7));

        _mediatorMock.Verify(c => c.Send(It.Is<CancelOrderCommand>(x =>
                x.Order != null && x.Order.Id == "1" && x.NotifyCustomer && x.OnlyIfUnpaid),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task CancelExpiredOrders_OrderBoughtOnCredit_IsNotCancelled()
    {
        //its payment is deferred on purpose: it is not an abandoned payment
        var order = NewExpiredOrder("1");
        order.PaymentDueDateUtc = DateTime.UtcNow.AddDays(30);
        _orderRepositoryMock.Setup(c => c.Table).Returns(new List<Order> { order }.AsQueryable());

        await _service.CancelExpiredOrders(DateTime.UtcNow.AddDays(-7));

        _mediatorMock.Verify(c => c.Send(It.IsAny<CancelOrderCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task CancelExpiredOrders_OrderApprovedAfterTheCutoff_IsSkipped()
    {
        _orderRepositoryMock.Setup(c => c.Table).Returns(new List<Order> { NewExpiredOrder("1") }.AsQueryable());
        _orderApprovals.Add(new OrderApproval {
            OrderId = "1", Status = OrderApprovalStatus.Approved, DecidedOnUtc = DateTime.UtcNow.AddDays(-1)
        });

        await _service.CancelExpiredOrders(DateTime.UtcNow.AddDays(-7));

        _mediatorMock.Verify(c => c.Send(It.IsAny<CancelOrderCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task CancelExpiredOrders_OrderApprovedBeforeTheCutoff_IsCancelled()
    {
        _orderRepositoryMock.Setup(c => c.Table).Returns(new List<Order> { NewExpiredOrder("1") }.AsQueryable());
        _orderApprovals.Add(new OrderApproval {
            OrderId = "1", Status = OrderApprovalStatus.Approved, DecidedOnUtc = DateTime.UtcNow.AddDays(-8)
        });

        await _service.CancelExpiredOrders(DateTime.UtcNow.AddDays(-7));

        _mediatorMock.Verify(c => c.Send(It.Is<CancelOrderCommand>(x => x.Order != null && x.Order.Id == "1"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task CancelExpiredOrders_RecentApprovalOfAnotherOrder_DoesNotProtectThisOne()
    {
        _orderRepositoryMock.Setup(c => c.Table)
            .Returns(new List<Order> { NewExpiredOrder("1"), NewExpiredOrder("2") }.AsQueryable());
        _orderApprovals.Add(new OrderApproval {
            OrderId = "2", Status = OrderApprovalStatus.Approved, DecidedOnUtc = DateTime.UtcNow.AddDays(-1)
        });

        await _service.CancelExpiredOrders(DateTime.UtcNow.AddDays(-7));

        _mediatorMock.Verify(c => c.Send(It.Is<CancelOrderCommand>(x => x.Order != null && x.Order.Id == "1"),
            It.IsAny<CancellationToken>()), Times.Once);
        _mediatorMock.Verify(c => c.Send(It.Is<CancelOrderCommand>(x => x.Order != null && x.Order.Id == "2"),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    //the list is read once, and the orders before take time to cancel
    [TestMethod]
    [DataRow("paid")]
    [DataRow("processing")]
    [DataRow("credit")]
    public async Task CancelExpiredOrders_OrderNoLongerExpiredWhenItsTurnComes_IsSkipped(string change)
    {
        var second = NewExpiredOrder("2");
        _orderRepositoryMock.Setup(c => c.Table)
            .Returns(new List<Order> { NewExpiredOrder("1"), second }.AsQueryable());
        _mediatorMock.Setup(c => c.Send(It.Is<CancelOrderCommand>(x => x.Order.Id == "1"),
                It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                if (change == "paid") second.PaymentStatusId = PaymentStatus.Paid;
                if (change == "processing") second.OrderStatusId = (int)OrderStatusSystem.Processing;
                if (change == "credit") second.PaymentDueDateUtc = DateTime.UtcNow.AddDays(30);
            })
            .ReturnsAsync(true);

        await _service.CancelExpiredOrders(DateTime.UtcNow.AddDays(-7));

        _mediatorMock.Verify(c => c.Send(It.Is<CancelOrderCommand>(x => x.Order.Id == "1"),
            It.IsAny<CancellationToken>()), Times.Once);
        _mediatorMock.Verify(c => c.Send(It.Is<CancelOrderCommand>(x => x.Order.Id == "2"),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    private static Order NewExpiredOrder(string id)
    {
        return new Order {
            Id = id,
            CreatedOnUtc = DateTime.UtcNow.AddDays(-10),
            PaymentStatusId = PaymentStatus.Pending,
            OrderStatusId = (int)OrderStatusSystem.Pending,
            ShippingStatusId = ShippingStatus.Pending
        };
    }

    [TestMethod]
    public async Task SearchOrders_PassesPurchaseOrderNumberAndOverdueOnly()
    {
        await _service.SearchOrders(purchaseOrderNumber: "PO-1", overdueOnly: true);

        _mediatorMock.Verify(c => c.Send(It.Is<GetOrderQuery>(q => q.PurchaseOrderNumber == "PO-1" && q.OverdueOnly),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task UpdatePaymentTerms_NewDueDate_RemindersSentAgain()
    {
        var order = new Order {
            Id = "o1",
            PaymentDueDateUtc = new DateTime(2026, 11, 13, 0, 0, 0, DateTimeKind.Utc),
            PaymentReminderSentOnUtc = new DateTime(2026, 11, 10, 6, 0, 0, DateTimeKind.Utc),
            PaymentOverdueNoticeSentOnUtc = new DateTime(2026, 11, 14, 6, 0, 0, DateTimeKind.Utc)
        };
        var dueDate = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        await _service.UpdatePaymentTerms(order, "PO-2", dueDate);

        Assert.AreEqual("PO-2", order.PurchaseOrderNumber);
        Assert.AreEqual(dueDate, order.PaymentDueDateUtc);
        Assert.IsNull(order.PaymentReminderSentOnUtc);
        Assert.IsNull(order.PaymentOverdueNoticeSentOnUtc);
        _orderRepositoryMock.Verify(c => c.UpdateOneAsync(It.IsAny<Expression<Func<Order, bool>>>(),
            It.Is<UpdateBuilder<Order>>(u => u.Fields.Count() == 4)), Times.Once);
        _orderRepositoryMock.Verify(c => c.UpdateAsync(It.IsAny<Order>()), Times.Never);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityUpdated<Order>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task UpdatePaymentTerms_SameDueDateReadInLocalTime_RemindersKept()
    {
        //LiteDB reads a stored date back in local time
        var dueDate = new DateTime(2026, 11, 13, 0, 0, 0, DateTimeKind.Utc);
        var sentOn = new DateTime(2026, 11, 10, 6, 0, 0, DateTimeKind.Utc);
        var order = new Order {
            Id = "o1",
            PaymentDueDateUtc = dueDate.ToLocalTime(),
            PaymentReminderSentOnUtc = sentOn,
            PaymentOverdueNoticeSentOnUtc = sentOn
        };

        await _service.UpdatePaymentTerms(order, "PO-2", dueDate);

        Assert.AreEqual(sentOn, order.PaymentReminderSentOnUtc);
        Assert.AreEqual(sentOn, order.PaymentOverdueNoticeSentOnUtc);
        _orderRepositoryMock.Verify(c => c.UpdateOneAsync(It.IsAny<Expression<Func<Order, bool>>>(),
            It.Is<UpdateBuilder<Order>>(u => u.Fields.Count() == 2)), Times.Once);
    }
}
