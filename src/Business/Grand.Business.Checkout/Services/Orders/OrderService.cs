using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;
using Grand.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Checkout.Services.Orders;

/// <summary>
///     Order service
/// </summary>
public class OrderService : IOrderService
{
    #region Ctor

    /// <summary>
    ///     Ctor
    /// </summary>
    /// <param name="orderRepository">Order repository</param>
    /// <param name="orderNoteRepository">Order note repository</param>
    /// <param name="orderApprovalRepository">Order approval repository</param>
    /// <param name="mediator">Mediator</param>
    /// <param name="logger">Logger</param>
    /// <param name="resourceLock">Resource lock</param>
    public OrderService(IRepository<Order> orderRepository,
        IRepository<OrderNote> orderNoteRepository,
        IRepository<OrderApproval> orderApprovalRepository,
        IMediator mediator,
        ILogger<OrderService> logger,
        IResourceLock resourceLock
    )
    {
        _orderRepository = orderRepository;
        _orderNoteRepository = orderNoteRepository;
        _orderApprovalRepository = orderApprovalRepository;
        _mediator = mediator;
        _logger = logger;
        _resourceLock = resourceLock;
    }

    #endregion

    #region Fields

    /// <summary>
    ///     How many times an order insert is retried when another checkout took the same order number
    /// </summary>
    private const int OrderNumberAttempts = 5;

    private readonly IRepository<Order> _orderRepository;
    private readonly IRepository<OrderNote> _orderNoteRepository;
    private readonly IRepository<OrderApproval> _orderApprovalRepository;
    private readonly IMediator _mediator;
    private readonly ILogger<OrderService> _logger;
    private readonly IResourceLock _resourceLock;

    #endregion

    #region Methods

    #region Orders

    /// <summary>
    ///     Gets an order
    /// </summary>
    /// <param name="orderId">The order identifier</param>
    /// <returns>Order</returns>
    public virtual Task<Order?> GetOrderById(string? orderId)
    {
        return _orderRepository.GetByIdAsync(orderId);
    }


    /// <summary>
    ///     Gets an order
    /// </summary>
    /// <param name="orderItemId">The order item identifier</param>
    /// <returns>Order</returns>
    public virtual async Task<Order?> GetOrderByOrderItemId(string orderItemId)
    {
        var query = from o in _orderRepository.Table
            where o.OrderItems.Any(x => x.Id == orderItemId)
            select o;

        return await _orderRepository.FirstOrDefaultAsync(query);
    }

    /// <summary>
    ///     Gets an order
    /// </summary>
    /// <param name="orderNumber">The order number</param>
    /// <returns>Order</returns>
    public virtual async Task<Order?> GetOrderByNumber(int orderNumber)
    {
        return await _orderRepository.FirstOrDefaultAsync(
            _orderRepository.Table.Where(x => x.OrderNumber == orderNumber));
    }

    /// <summary>
    ///     Gets orders by code
    /// </summary>
    /// <param name="code">The order code</param>
    /// <returns>Order</returns>
    public virtual async Task<IList<Order>> GetOrdersByCode(string? code)
    {
        if (string.IsNullOrEmpty(code))
            return new List<Order>();

        return await _orderRepository.ToListAsync(
            _orderRepository.Table.Where(x => x.Code == code.ToUpperInvariant()));
    }


    /// <summary>
    ///     Get orders by identifiers
    /// </summary>
    /// <param name="orderIds">Order identifiers</param>
    /// <returns>Order</returns>
    public virtual async Task<IList<Order>> GetOrdersByIds(string[] orderIds)
    {
        if (orderIds == null || orderIds.Length == 0)
            return new List<Order>();

        var query = from o in _orderRepository.Table
            where orderIds.Contains(o.Id)
            select o;
        var orders = await _orderRepository.ToListAsync(query);
        //sort by passed identifiers
        return orderIds.Select(id => orders.FirstOrDefault(order => order.Id == id))
            .OfType<Order>()
            .ToList();
    }

