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

namespace Grand.Business.Checkout.Tests.Services.Payments;

[TestClass]
public class PaymentTransactionServiceTests
{
    private Mock<IMediator> _mediatorMock;
    private Mock<IRepository<PaymentTransaction>> _repositoryMock;
    private PaymentTransactionService _service;

    public PaymentTransactionServiceTests()
    {
        _repositoryMock = new Mock<IRepository<PaymentTransaction>>();
        _mediatorMock = new Mock<IMediator>();
        _service = new PaymentTransactionService(_repositoryMock.Object, _mediatorMock.Object);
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

    private PaymentTransaction TransactionOfOrder(Order order, TransactionStatus status, double amount)
    {
        var transaction = new PaymentTransaction {
            Id = "t1", OrderGuid = order.OrderGuid, TransactionStatus = status, TransactionAmount = amount
        };
        _repositoryMock.Setup(c => c.Table).Returns(new List<PaymentTransaction> { transaction }.AsQueryable());
        _repositoryMock.Setup(c => c.FirstOrDefaultAsync(It.IsAny<IQueryable<PaymentTransaction>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);
        return transaction;
    }

    private void VerifyAmountWrites(Times times, string? id = null, double? amount = null)
    {
        _repositoryMock.Verify(c => c.UpdateField(id ?? It.IsAny<string>(),
            It.IsAny<System.Linq.Expressions.Expression<Func<PaymentTransaction, double>>>(),
            amount ?? It.IsAny<double>()), times);
    }

    [TestMethod]
    [DataRow(TransactionStatus.Pending)]
    [DataRow(TransactionStatus.Authorized)]
    public async Task SyncAmountWithOrder_OpenTransaction_TakesTheOrderTotal(TransactionStatus status)
    {
        var order = new Order { OrderGuid = Guid.NewGuid(), OrderTotal = 60 };
        TransactionOfOrder(order, status, 100);

        await _service.SyncAmountWithOrder(order);

        VerifyAmountWrites(Times.Once(), "t1", 60);
    }

    [TestMethod]
    [DataRow(TransactionStatus.PartialPaid)]
    [DataRow(TransactionStatus.Paid)]
    [DataRow(TransactionStatus.PartiallyRefunded)]
    [DataRow(TransactionStatus.Refunded)]
    [DataRow(TransactionStatus.Voided)]
    [DataRow(TransactionStatus.Canceled)]
    public async Task SyncAmountWithOrder_MoneyMovedOrEnded_LeavesTheTransaction(TransactionStatus status)
    {
        var order = new Order { OrderGuid = Guid.NewGuid(), OrderTotal = 60 };
        TransactionOfOrder(order, status, 100);

        await _service.SyncAmountWithOrder(order);

        VerifyAmountWrites(Times.Never());
    }

    [TestMethod]
    public async Task SyncAmountWithOrder_SameAmount_WritesNothing()
    {
        var order = new Order { OrderGuid = Guid.NewGuid(), OrderTotal = 100 };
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