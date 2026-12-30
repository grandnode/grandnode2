using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;
using Grand.SharedKernel;

namespace Grand.Business.Checkout.Services.Payments;

public class PaymentTransactionService : IPaymentTransactionService
{
    private readonly IMediator _mediator;
    private readonly IRepository<PaymentTransaction> _repositoryPaymentTransaction;
    private readonly IResourceLock _resourceLock;

    public PaymentTransactionService(
        IRepository<PaymentTransaction> repositoryPaymentTransaction,
        IMediator mediator,
        IResourceLock resourceLock)
    {
        _repositoryPaymentTransaction = repositoryPaymentTransaction;
        _mediator = mediator;
        _resourceLock = resourceLock;
    }

    /// <summary>
    ///     Inserts an payment transaction
    /// </summary>
    /// <param name="paymentTransaction">payment transaction</param>
    public virtual async Task InsertPaymentTransaction(PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        await _repositoryPaymentTransaction.InsertAsync(paymentTransaction);

        //event notification
        await _mediator.EntityInserted(paymentTransaction);
    }

    /// <summary>
    ///     Update an payment transaction
    /// </summary>
    /// <param name="paymentTransaction">payment transaction</param>
    public virtual async Task UpdatePaymentTransaction(PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        await _repositoryPaymentTransaction.UpdateAsync(paymentTransaction);

        //event notification
        await _mediator.EntityUpdated(paymentTransaction);
    }

    /// <summary>
    ///     Delete an payment transaction; only one left behind by an abandoned checkout
    ///     (see <see cref="CanDeletePaymentTransactionQuery" />)
    /// </summary>
    /// <param name="paymentTransaction">payment transaction</param>
    public virtual async Task DeletePaymentTransaction(PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        if (!await _mediator.Send(new CanDeletePaymentTransactionQuery { PaymentTransaction = paymentTransaction }))
            throw new GrandException("Only a payment transaction left behind by an abandoned checkout can be deleted");

        await _repositoryPaymentTransaction.DeleteAsync(paymentTransaction);

        //event notification
        await _mediator.EntityDeleted(paymentTransaction);
    }

    /// <summary>
    ///     Gets an payment transaction
    /// </summary>
    /// <param name="id">The identifier</param>
    /// <returns>PaymentTransaction</returns>
    public virtual Task<PaymentTransaction?> GetById(string id)
    {
        return _repositoryPaymentTransaction.GetByIdAsync(id);
    }

    /// <summary>
    ///     Gets an payment transactions for order Ident
    /// </summary>
    /// <param name="orderCode">The order code</param>
    /// <returns>PaymentTransaction</returns>
    public virtual async Task<IList<PaymentTransaction>> GetByOrderCode(string orderCode)
    {
        return await _repositoryPaymentTransaction.ToListAsync(
            _repositoryPaymentTransaction.Table.Where(x => x.OrderCode == orderCode));
    }

    /// <summary>
    ///     Gets an payment transactions for order guid
    /// </summary>
    /// <param name="orderGuid">The order guid</param>
    /// <returns>PaymentTransaction</returns>
    public virtual async Task<PaymentTransaction?> GetOrderByGuid(Guid orderGuid)
    {
        return await _repositoryPaymentTransaction.FirstOrDefaultAsync(
            _repositoryPaymentTransaction.Table.Where(x => x.OrderGuid == orderGuid));
    }

    /// <summary>
    ///     Get an payment transactions by authorization transaction ID and payment method system name
    /// </summary>
    /// <param name="authorizationTransactionId">Authorization transaction ID</param>
    /// <param name="paymentMethodSystemName">Payment method system name</param>
    /// <returns>Order</returns>
    public virtual async Task<IList<PaymentTransaction>> GetByAuthorizationTransactionIdAndPaymentMethod(
        string authorizationTransactionId, string paymentMethodSystemName)
    {
        var query = from p in _repositoryPaymentTransaction.Table
            select p;

        if (!string.IsNullOrEmpty(authorizationTransactionId))
            query = query.Where(c => c.AuthorizationTransactionId == authorizationTransactionId);

        if (!string.IsNullOrEmpty(paymentMethodSystemName))
            query = query.Where(c => c.PaymentMethodSystemName == paymentMethodSystemName);

        return await _repositoryPaymentTransaction.ToListAsync(query);
    }

    /// <summary>
    ///     Search payment transactions
    /// </summary>
    /// <param name="orderGuid">Order ident by guid</param>
    /// <param name="storeId">Store ident</param>
    /// <param name="customerEmail">Customer email</param>
    /// <param name="ts">Transaction status</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <param name="createdFromUtc">Created date from (UTC); null to load all records</param>
    /// <param name="createdToUtc">Created date to (UTC); null to load all records</param>
    /// <returns>Page list payment transaction</returns>
    public virtual async Task<IPagedList<PaymentTransaction>> SearchPaymentTransactions(
        Guid? orderGuid = null,
        string storeId = "",
        string customerEmail = "",
        TransactionStatus? ts = null,
        int pageIndex = 0, int pageSize = int.MaxValue,
        DateTime? createdFromUtc = null,
        DateTime? createdToUtc = null)
    {
        var model = new GetPaymentTransactionQuery {
            CreatedFromUtc = createdFromUtc,
            CreatedToUtc = createdToUtc,
            PageIndex = pageIndex,
            PageSize = pageSize,
            OrderGuid = orderGuid,
            CustomerEmail = customerEmail,
            StoreId = storeId,
            Ts = ts
        };

        return await _mediator.Send(model);
    }

    /// <summary>
    ///     Set payment error for transaction
    /// </summary>
    public virtual async Task SetError(string paymentTransactionId, List<string> errors)
    {
        await _repositoryPaymentTransaction.UpdateField(paymentTransactionId, x => x.Errors, errors);
    }

    /// <summary>
    ///     Blocks capture, refund and void of the transaction until its payment is checked at the gateway
    /// </summary>
    public virtual async Task RequireGatewayCheck(string paymentTransactionId)
    {
        await _repositoryPaymentTransaction.UpdateField(paymentTransactionId, x => x.GatewayCheckRequired, true);
    }

    /// <summary>
    ///     Sets the amount and currency rate of the order's payment transaction to the order's after the order was edited
    /// </summary>
    /// <param name="order">The edited order</param>
    public virtual async Task SyncAmountWithOrder(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        //an authorized amount is what the gateway holds, and a capture cannot take more
        var paymentTransaction = await GetOrderByGuid(order.OrderGuid);
        if (paymentTransaction is not { TransactionStatus: TransactionStatus.Pending })
            return;

        //a payment is marked paid under the same lock: it reads the amount written here, or this write finds it paid
        await using (await _resourceLock.Acquire([$"PaymentTransaction:{paymentTransaction.Id}"]))
        {
            var stored = await GetById(paymentTransaction.Id);
            if (stored is not { TransactionStatus: TransactionStatus.Pending })
                return;
            if (stored.TransactionAmount == order.OrderTotal && stored.CurrencyRate == order.CurrencyRate)
                return;

            //the status filter keeps a payment recorded without the lock from taking the new amount
            await _repositoryPaymentTransaction.UpdateOneAsync(
                x => x.Id == stored.Id && x.TransactionStatus == TransactionStatus.Pending,
                UpdateBuilder<PaymentTransaction>.Create()
                    .Set(x => x.TransactionAmount, order.OrderTotal)
                    .Set(x => x.CurrencyRate, order.CurrencyRate));
        }
    }
}