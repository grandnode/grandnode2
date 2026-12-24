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

        //an interrupted cancellation leaves the order as it was, so it can be repeated: the status is saved last, and
        //each step before it gives back only what an earlier attempt did not
        await _orderService.StartCancellation(request.Order);

        //cancel payments; first, so an order whose stock is given back cannot be paid
        var payment = await _paymentTransactionService.GetOrderByGuid(request.Order.OrderGuid);
        if (payment != null)
        {
            await CancelPayment(request.Order, payment);
            await CancelUnpaidPayment(payment.Id, cancellationToken);
        }

        await RefreshFromStored(request.Order);

        //return (add) back redeemed loyalty points
        await _mediator.Send(new ReturnBackRedeemedLoyaltyPointsCommand { Order = request.Order }, cancellationToken);

        //return back the amount taken from gift vouchers
        await _mediator.Send(new ReturnBackRedeemedGiftVouchersCommand { Order = request.Order }, cancellationToken);

        //Adjust inventory
        await GiveBackStock(request.Order);

        //cancel reservations
        await _productReservationService.CancelReservationsByOrderId(request.Order.Id);

        //cancel bid
        await _auctionService.CancelBidByOrder(request.Order.Id);

        //cancel discount
        await _discountService.CancelDiscount(request.Order.Id);

        //Cancel order
        await SetCancelled(request, cancellationToken);

        //event notification
        await _mediator.Publish(new OrderCancelledEvent(request.Order), cancellationToken);

        return true;
    }

    /// <summary>
    ///     The caller's copy is saved by the next steps, so it takes over what may have changed since it was read: the
    ///     payment (by its provider, or one that arrived meanwhile), the status and the awarded points that followed it,
    ///     and the items an earlier attempt gave back
    /// </summary>
    private async Task RefreshFromStored(Order order)
    {
        var stored = await _orderService.GetOrderById(order.Id);
        if (stored == null)
            return;

        order.OrderStatusId = stored.OrderStatusId;
        order.CalcLoyaltyPoints = stored.CalcLoyaltyPoints;
        order.PaymentStatusId = stored.PaymentStatusId;
        order.PaidAmount = stored.PaidAmount;
        order.PaidDateUtc = stored.PaidDateUtc;
        order.RefundedAmount = stored.RefundedAmount;

        foreach (var orderItem in order.OrderItems)
        {
            var storedItem = stored.OrderItems.FirstOrDefault(x => x.Id == orderItem.Id);
            if (storedItem != null)
                orderItem.OpenQty = storedItem.OpenQty;
        }
    }

    /// <summary>
    ///     An item with no open quantity has nothing reserved any more. It is saved as such before its stock is given
    ///     back, so no other attempt gives it back again; when nothing was given back yet, it is opened again for the next
    ///     attempt
    /// </summary>
    private async Task GiveBackStock(Order order)
    {
        foreach (var orderItem in order.OrderItems.Where(x => x.OpenQty != 0))
        {
            var product = await _productService.GetProductById(orderItem.ProductId);
            var quantity = orderItem.Quantity - orderItem.CancelQty;
            var openQty = orderItem.OpenQty;
            var closed = false;
            try
            {
                orderItem.OpenQty = 0;
                await _orderService.UpdateOrder(order);
                closed = true;

                //a product deleted meanwhile has no stock to give back
                if (product != null)
                    await _inventoryManageService.AdjustReserved(product, quantity, orderItem.Attributes,
                        orderItem.WarehouseId);
            }
            catch (Exception e) when (!closed || e is ResourceLockTimeoutException)
            {
                //the stock was not touched yet: the product's lock is taken before it is read
                orderItem.OpenQty = openQty;
                await _orderService.UpdateOrder(order);
                throw;
            }
            catch (Exception e)
            {
                //the stock may be saved already, so trying again could give it back twice: the staff has to check it
                _logger.LogError(e, "Order {OrderId}: the reserved stock of the product {ProductId} could not be given back",
                    order.Id, orderItem.ProductId);
                await _orderService.InsertOrderNote(new OrderNote {
                    Note = $"The reserved stock of {product?.Name} (quantity {quantity}) could not be given back, check the reserved quantity of the product",
                    DisplayToCustomer = false,
                    OrderId = order.Id
                });
            }
        }
    }

    /// <summary>
    ///     Once the order is saved as cancelled nothing can repeat the cancellation, so a failure after that (an e-mail,
    ///     a note) must not stop it from completing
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

            //add a note
            await _orderService.InsertOrderNote(new OrderNote {
                Note = "Order has been cancelled",
                DisplayToCustomer = false,
                OrderId = request.Order.Id
            });
        }
        catch (Exception e)
        {
            var stored = await _orderService.GetOrderById(request.Order.Id);
            if (stored?.OrderStatusId != (int)OrderStatusSystem.Cancelled)
                throw;

            _logger.LogError(e, "Order {OrderId} is cancelled, but a step after saving its status failed",
                request.Order.Id);
            await NoteUnfinishedStep(request.Order);
        }
    }

    /// <summary>
    ///     Tells the staff what the log alone would hide; a note that cannot be saved does not stop the cancellation
    /// </summary>
    private async Task NoteUnfinishedStep(Order order)
    {
        try
        {
            await _orderService.InsertOrderNote(new OrderNote {
                Note = "The order has been cancelled, but a later step failed: check the notifications, the loyalty points awarded for the order and the gift vouchers bought in it",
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
    ///     A payment provider that fails (or is uninstalled) must not stop the cancellation from completing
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