using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Interfaces.System.ScheduleTasks;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Catalog;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Microsoft.Extensions.Logging;

namespace Grand.Module.ScheduledTasks.BackgroundServices;

/// <summary>
///     Represents a task end auctions
/// </summary>
public class EndAuctionsTask : IScheduleTask
{
    private readonly IAuctionService _auctionService;
    private readonly ICustomerService _customerService;
    private readonly ILanguageService _languageService;
    private readonly LanguageSettings _languageSettings;
    private readonly ILogger<EndAuctionsTask> _logger;
    private readonly ICatalogMessageProviderService _catalogMessageProviderService;
    private readonly IShoppingCartService _shoppingCartService;

    public EndAuctionsTask(IAuctionService auctionService,
        ICatalogMessageProviderService catalogMessageProviderService, LanguageSettings translationService,
        IShoppingCartService shoppingCartService,
        ICustomerService customerService, ILanguageService languageService, ILogger<EndAuctionsTask> logger)
    {
        _languageService = languageService;
        _auctionService = auctionService;
        _catalogMessageProviderService = catalogMessageProviderService;
        _languageSettings = translationService;
        _shoppingCartService = shoppingCartService;
        _customerService = customerService;
        _logger = logger;
    }

    /// <summary>
    ///     Executes a task
    /// </summary>
    public async Task Execute(CancellationToken cancellationToken)
    {
        var auctionsToEnd = await _auctionService.GetAuctionsToEnd();
        if (!auctionsToEnd.Any()) return;

        //cart warnings only reach the log, so they are written in the admin language
        var language =
            await _languageService.GetLanguageOrStoreDefault(_languageSettings.DefaultAdminLanguageId, null);
        foreach (var auctionToEnd in auctionsToEnd)
        {
            //between auctions only - ending one must finish once started
            cancellationToken.ThrowIfCancellationRequested();

            //equal highest bids: the stored highest bidder wins, otherwise the earliest bid
            var bid = (await _auctionService.GetBidsByProductId(auctionToEnd.Id))
                .OrderByDescending(x => x.Amount)
                .ThenByDescending(x => x.CustomerId == auctionToEnd.HighestBidder)
                .ThenBy(x => x.Date)
                .FirstOrDefault();
            if (bid == null)
            {
                await _auctionService.UpdateAuctionEnded(auctionToEnd, true);
                await _catalogMessageProviderService.SendAuctionEndedStoreOwnerMessage(auctionToEnd,
                    _languageSettings.DefaultAdminLanguageId, null);
                continue;
            }

            if (language == null)
            {
                _logger.LogWarning("EndAuctionTask - Product {Name} - no language exists to validate the bid",
                    auctionToEnd.Name);
                continue;
            }

            var bidder = await _customerService.GetCustomerById(bid.CustomerId);
            if (bidder == null)
            {
                _logger.LogWarning(
                    "EndAuctionTask - Product {Name} - the customer of the highest bid does not exist, the auction ends without a winner",
                    auctionToEnd.Name);
                await EndWithoutWinner(auctionToEnd);
                continue;
            }

            var warnings = (await _shoppingCartService.AddToCart(bidder,
                language,
                bid.ProductId, ShoppingCartType.Auctions,
                bid.StoreId, bid.WarehouseId, customerEnteredPrice: bid.Amount,
                validator: new ShoppingCartValidatorOptions { GetRequiredProductWarnings = false })).warnings;

            if (!warnings.Any())
            {
                bid.Win = true;
                await _auctionService.UpdateBid(bid);
                await _catalogMessageProviderService.SendAuctionEndedStoreOwnerMessage(auctionToEnd,
                    _languageSettings.DefaultAdminLanguageId, bid);
                await _catalogMessageProviderService.SendAuctionWinEndedCustomerMessage(auctionToEnd, null, bid);
                await _catalogMessageProviderService.SendAuctionEndedLostCustomerMessage(auctionToEnd, null, bid);
                await _auctionService.UpdateAuctionEnded(auctionToEnd, true);
            }
            else
            {
                _logger.LogWarning(
                    "EndAuctionTask - Product {Name} - the highest bid cannot be added to the cart, the auction ends without a winner - warnings {Join}",
                    auctionToEnd.Name, string.Join(",", warnings.ToArray()));
                await EndWithoutWinner(auctionToEnd);
            }
        }
    }

    /// <summary>
    ///     Ends an auction whose highest bid cannot win, so it is not picked up again on every run
    /// </summary>
    private async Task EndWithoutWinner(Product product)
    {
        //no bidder is named, so the highest bid does not read as a win
        await _auctionService.UpdateHighestBid(product, product.HighestBid, "");
        await _auctionService.UpdateAuctionEnded(product, true);
        await _catalogMessageProviderService.SendAuctionEndedStoreOwnerMessage(product,
            _languageSettings.DefaultAdminLanguageId, null);
    }
}