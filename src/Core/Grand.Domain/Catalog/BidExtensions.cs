namespace Grand.Domain.Catalog;

/// <summary>
///     Bid extensions
/// </summary>
public static class BidExtensions
{
    /// <summary>
    ///     Gets the winning bid: the highest amount, then the bid of the stored highest bidder,
    ///     then the earliest one, then the lowest id, so equal bids always give the same answer
    /// </summary>
    /// <param name="bids">Bids of one auction</param>
    /// <param name="highestBidder">Customer stored as the highest bidder of the product</param>
    public static Bid? GetWinningBid(this IEnumerable<Bid> bids, string? highestBidder)
    {
        return bids
            .OrderByDescending(x => x.Amount)
            .ThenByDescending(x => !string.IsNullOrEmpty(highestBidder) && x.CustomerId == highestBidder)
            .ThenBy(x => x.Date)
            .ThenBy(x => x.Id, StringComparer.Ordinal)
            .FirstOrDefault();
    }
}