    /// <summary>
    ///     Gets an order
    /// </summary>
    /// <param name="orderGuid">The order identifier</param>
    /// <returns>Order</returns>
    public virtual async Task<Order?> GetOrderByGuid(Guid orderGuid)
    {
        var query = from o in _orderRepository.Table
            where o.OrderGuid == orderGuid
            select o;
        return await _orderRepository.FirstOrDefaultAsync(query);
    }

    /// <summary>
    ///     Search orders
    /// </summary>
    /// <param name="storeId">Store identifier; 0 to load all orders</param>
    /// <param name="vendorId">Vendor identifier; null to load all orders</param>
    /// <param name="customerId">Customer identifier; 0 to load all orders</param>
    /// <param name="productId">Product identifier which was purchased in an order; 0 to load all orders</param>
    /// <param name="affiliateId">Affiliate identifier; 0 to load all orders</param>
    /// <param name="warehouseId">
    ///     Warehouse identifier, only orders with products from a specified warehouse will be loaded; 0
    ///     to load all orders
    /// </param>
    /// <param name="billingCountryId">Billing country identifier; 0 to load all orders</param>
    /// <param name="ownerId">Owner identifier</param>
    /// <param name="salesEmployeeId">Sales employee identifier</param>
    /// <param name="paymentMethodSystemName">Payment method system name; null to load all records</param>
    /// <param name="createdFromUtc">Created date from (UTC); null to load all records</param>
    /// <param name="createdToUtc">Created date to (UTC); null to load all records</param>
    /// <param name="os">Order status; null to load all orders</param>
    /// <param name="ps">Order payment status; null to load all orders</param>
    /// <param name="ss">Order shipment status; null to load all orders</param>
    /// <param name="billingEmail">Billing email. Leave empty to load all records.</param>
    /// <param name="billingLastName"></param>
    /// <param name="orderGuid">
    ///     Search by order GUID (Global unique identifier) or part of GUID. Leave empty to load all
    ///     orders.
    /// </param>
    /// <param name="orderCode"></param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <param name="orderTagId">Order tag identifier</param>
    /// <returns>Orders</returns>
    public virtual async Task<IPagedList<Order>> SearchOrders(string? storeId = "",
        string? vendorId = "", string? customerId = "",
        string? productId = "", string? affiliateId = "", string? warehouseId = "",
        string? billingCountryId = "", string? ownerId = "", string? salesEmployeeId = "",
        string? paymentMethodSystemName = null,
        DateTime? createdFromUtc = null, DateTime? createdToUtc = null,
        int? os = null, PaymentStatus? ps = null, ShippingStatus? ss = null,
        string? billingEmail = null, string? billingLastName = "", string? orderGuid = null,
        string? orderCode = null, int pageIndex = 0, int pageSize = int.MaxValue, string? orderTagId = "",
        string? purchaseOrderNumber = null, bool overdueOnly = false)
    {
        var queryModel = new GetOrderQuery {
            AffiliateId = affiliateId ?? "",
            BillingCountryId = billingCountryId ?? "",
            BillingEmail = billingEmail,
            BillingLastName = billingLastName ?? "",
            CreatedFromUtc = createdFromUtc,
            CreatedToUtc = createdToUtc,
            CustomerId = customerId ?? "",
            OrderGuid = orderGuid,
            OrderCode = orderCode,
            Os = os,
            PageIndex = pageIndex,
            PageSize = pageSize,
            PaymentMethodSystemName = paymentMethodSystemName,
            ProductId = productId ?? "",
            Ps = ps,
            Ss = ss,
            StoreId = storeId ?? "",
            VendorId = vendorId ?? "",
            WarehouseId = warehouseId ?? "",
            OrderTagId = orderTagId ?? "",
            OwnerId = ownerId ?? "",
            SalesEmployeeId = salesEmployeeId ?? "",
            PurchaseOrderNumber = purchaseOrderNumber,
            OverdueOnly = overdueOnly
        };
        return await _mediator.Send(queryModel);
    }

