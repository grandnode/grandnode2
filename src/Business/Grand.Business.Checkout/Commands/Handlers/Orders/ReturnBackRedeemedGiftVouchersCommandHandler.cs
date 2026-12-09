using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Mediator;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class
    ReturnBackRedeemedGiftVouchersCommandHandler : IRequestHandler<ReturnBackRedeemedGiftVouchersCommand, bool>
{
    private readonly IGiftVoucherService _giftVoucherService;

    public ReturnBackRedeemedGiftVouchersCommandHandler(IGiftVoucherService giftVoucherService)
    {
        _giftVoucherService = giftVoucherService;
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
        foreach (var giftVoucherId in usages.Select(x => x.GiftVoucherId).Distinct())
            await _giftVoucherService.CancelRedemption(giftVoucherId, request.Order.Id);

        return true;
    }
}
