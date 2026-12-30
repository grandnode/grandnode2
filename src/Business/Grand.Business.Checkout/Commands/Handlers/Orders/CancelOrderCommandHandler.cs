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
using Microsoft.Extensions.Logging;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class CancelOrderCommandHandler : IRequestHandler<CancelOrderCommand, bool>
{
    private readonly IAuctionService _auctionService;
    private readonly IDiscountService _discountService;
    private readonly IInventoryManageService _inventoryManageService;
    private readonly ILogger<CancelOrderCommandHandler> _logger;
    private readonly IMediator _mediator;
    private readonly IOrderService _orderService;
    private readonly IPaymentService _paymentService;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly IProductReservationService _productReservationService;
    private readonly IProductService _productService;
    private readonly IResourceLock _resourceLock;
    private readonly IShipmentService _shipmentService;

    public CancelOrderCommandHandler(
        IMediator mediator,
        IOrderService orderService,
        IShipmentService shipmentService,
        IProductService productService,
        IInventoryManageService inventoryManageService,
        IProductReservationService productReservationService,
        IAuctionService auctionService,
        IDiscountService discountService,
        IPaymentService paymentService,
        IPaymentTransactionService paymentTransactionService,
        IResourceLock resourceLock,
        ILogger<CancelOrderCommandHandler> logger)
    {
        _resourceLock = resourceLock;
        _mediator = mediator;
        _orderService = orderService;
        _shipmentService = shipmentService;
        _productService = productService;
        _inventoryManageService = inventoryManageService;
        _productReservationService = productReservationService;
        _auctionService = auctionService;
        _discountService = discountService;
        _paymentService = paymentService;
        _paymentTransactionService = paymentTransactionService;
        _logger = logger;
    }

    public async Task<bool> Handle(CancelOrderCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request.Order);

        if (request.Order.OrderStatusId == (int)OrderStatusSystem.Cancelled)
            throw new Exception("Cannot do cancel for order.");

        //two callers cancelling the same order at once (a double click, the scheduled task and the staff) would each
        //give back the stock, the loyalty points and the gift vouchers: the second finds the order cancelled and stops.
        //DeleteOrderCommand takes the same lock, and a deleted order has nothing left to give back either
        await using var _ = await _resourceLock.Acquire([$"OrderCancel:{request.Order.Id}"], cancellationToken);

        var order = await CancelAndCloseThePayment(request, cancellationToken);
        if (order == null)
            return false;

        //the caller goes on with its own copy, which may be from before a payment
        CopyStatus(order, request.Order);

        //add a note
        await _orderService.InsertOrderNote(new OrderNote {
            Note = "Order has been cancelled",
            DisplayToCustomer = false,
            OrderId = order.Id
        });

        //return (add) back redeemed loyalty points
        await _mediator.Send(new ReturnBackRedeemedLoyaltyPointsCommand { Order = order }, cancellationToken);

        //return back the amount taken from gift vouchers
        await _mediator.Send(new ReturnBackRedeemedGiftVouchersCommand { Order = order }, cancellationToken);

        //Adjust inventory
        foreach (var orderItem in order.OrderItems)
        {
            var product = await _productService.GetProductById(orderItem.ProductId);
            //a product deleted meanwhile has no stock to give back
            if (product == null)
                continue;
            await _inventoryManageService.AdjustReserved(product, orderItem.Quantity - orderItem.CancelQty,
                orderItem.Attributes, orderItem.WarehouseId);
        }

        //cancel reservations
        await _productReservationService.CancelReservationsByOrderId(order.Id);

        //cancel bid
        await _auctionService.CancelBidByOrder(order.Id);

        //cancel discount
        await _discountService.CancelDiscount(order.Id);

        //event notification
        await _mediator.Publish(new OrderCancelledEvent(order), cancellationToken);

        return true;
    }

    /// <summary>
    ///     The part of a cancel that a payment must not run into: the stored order is checked, saved as cancelled and
    ///     its payment closed while the payment transaction is locked
    /// </summary>
    /// <returns>The cancelled order as stored, or null when nothing was cancelled</returns>
    private async Task<Order?> CancelAndCloseThePayment(CancelOrderCommand request,
        CancellationToken cancellationToken)
    {
        var paymentTransactionId =
            (await _paymentTransactionService.GetOrderByGuid(request.Order.OrderGuid))?.Id;

        //the lock the payment commands take: a payment arriving now is either recorded first, and read below, or
        //finds the order cancelled and the transaction closed
        await using var _ = paymentTransactionId == null
            ? null
            : await _resourceLock.Acquire([$"PaymentTransaction:{paymentTransactionId}"], cancellationToken);

        var order = await _orderService.GetOrderById(request.Order.Id);
        if (order == null || order.Deleted || order.OrderStatusId == (int)OrderStatusSystem.Cancelled)
            return null;

        var payment = paymentTransactionId == null
            ? null
            : await _paymentTransactionService.GetById(paymentTransactionId);
        if (request.OnlyIfUnpaid && !IsUnpaid(order, payment))
            return null;

        var shipments = await _shipmentService.GetShipmentsByOrder(order.Id);
        if (shipments.Any())
            throw new Exception("Cannot do cancel for order with shipments");

        //update open qty; saved with the status, as a later save of this copy would replace what changed meanwhile
        foreach (var orderItem in order.OrderItems) orderItem.OpenQty = 0;

        //Cancel order
        try
        {
            await _mediator.Send(new SetOrderStatusCommand {
                Order = order,
                Os = OrderStatusSystem.Cancelled,
                NotifyCustomer = request.NotifyCustomer,
                NotifyStoreOwner = request.NotifyStoreOwner
            }, cancellationToken);
        }
        catch (Exception e)
        {
            //once the status is saved the order cannot be cancelled again, so a failed e-mail must not stop the steps
            //that give back the points, the gift vouchers and the stock
            var stored = await _orderService.GetOrderById(order.Id);
            if (stored?.OrderStatusId != (int)OrderStatusSystem.Cancelled)
                throw;

            _logger.LogError(e, "Order {OrderId} is cancelled, but a step after saving its status failed", order.Id);
        }

        //cancel payments
        if (payment != null)
        {
            await CancelPayment(order, payment);
            await CancelUnpaidPayment(order, payment.Id);
        }

        return order;
    }

    private static bool IsUnpaid(Order order, PaymentTransaction? payment)
    {
        return order is {
                   OrderStatusId: (int)OrderStatusSystem.Pending,
                   PaymentStatusId: PaymentStatus.Pending,
                   ShippingStatusId: ShippingStatus.Pending or ShippingStatus.ShippingNotRequired
               } &&
               //a payment is on its transaction before it is on the order
               payment?.TransactionStatus is not (TransactionStatus.Authorized or TransactionStatus.PartialPaid
                   or TransactionStatus.Paid or TransactionStatus.PartiallyRefunded or TransactionStatus.Refunded);
    }

    private static void CopyStatus(Order from, Order to)
    {
        to.OrderStatusId = from.OrderStatusId;
        to.PaymentStatusId = from.PaymentStatusId;
        to.PaidAmount = from.PaidAmount;
        to.PaidDateUtc = from.PaidDateUtc;
        to.CalcLoyaltyPoints = from.CalcLoyaltyPoints;
        foreach (var orderItem in to.OrderItems) orderItem.OpenQty = 0;
    }

    /// <summary>
    ///     The order is already cancelled and saved, so a payment provider that fails (or is uninstalled)
    ///     must not stop the cancellation from completing
    /// </summary>
    private async Task CancelPayment(Order order, PaymentTransaction payment)
    {
        try
        {
            await _paymentService.CancelPayment(payment);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Order {OrderId}: the payment could not be cancelled with {PaymentMethod}", order.Id,
                payment.PaymentMethodSystemName);
            //the provider's message stays in the log only - it may carry gateway details
            await _orderService.InsertOrderNote(new OrderNote {
                Note = $"The payment could not be cancelled with {payment.PaymentMethodSystemName}, cancel it with the payment provider",
                DisplayToCustomer = false,
                OrderId = order.Id
            });
        }
    }

    /// <summary>
    ///     A provider may leave its transaction Pending (a redirect session the customer can still pay, a webhook or IPN
    ///     arriving late), and a Pending transaction can still be marked as paid: whatever the provider, a payment never
    ///     made is closed here. A paid one keeps its status, so it can still be refunded.
    /// </summary>
    private async Task CancelUnpaidPayment(Order order, string paymentTransactionId)
    {
        try
        {
            //the provider may have changed the transaction
            var stored = await _paymentTransactionService.GetById(paymentTransactionId);
            if (stored is not { TransactionStatus: TransactionStatus.Pending })
                return;

            stored.TransactionStatus = TransactionStatus.Canceled;
            await _paymentTransactionService.UpdatePaymentTransaction(stored);
        }
        catch (Exception e)
        {
            //the stock, points and gift vouchers are still to be given back
            _logger.LogError(e, "Order {OrderId}: the payment transaction could not be closed", order.Id);
        }
    }
}