    /// <summary>
    ///     Inserts an order
    /// </summary>
    /// <param name="order">Order</param>
    public virtual async Task InsertOrder(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        //the order number is taken from the collection itself, so two concurrent checkouts can read the same
        //value - the unique index on OrderNumber rejects the loser and the number is read again
        for (var attempt = 1;; attempt++)
        {
            var lastOrderNumber = await _orderRepository.FirstOrDefaultAsync(
                _orderRepository.Table.OrderByDescending(x => x.OrderNumber).Select(x => x.OrderNumber));
            order.OrderNumber = lastOrderNumber + 1;

            try
            {
                await _orderRepository.InsertAsync(order);
                break;
            }
            catch (DuplicateKeyGrandException) when (attempt < OrderNumberAttempts)
            {
            }
        }

        //event notification
        await _mediator.EntityInserted(order);
    }

    /// <summary>
    ///     Updates the order
    /// </summary>
    /// <param name="order">The order</param>
    public virtual async Task UpdateOrder(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        await _orderRepository.UpdateAsync(order);

        //event notification
        await _mediator.EntityUpdated(order);
    }

    /// <summary>
    ///     Records that the order's cancellation has started; saves nothing else of the order
    /// </summary>
    /// <param name="order">The order</param>
    public virtual async Task StartCancellation(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        order.CancellationStartedOnUtc = DateTime.UtcNow;
        await _orderRepository.UpdateField(order.Id, x => x.CancellationStartedOnUtc, order.CancellationStartedOnUtc);
    }

    public virtual async Task<bool> CountDownload(string orderItemId, int? maxNumberOfDownloads)
    {
        ArgumentException.ThrowIfNullOrEmpty(orderItemId);

        await using var _ = await _resourceLock.Acquire([$"{nameof(OrderItem)}Download:{orderItemId}"]);

        var order = await GetOrderByOrderItemId(orderItemId);
        var orderItem = order?.OrderItems.FirstOrDefault(x => x.Id == orderItemId);
        if (order == null || orderItem == null || orderItem.DownloadCount >= maxNumberOfDownloads)
            return false;

        //only the order item is written, so changes made to the rest of the order meanwhile are kept
        orderItem.DownloadCount++;
        await _orderRepository.UpdateCollectionFieldItem(order.Id, x => x.OrderItems, x => x.Id == orderItemId,
            orderItem);
        return true;
    }

    /// <summary>
    ///     Updates the purchase order number and the payment due date of an order
    /// </summary>
    /// <param name="order">The order</param>
    /// <param name="purchaseOrderNumber">Purchase order number</param>
    /// <param name="paymentDueDateUtc">Payment due date (a calendar day, UTC), or null when the order is paid at once</param>
    public virtual async Task UpdatePaymentTerms(Order order, string? purchaseOrderNumber, DateTime? paymentDueDateUtc)
    {
        ArgumentNullException.ThrowIfNull(order);

        //only these fields: a payment or a reminder saved meanwhile must not be overwritten
        var update = UpdateBuilder<Order>.Create()
            .Set(x => x.PurchaseOrderNumber, purchaseOrderNumber)
            .Set(x => x.PaymentDueDateUtc, paymentDueDateUtc);

        //a new due date is a new term: the customer is reminded of it and told when it passes. Compared in UTC,
        //because LiteDB reads a stored date back in local time
        if (order.PaymentDueDateUtc?.ToUniversalTime() != paymentDueDateUtc?.ToUniversalTime())
        {
            update.Set(x => x.PaymentReminderSentOnUtc, null).Set(x => x.PaymentOverdueNoticeSentOnUtc, null);
            order.PaymentReminderSentOnUtc = null;
            order.PaymentOverdueNoticeSentOnUtc = null;
        }

        order.PurchaseOrderNumber = purchaseOrderNumber;
        order.PaymentDueDateUtc = paymentDueDateUtc;
        await _orderRepository.UpdateOneAsync(x => x.Id == order.Id, update);

        //event notification
        await _mediator.EntityUpdated(order);
    }

