using System.Globalization;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Domain.Orders;
using Grand.Mediator;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class
    ReturnBackRedeemedGiftVouchersCommandHandler : IRequestHandler<ReturnBackRedeemedGiftVouchersCommand, bool>
{
    private readonly IGiftVoucherService _giftVoucherService;
    private readonly ILogger<ReturnBackRedeemedGiftVouchersCommandHandler> _logger;
    private readonly IOrderService _orderService;

    public ReturnBackRedeemedGiftVouchersCommandHandler(IGiftVoucherService giftVoucherService,
        IOrderService orderService, ILogger<ReturnBackRedeemedGiftVouchersCommandHandler> logger)
    {
        _giftVoucherService = giftVoucherService;
        _orderService = orderService;
        _logger = logger;
    }

    public async Task<bool> Handle(ReturnBackRedeemedGiftVouchersCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request.Order);

        //were some gift vouchers used when placing an order? the usage is removed once given back, so a second call
        //finds nothing to return
        var usages = await _giftVoucherService.GetAllGiftVoucherUsageHistory(request.Order.Id);
        if (usages.Count == 0)
            return false;

        //return back
        foreach (var voucherUsages in usages.GroupBy(x => x.GiftVoucherId))
            await ReturnBack(request.Order, voucherUsages.Key, voucherUsages.Sum(x => x.UsedValue));

        return true;
    }

    //runs after the order is already cancelled or about to be deleted, so a failure must not stop the rest of it;
    //the usage removed here is the only record of the payment, so the note keeps it on the order
    private async Task ReturnBack(Order order, string giftVoucherId, double amount)
    {
        try
        {
            await _giftVoucherService.CancelRedemption(giftVoucherId, order.Id);

            var giftVoucher = await _giftVoucherService.GetGiftVoucherById(giftVoucherId);
            await _orderService.InsertOrderNote(new OrderNote {
                Note = $"Gift voucher {giftVoucher?.Code ?? giftVoucherId} returned: " +
                       amount.ToString("0.00##", CultureInfo.InvariantCulture),
                DisplayToCustomer = false,
                OrderId = order.Id
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not give back the gift voucher {GiftVoucherId} used with order {OrderId}",
                giftVoucherId, order.Id);
        }
    }
}
