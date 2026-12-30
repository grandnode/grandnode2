using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Pdf;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Domain.Orders;
using Grand.Mediator;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class OrderStatusCommandHandler : IRequestHandler<SetOrderStatusCommand, bool>
{
    private readonly ICustomerService _customerService;
    private readonly ILogger<OrderStatusCommandHandler> _logger;
    private readonly LoyaltyPointsSettings _loyaltyPointsSettings;
    private readonly IMediator _mediator;
    private readonly IOrderMessageProviderService _orderMessageProviderService;
    private readonly IOrderService _orderService;
    private readonly IPdfService _pdfService;
    private readonly ISettingService _settingService;
    private readonly IVendorService _vendorService;

    public OrderStatusCommandHandler(
        IOrderService orderService,
        ICustomerService customerService,
        IPdfService pdfService,
        IOrderMessageProviderService orderMessageProviderService,
        IVendorService vendorService,
        IMediator mediator,
        ISettingService settingService,
        LoyaltyPointsSettings loyaltyPointsSettings,
        ILogger<OrderStatusCommandHandler> logger)
    {
        _orderService = orderService;
        _customerService = customerService;
        _pdfService = pdfService;
        _orderMessageProviderService = orderMessageProviderService;
        _vendorService = vendorService;
        _mediator = mediator;
        _settingService = settingService;
        _loyaltyPointsSettings = loyaltyPointsSettings;
        _logger = logger;
    }

    public async Task<bool> Handle(SetOrderStatusCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request.Order);

        var prevOrderStatus = request.Order.OrderStatusId;
        if (prevOrderStatus == (int)request.Os)
            return false;

        //set and save new order status
        request.Order.OrderStatusId = (int)request.Os;
        await _orderService.UpdateOrder(request.Order);

        //order notes, notifications
        await _orderService.InsertOrderNote(new OrderNote {
            Note = $"Order status has been changed to {request.Os.ToString()}",
            DisplayToCustomer = false,
            OrderId = request.Order.Id
        });

        //the order's store, not the current one: a scheduled task or another store's admin changes the status too
        var orderSettings = await _settingService.LoadSetting<OrderSettings>(request.Order.StoreId);

        //points and gift vouchers before the notifications: an e-mail that fails must not leave them as they were
        //loyalty points
        if (_loyaltyPointsSettings.PointsForPurchases_Awarded == request.Order.OrderStatusId)
            await _mediator.Send(new AwardLoyaltyPointsCommand { Order = request.Order }, cancellationToken);
        if (_loyaltyPointsSettings.ReduceLoyaltyPointsAfterCancelOrder &&
            request.Order.OrderStatusId == (int)OrderStatusSystem.Cancelled)
            await _mediator.Send(new ReduceLoyaltyPointsCommand { Order = request.Order }, cancellationToken);

        //gift vouchers activation
        if (orderSettings.GiftVouchers_Activated_OrderStatusId > 0 &&
            orderSettings.GiftVouchers_Activated_OrderStatusId == request.Order.OrderStatusId)
            await _mediator.Send(
                new ActivatedValueForPurchasedGiftVouchersCommand { Order = request.Order, Activate = true },
                cancellationToken);

        //gift vouchers deactivation
        if (orderSettings.DeactivateGiftVouchersAfterCancelOrder &&
            request.Order.OrderStatusId == (int)OrderStatusSystem.Cancelled)
            await _mediator.Send(
                new ActivatedValueForPurchasedGiftVouchersCommand { Order = request.Order, Activate = false },
                cancellationToken);

        var customer = await _customerService.GetCustomerById(request.Order.CustomerId);

        if (prevOrderStatus != (int)OrderStatusSystem.Complete &&
            request.Os == OrderStatusSystem.Complete
            && request.NotifyCustomer)
        {
            //notification

            string? invoiceDownloadId = null;

            try
            {
                if (orderSettings.AttachPdfInvoiceToOrderCompletedEmail)
                    invoiceDownloadId = await _pdfService.SaveOrderToBinary(request.Order, "");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error - order completed attachment file {OrderOrderNumber}", request.Order.OrderNumber);
            }

            await _orderMessageProviderService
                .SendOrderCompletedCustomerMessage(request.Order, customer, request.Order.CustomerLanguageId,
                    invoiceDownloadId);
        }

        if (prevOrderStatus != (int)OrderStatusSystem.Cancelled &&
            request.Os == OrderStatusSystem.Cancelled
            && request.NotifyCustomer)
        {
            //notification customer
            await _orderMessageProviderService.SendOrderCancelledCustomerMessage(request.Order, customer,
                request.Order.CustomerLanguageId);

            //notification for vendor
            await VendorNotification(request.Order);
        }

        if (prevOrderStatus != (int)OrderStatusSystem.Cancelled &&
            request.Os == OrderStatusSystem.Cancelled
            && request.NotifyStoreOwner)
        {
            //notification store owner
            var orderCancelledStoreOwnerNotificationQueuedEmailId =
                await _orderMessageProviderService.SendOrderCancelledStoreOwnerMessage(request.Order, customer,
                    request.Order.CustomerLanguageId);
            if (orderCancelledStoreOwnerNotificationQueuedEmailId > 0)
                await _orderService.InsertOrderNote(new OrderNote {
                    Note = "\"Order cancelled\" by customer.",
                    DisplayToCustomer = true,
                    OrderId = request.Order.Id
                });
            //notification for vendor
            await VendorNotification(request.Order);
        }

        return true;
    }

    private async Task VendorNotification(Order order)
    {
        //notification for vendor
        foreach (var orderItem in order.OrderItems)
        {
            if (string.IsNullOrEmpty(orderItem.VendorId)) continue;
            var vendor = await _vendorService.GetVendorById(orderItem.VendorId);
            if (vendor is { Deleted: false, Active: true })
                await _orderMessageProviderService.SendOrderCancelledVendorMessage(order, vendor, order.CustomerLanguageId);
        }
    }
}