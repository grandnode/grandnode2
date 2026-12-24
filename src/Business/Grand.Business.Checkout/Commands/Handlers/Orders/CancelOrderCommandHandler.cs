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
        //give back the stock, the loyalty points and the gift vouchers: the second finds the order cancelled and stops
        await using var _ = await _resourceLock.Acquire([$"OrderCancel:{request.Order.Id}"], cancellationToken);
        var stored = await _orderService.GetOrderById(request.Order.Id);
        if (stored?.OrderStatusId == (int)OrderStatusSystem.Cancelled)
            return false;

        var shipments = await _shipmentService.GetShipmentsByOrder(request.Order.Id);
        if (shipments.Any())
            throw new Exception("Cannot do cancel for order with shipments");

        //Cancel order
        await SetCancelled(request, cancellationToken);

        //the order is saved as cancelled and cannot be cancelled again, so from here on each step runs whatever
        //happens to the others, also when the caller's request is aborted
        var order = request.Order;

        await RunStep(order, "The note about the cancellation could not be saved", () =>
            _orderService.InsertOrderNote(new OrderNote {
                Note = "Order has been cancelled",
                DisplayToCustomer = false,
                OrderId = order.Id
            }));

        //return (add) back redeemed loyalty points
        await RunStep(order, "The redeemed loyalty points could not be given back, check the customer's points", () =>
            _mediator.Send(new ReturnBackRedeemedLoyaltyPointsCommand { Order = order }, CancellationToken.None));

        //return back the amount taken from gift vouchers
        await RunStep(order, "The amount taken from gift vouchers could not be given back, check the gift vouchers", () =>
            _mediator.Send(new ReturnBackRedeemedGiftVouchersCommand { Order = order }, CancellationToken.None));

        //Adjust inventory
        foreach (var orderItem in order.OrderItems)
        {
            var quantity = orderItem.Quantity - orderItem.CancelQty;
            await RunStep(order,
                $"The reserved stock of {orderItem.Sku} (quantity {quantity}) could not be given back, check the reserved quantity of the product",
                async () =>
                {
                    var product = await _productService.GetProductById(orderItem.ProductId);
                    //a product deleted meanwhile has no stock to give back
                    if (product != null)
                        await _inventoryManageService.AdjustReserved(product, quantity, orderItem.Attributes,
                            orderItem.WarehouseId);
                });
        }

        //update open qty
        foreach (var orderItem in order.OrderItems) orderItem.OpenQty = 0;

        await RunStep(order, "The open quantities of the order could not be saved", () => _orderService.UpdateOrder(order));

        //cancel reservations
        await RunStep(order, "The reservations of the order could not be cancelled, check the product's calendar", () =>
            _productReservationService.CancelReservationsByOrderId(order.Id));

        //cancel bid
        await RunStep(order, "The bid of the order could not be cancelled, check the auction", () =>
            _auctionService.CancelBidByOrder(order.Id));

        //cancel discount
        await RunStep(order, "The coupons used in the order could not be given back, check the discount", () =>
            _discountService.CancelDiscount(order.Id));

        //cancel payments
        await RunStep(order, "The payment could not be cancelled, check the payment transaction", async () =>
        {
            var payment = await _paymentTransactionService.GetOrderByGuid(order.OrderGuid);
            if (payment != null)
            {
                await CancelPayment(order, payment);
                await CancelUnpaidPayment(payment.Id, CancellationToken.None);
            }
        });

        //event notification
        await _mediator.Publish(new OrderCancelledEvent(order), CancellationToken.None);

        return true;
    }

    /// <summary>
    ///     Stops the cancellation only when the status was not saved. A failure after that (an e-mail) must not keep the
    ///     order's stock, points and gift vouchers
    /// </summary>
    private async Task SetCancelled(CancelOrderCommand request, CancellationToken cancellationToken)
    {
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
            var stored = await _orderService.GetOrderById(request.Order.Id);
            if (stored?.OrderStatusId != (int)OrderStatusSystem.Cancelled)
                throw;

            await RecordFailure(request.Order, e,
                "The order is cancelled, but a step of the status change failed: check the notifications, the points awarded for the order and the gift vouchers bought in it");
        }
    }

    /// <summary>
    ///     Runs one step of the cancellation; when it fails, the staff finds in the order's notes what to check
    /// </summary>
    private async Task RunStep(Order order, string failureNote, Func<Task> step)
    {
        try
        {
            await step();
        }
        catch (Exception e)
        {
            await RecordFailure(order, e, failureNote);
        }
    }

    private async Task RecordFailure(Order order, Exception exception, string note)
    {
        _logger.LogError(exception, "Order {OrderId} is cancelled, but a step failed: {Step}", order.Id, note);
        try
        {
            await _orderService.InsertOrderNote(new OrderNote {
                Note = note,
                DisplayToCustomer = false,
                OrderId = order.Id
            });
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Order {OrderId}: the note about the failed step could not be saved", order.Id);
        }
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