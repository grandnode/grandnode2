using Grand.Business.Checkout.Services.Payments;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Data;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Grand.SharedKernel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Linq.Expressions;

namespace Grand.Business.Checkout.Tests.Services.Payments;

[TestClass]
public class PaymentTransactionServiceTests
{
    private Mock<IMediator> _mediatorMock;
    private Mock<IRepository<PaymentTransaction>> _repositoryMock;
    private Mock<IResourceLock> _resourceLockMock;
    private PaymentTransactionService _service;

    public PaymentTransactionServiceTests()
    {
        _repositoryMock = new Mock<IRepository<PaymentTransaction>>();
        _mediatorMock = new Mock<IMediator>();
        _resourceLockMock = new Mock<IResourceLock>();
        _resourceLockMock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        _service = new PaymentTransactionService(_repositoryMock.Object, _mediatorMock.Object,
            _resourceLockMock.Object);
    }

    [TestMethod]
    public async Task InsertPaymentTransaction_InvokeExpectedMethods()
    {
        await _service.InsertPaymentTransaction(new PaymentTransaction());
        _repositoryMock.Verify(c => c.InsertAsync(It.IsAny<PaymentTransaction>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<PaymentTransaction>>(), default), Times.Once);
    }

    [TestMethod]
    public void InsertPaymentTransaction_NullArgument_ThrowException()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _service.InsertPaymentTransaction(null!));
    }

    [TestMethod]
    public async Task UpdatePaymentTransaction_InvokeExpectedMethods()
    {
        await _service.UpdatePaymentTransaction(new PaymentTransaction());
        _repositoryMock.Verify(c => c.UpdateAsync(It.IsAny<PaymentTransaction>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityUpdated<PaymentTransaction>>(), default), Times.Once);
    }

    [TestMethod]
    public void UpdatePaymentTransaction_NullArgument_ThrowException()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _service.UpdatePaymentTransaction(null!));
    }

    [TestMethod]
    public async Task DeletePaymentTransaction_InvokeExpectedMethods()
    {
        _mediatorMock.Setup(c => c.Send(It.IsAny<CanDeletePaymentTransactionQuery>(), default)).ReturnsAsync(true);
        await _service.DeletePaymentTransaction(new PaymentTransaction());
        _repositoryMock.Verify(c => c.DeleteAsync(It.IsAny<PaymentTransaction>()), Times.Once);
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityDeleted<PaymentTransaction>>(), default), Times.Once);
    }

    [TestMethod]
    public async Task DeletePaymentTransaction_NotAbandoned_ThrowsAndKeepsIt()
    {
        _mediatorMock.Setup(c => c.Send(It.IsAny<CanDeletePaymentTransactionQuery>(), default)).ReturnsAsync(false);

        await Assert.ThrowsExactlyAsync<GrandException>(() => _service.DeletePaymentTransaction(new PaymentTransaction()));
        _repositoryMock.Verify(c => c.DeleteAsync(It.IsAny<PaymentTransaction>()), Times.Never);
    }

    [TestMethod]
    public void DeletePaymentTransaction_NullArgument_ThrowException()
    {
        Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await _service.DeletePaymentTransaction(null!));
    }

    private PaymentTransaction TransactionOfOrder(Order order, TransactionStatus status, double amount,
        double currencyRate = 1)
    {
        var transaction = new PaymentTransaction {
            Id = "t1", OrderGuid = order.OrderGuid, TransactionStatus = status, TransactionAmount = amount,
            CurrencyRate = currencyRate
        };
        _repositoryMock.Setup(c => c.Table).Returns(new List<PaymentTransaction> { transaction }.AsQueryable());
        _repositoryMock.Setup(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<PaymentTransaction>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);
        _repositoryMock.Setup(c => c.GetByIdAsync("t1")).ReturnsAsync(transaction);
        return transaction;
    }

    private void VerifyAmountWrites(Times times)
    {
        _repositoryMock.Verify(c => c.UpdateOneAsync(It.IsAny<Expression<Func<PaymentTransaction, bool>>>(),
            It.IsAny<UpdateBuilder<PaymentTransaction>>()), times);
    }

    [TestMethod]
    public async Task SyncAmountWithOrder_PendingTransaction_TakesTheOrderTotalAndRateUnderTheLock()
    {
        var order = new Order { OrderGuid = Guid.NewGuid(), OrderTotal = 60, CurrencyRate = 4.3 };
        TransactionOfOrder(order, TransactionStatus.Pending, 100, 4.0);
        Expression<Func<PaymentTransaction, bool>>? filter = null;
        UpdateBuilder<PaymentTransaction>? update = null;
        _repositoryMock.Setup(c => c.UpdateOneAsync(It.IsAny<Expression<Func<PaymentTransaction, bool>>>(),
                It.IsAny<UpdateBuilder<PaymentTransaction>>()))
            .Callback((Expression<Func<PaymentTransaction, bool>> f, UpdateBuilder<PaymentTransaction> u) =>
            {
                filter = f;
                update = u;
            });

        await _service.SyncAmountWithOrder(order);

        _resourceLockMock.Verify(c => c.Acquire(new[] { "PaymentTransaction:t1" }, It.IsAny<CancellationToken>()),
            Times.Once);
        CollectionAssert.AreEqual(new object[] { 60.0, 4.3 }, update!.ExpressionFields.Select(f => f.Value).ToList());
        var matches = filter!.Compile();
        Assert.IsTrue(matches(new PaymentTransaction { Id = "t1", TransactionStatus = TransactionStatus.Pending }));
        Assert.IsFalse(matches(new PaymentTransaction { Id = "t1", TransactionStatus = TransactionStatus.Paid }));
    }

    [TestMethod]
    [DataRow(TransactionStatus.Authorized)]
    [DataRow(TransactionStatus.PartialPaid)]
    [DataRow(TransactionStatus.Paid)]
    [DataRow(TransactionStatus.PartiallyRefunded)]
    [DataRow(TransactionStatus.Refunded)]
    [DataRow(TransactionStatus.Voided)]
    [DataRow(TransactionStatus.Canceled)]
    public async Task SyncAmountWithOrder_AuthorizedMoneyMovedOrEnded_LeavesTheTransaction(TransactionStatus status)
    {
        var order = new Order { OrderGuid = Guid.NewGuid(), OrderTotal = 60, CurrencyRate = 1 };
        TransactionOfOrder(order, status, 100);

        await _service.SyncAmountWithOrder(order);

        VerifyAmountWrites(Times.Never());
    }

    //read pending, then paid by a gateway event before the lock was taken
    [TestMethod]
    public async Task SyncAmountWithOrder_PaidBeforeTheLock_LeavesTheTransaction()
    {
        var order = new Order { OrderGuid = Guid.NewGuid(), OrderTotal = 60, CurrencyRate = 1 };
        TransactionOfOrder(order, TransactionStatus.Pending, 100);
        _repositoryMock.Setup(c => c.GetByIdAsync("t1")).ReturnsAsync(new PaymentTransaction {
            Id = "t1", TransactionStatus = TransactionStatus.Paid, TransactionAmount = 100, PaidAmount = 100
        });

        await _service.SyncAmountWithOrder(order);

        VerifyAmountWrites(Times.Never());
    }

    [TestMethod]
    public async Task SyncAmountWithOrder_OnlyTheRateChanged_WritesIt()
    {
        var order = new Order { OrderGuid = Guid.NewGuid(), OrderTotal = 100, CurrencyRate = 4.3 };
        TransactionOfOrder(order, TransactionStatus.Pending, 100, 4.0);

        await _service.SyncAmountWithOrder(order);

        VerifyAmountWrites(Times.Once());
    }

    [TestMethod]
    public async Task SyncAmountWithOrder_SameAmountAndRate_WritesNothing()
    {
        var order = new Order { OrderGuid = Guid.NewGuid(), OrderTotal = 100, CurrencyRate = 1 };
        TransactionOfOrder(order, TransactionStatus.Pending, 100);

        await _service.SyncAmountWithOrder(order);

        VerifyAmountWrites(Times.Never());
    }

    [TestMethod]
    public async Task SyncAmountWithOrder_OrderWithoutTransaction_DoesNothing()
    {
        _repositoryMock.Setup(c => c.Table).Returns(new List<PaymentTransaction>().AsQueryable());

        await _service.SyncAmountWithOrder(new Order { OrderGuid = Guid.NewGuid(), OrderTotal = 60 });

        VerifyAmountWrites(Times.Never());
    }
}
