using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Events.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Data;
using Grand.Domain.Orders;
using Grand.Mediator;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class DeleteOrderCommandHandler : IRequestHandler<DeleteOrderCommand, bool>
{
    private readonly IAuctionService _auctionService;
    private readonly IDiscountService _discountService;
    private readonly IInventoryManageService _inventoryManageService;
    private readonly IMediator _mediator;
    private readonly IOrderService _orderService;
    private readonly OrderSettings _orderSettings;
    private readonly IProductReservationService _productReservationService;
    private readonly IProductService _productService;
    private readonly IResourceLock _resourceLock;
    private readonly IShipmentService _shipmentService;

    public DeleteOrderCommandHandler(
        IMediator mediator,
        IOrderService orderService,
        IShipmentService shipmentService,
        IProductService productService,
        IInventoryManageService inventoryManageService,
        IProductReservationService productReservationService,
        IAuctionService auctionService,
        IDiscountService discountService,
        OrderSettings orderSettings,
        IResourceLock resourceLock)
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
        _orderSettings = orderSettings;
    }

    public async Task<bool> Handle(DeleteOrderCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request.Order);

        //the lock CancelOrderCommand takes, as a delete gives back what a cancel does. The caller's copy may be stale
        //(a second tab, an old list), so only the stored order says what there is still to give back
        await using var _ = await _resourceLock.Acquire([$"OrderCancel:{request.Order.Id}"], cancellationToken);
        var order = await _orderService.GetOrderById(request.Order.Id);
        if (order == null || order.Deleted)
            return false;

        var shipments = await _shipmentService.GetShipmentsByOrder(order.Id);
        if (shipments.Any())
            throw new Exception("Cannot do delete for order with shipments");

        //check whether the order wasn't cancelled before
        if (order.OrderStatusId != (int)OrderStatusSystem.Cancelled)
        {
            //return (add) back redeemed loyalty points
            await _mediator.Send(new ReturnBackRedeemedLoyaltyPointsCommand { Order = order },
                cancellationToken);

            //reduce (cancel) back loyalty points (previously awarded for this order)
            await _mediator.Send(new ReduceLoyaltyPointsCommand { Order = order }, cancellationToken);

            //Adjust inventory
            foreach (var orderItem in order.OrderItems)
            {
                var product = await _productService.GetProductById(orderItem.ProductId);
                if (product != null)
                    await _inventoryManageService.AdjustReserved(product, orderItem.Quantity - orderItem.CancelQty,
                        orderItem.Attributes, orderItem.WarehouseId);
            }

            //cancel reservations
            await _productReservationService.CancelReservationsByOrderId(order.Id);

            //cancel bid
            await _auctionService.CancelBidByOrder(order.Id);
        }

        //return back the amount taken from gift vouchers; also for an order set to Cancelled by a status change,
        //which skipped the cancel, while one cancelled the regular way has nothing left to return
        await _mediator.Send(new ReturnBackRedeemedGiftVouchersCommand { Order = order }, cancellationToken);

        //deactivate gift vouchers
        if (_orderSettings.DeactivateGiftVouchersAfterDeletingOrder)
            await _mediator.Send(
                new ActivatedValueForPurchasedGiftVouchersCommand { Order = order, Activate = false },
                cancellationToken);

        order.Deleted = true;
        //now delete an order
        await _orderService.UpdateOrder(order);

        //cancel discounts 
        await _discountService.CancelDiscount(order.Id);

        //add a note
        await _orderService.InsertOrderNote(new OrderNote {
            Note = "Order has been deleted",
            DisplayToCustomer = false,
            OrderId = order.Id
        });

        //event notification
        await _mediator.Publish(new OrderDeletedEvent(order), cancellationToken);

        return true;
    }
}