    /// <summary>
    ///     Cancel UnPaid Orders and has pending status
    /// </summary>
    /// <param name="expirationDateUtc">
    ///     Date at which all unPaid orders and has pending status Would be Canceled; for an approved order the
    ///     approval date counts instead of the creation date
    /// </param>
    /// <param name="cancellationToken">Checked between orders - an order is always cancelled completely</param>
    public async Task CancelExpiredOrders(DateTime expirationDateUtc, CancellationToken cancellationToken = default)
    {
        var orders = _orderRepository.Table
            //an order bought on credit is unpaid on purpose until its due date, not an abandoned payment
            .Where(o => o.CreatedOnUtc < expirationDateUtc && o.PaymentStatusId == PaymentStatus.Pending &&
                        o.PaymentDueDateUtc == null &&
                        o.OrderStatusId == (int)OrderStatusSystem.Pending &&
                        (o.ShippingStatusId == ShippingStatus.Pending
                         || o.ShippingStatusId == ShippingStatus.ShippingNotRequired))
            .ToList();

        //an approved order was held in status Awaiting approval until the decision,
        //so its payment window starts at the approval, not at the placement
        var orderIds = orders.Select(o => o.Id).ToList();
        var approvedRecently = orderIds.Count > 0
            ? _orderApprovalRepository.Table
                .Where(a => a.OrderId != null && orderIds.Contains(a.OrderId) && a.Status == OrderApprovalStatus.Approved &&
                            a.DecidedOnUtc >= expirationDateUtc)
                .Select(a => a.OrderId)
                .ToList()
            : [];

        foreach (var order in orders.Where(o => !approvedRecently.Contains(o.Id)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await _mediator.Send(new CancelOrderCommand { Order = order, NotifyCustomer = true });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e)
            {
                //one order that cannot be cancelled must not stop the rest
                _logger.LogError(e, "Expired order {OrderId} could not be cancelled", order.Id);
            }
        }
    }

    #endregion

    #region Orders items

    /// <summary>
    ///     Gets an item
    /// </summary>
    /// <param name="orderItemGuid">Order identifier</param>
    /// <returns>Order item</returns>
    public virtual async Task<OrderItem?> GetOrderItemByGuid(Guid orderItemGuid)
    {
        var query = from order in _orderRepository.Table
            from orderItem in order.OrderItems
            select orderItem;

        query = from orderItem in query
            where orderItem.OrderItemGuid == orderItemGuid
            select orderItem;

        return await _orderRepository.FirstOrDefaultAsync(query);
    }

    #endregion

    #region Orders notes

    /// <summary>
    ///     Deletes an order note
    /// </summary>
    /// <param name="orderNote">The order note</param>
    public virtual async Task DeleteOrderNote(OrderNote orderNote)
    {
        ArgumentNullException.ThrowIfNull(orderNote);

        await _orderNoteRepository.DeleteAsync(orderNote);

        //event notification
        await _mediator.EntityDeleted(orderNote);
    }

    /// <summary>
    ///     Deletes an order note
    /// </summary>
    /// <param name="orderNote">The order note</param>
    public virtual async Task InsertOrderNote(OrderNote orderNote)
    {
        ArgumentNullException.ThrowIfNull(orderNote);

        await _orderNoteRepository.InsertAsync(orderNote);

        //event notification
        await _mediator.EntityInserted(orderNote);
    }

    public virtual async Task<IList<OrderNote>> GetOrderNotes(string orderId)
    {
        var query = from orderNote in _orderNoteRepository.Table
            where orderNote.OrderId == orderId
            orderby orderNote.CreatedOnUtc descending
            select orderNote;

        return await _orderNoteRepository.ToListAsync(query);
    }

    /// <summary>
    ///     Get order note by id
    /// </summary>
    /// <param name="orderNoteId">Order note identifier</param>
    /// <returns>OrderNote</returns>
    public virtual async Task<OrderNote?> GetOrderNote(string orderNoteId)
    {
        return await _orderNoteRepository.FirstOrDefaultAsync(
            _orderNoteRepository.Table.Where(x => x.Id == orderNoteId));
    }

    #endregion

    #endregion
}