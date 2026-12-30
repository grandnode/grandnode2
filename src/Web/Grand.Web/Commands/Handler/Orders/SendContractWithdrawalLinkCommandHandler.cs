using Grand.Business.Core.Interfaces.Messages;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Mediator;
using Grand.Web.Commands.Models.Orders;
using Grand.Web.Services;
using Microsoft.Extensions.Logging;

namespace Grand.Web.Commands.Handler.Orders;

public class SendContractWithdrawalLinkCommandHandler(
    IContractWithdrawalLinkService contractWithdrawalLinkService,
    IOrderMessageProviderService orderMessageProviderService,
    ICacheBase cacheBase,
    ILogger<SendContractWithdrawalLinkCommandHandler> logger)
    : IRequestHandler<SendContractWithdrawalLinkCommand, bool>
{
    /// <summary>
    ///     At most one link per order in this time: asking again does not flood the order's mailbox
    /// </summary>
    private const int ThrottleMinutes = 5;

    public async Task<bool> Handle(SendContractWithdrawalLinkCommand request, CancellationToken cancellationToken)
    {
        var order = request.Order;
        var throttleKey = string.Format(CacheKey.CONTRACT_WITHDRAWAL_LINK_KEY, order.Id);
        var first = false;
        await cacheBase.GetAsync(throttleKey, () =>
        {
            first = true;
            return Task.FromResult(true);
        }, ThrottleMinutes);
        if (!first)
            return false;

        var sent = false;
        try
        {
            sent = await orderMessageProviderService.SendContractWithdrawalLinkCustomerMessage(order,
                request.Email.Trim(),
                contractWithdrawalLinkService.Token(order, request.Name.Trim(), request.Email.Trim()),
                request.Host) > 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            //only a matching order gets this far: an error page would tell that it exists
            logger.LogError(ex, "The withdrawal link of order {OrderId} was not sent", order.Id);
        }
        finally
        {
            //a link that was not sent leaves the customer free to ask again
            if (!sent)
                await cacheBase.RemoveAsync(throttleKey);
        }

        return sent;
    }
}
