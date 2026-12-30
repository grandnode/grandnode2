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
        var stored = await _orderService.GetOrderById(request.Order.Id);
        if (stored != null && (stored.Deleted || stored.OrderStatusId == (int)OrderStatusSystem.Cancelled))
            return false;

        var shipments = await _shipmentService.GetShipmentsByOrder(request.Order.Id);
        if (shipments.Any())
            throw new Exception("Cannot do cancel for order with shipments");

        //Cancel order
        try
        {
            await _mediator.Send(new SetOrderStatusCommand {
                Order = request.Order,
                Os = OrderStatusSystem.Cancelled,
                NotifyCustomer = request.NotifyCustomer,
                NotifyStoreOwner = request.NotifyStoreOwner
            }, cancellationToken);
        }
        catch (Exception e)
        {
            //once the status is saved the order cannot be cancelled again, so a failed e-mail must not stop the steps
            //below that give back the points, the gift vouchers and the stock
            stored = await _orderService.GetOrderById(request.Order.Id);
            if (stored?.OrderStatusId != (int)OrderStatusSystem.Cancelled)
                throw;

            _logger.LogError(e, "Order {OrderId} is cancelled, but a step after saving its status failed",
                request.Order.Id);
        }

        //add a note
        await _orderService.InsertOrderNote(new OrderNote {
            Note = "Order has been cancelled",
            DisplayToCustomer = false,
            OrderId = request.Order.Id
        });

        //return (add) back redeemed loyalty points
        await _mediator.Send(new ReturnBackRedeemedLoyaltyPointsCommand { Order = request.Order }, cancellationToken);

        //return back the amount taken from gift vouchers
        await _mediator.Send(new ReturnBackRedeemedGiftVouchersCommand { Order = request.Order }, cancellationToken);

        //Adjust inventory
        foreach (var orderItem in request.Order.OrderItems)
        {
            var product = await _productService.GetProductById(orderItem.ProductId);
            //a product deleted meanwhile has no stock to give back
            if (product == null)
                continue;
            await _inventoryManageService.AdjustReserved(product, orderItem.Quantity - orderItem.CancelQty,
                orderItem.Attributes, orderItem.WarehouseId);
        }

        //update open qty
        foreach (var orderItem in request.Order.OrderItems) orderItem.OpenQty = 0;

        await _orderService.UpdateOrder(request.Order);

        //cancel reservations
        await _productReservationService.CancelReservationsByOrderId(request.Order.Id);

        //cancel bid
        await _auctionService.CancelBidByOrder(request.Order.Id);

        //cancel discount
        await _discountService.CancelDiscount(request.Order.Id);

        //cancel payments
        var payment = await _paymentTransactionService.GetOrderByGuid(request.Order.OrderGuid);
        if (payment != null)
        {
            await CancelPayment(request.Order, payment);
            await CancelUnpaidPayment(payment.Id, cancellationToken);
        }

        //event notification
        await _mediator.Publish(new OrderCancelledEvent(request.Order), cancellationToken);

        return true;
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
    private async Task CancelUnpaidPayment(string paymentTransactionId, CancellationToken cancellationToken)
    {
        //the lock MarkAsPaidCommand takes: a payment arriving now is either recorded first or refused afterwards
        await using (await _resourceLock.Acquire([$"PaymentTransaction:{paymentTransactionId}"], cancellationToken))
        {
            //the provider may have changed the transaction, and the caller's copy may be stale
            var stored = await _paymentTransactionService.GetById(paymentTransactionId);
            if (stored is not { TransactionStatus: TransactionStatus.Pending })
                return;

            stored.TransactionStatus = TransactionStatus.Canceled;
            await _paymentTransactionService.UpdatePaymentTransaction(stored);
        }
    }
}