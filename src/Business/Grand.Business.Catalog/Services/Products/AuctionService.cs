using Grand.Business.Core.Commands.Catalog;
using Grand.Business.Core.Events.Catalog;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Stores;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;

namespace Grand.Business.Catalog.Services.Products;

/// <summary>
///     Auction service
/// </summary>
public class AuctionService : IAuctionService
{
    private readonly IRepository<Bid> _bidRepository;
    private readonly IMediator _mediator;
    private readonly IRepository<Product> _productRepository;

    public AuctionService(IRepository<Bid> bidRepository,
        IRepository<Product> productRepository,
        IMediator mediator)
    {
        _bidRepository = bidRepository;
        _productRepository = productRepository;
        _mediator = mediator;
    }

    public virtual Task<Bid?> GetBid(string? id)
    {
        return _bidRepository.GetByIdAsync(id);
    }

    public virtual async Task<Bid?> GetLatestBid(string productId)
    {
        var query = _bidRepository.Table
            .Where(x => x.ProductId == productId)
            .OrderByDescending(x => x.Date);

        return await _bidRepository.FirstOrDefaultAsync(query);
    }

    public virtual async Task<IPagedList<Bid>> GetBidsByProductId(string productId, int pageIndex = 0,
        int pageSize = int.MaxValue)
    {
        var query = _bidRepository.Table.Where(x => x.ProductId == productId).OrderByDescending(x => x.Date);
        return await _bidRepository.PagedAsync(query, pageIndex, pageSize);
    }

    public virtual async Task<IPagedList<Bid>> GetBidsByCustomerId(string customerId, int pageIndex = 0,
        int pageSize = int.MaxValue)
    {
        var query = _bidRepository.Table.Where(x => x.CustomerId == customerId);
        return await _bidRepository.PagedAsync(query, pageIndex, pageSize);
    }

    public virtual async Task InsertBid(Bid bid)
    {
        ArgumentNullException.ThrowIfNull(bid);

        await _bidRepository.InsertAsync(bid);
        await _mediator.EntityInserted(bid);
    }

    public virtual async Task UpdateBid(Bid bid)
    {
        ArgumentNullException.ThrowIfNull(bid);

        await _bidRepository.UpdateAsync(bid);
        await _mediator.EntityUpdated(bid);
    }

    public virtual async Task DeleteBid(Bid bid)
    {
        ArgumentNullException.ThrowIfNull(bid);

        await _bidRepository.DeleteAsync(bid);
        await _mediator.EntityDeleted(bid);

        var productToUpdate = await _productRepository.GetByIdAsync(bid.ProductId);
        var bids = await GetBidsByProductId(bid.ProductId);
        var highestBid = bids.GetWinningBid(productToUpdate?.HighestBidder);
        if (productToUpdate != null)
            await UpdateHighestBid(productToUpdate, highestBid?.Amount ?? 0,
                highestBid?.CustomerId ?? "");
    }

    public virtual async Task UpdateHighestBid(Product product, double bid, string? highestBidder)
    {
        product.HighestBid = bid;
        product.HighestBidder = highestBidder;
        //only these fields: the product may be a cached copy, and writing all of it would undo changes made since
        await _productRepository.UpdateOneAsync(x => x.Id == product.Id,
            UpdateBuilder<Product>.Create().Set(x => x.HighestBid, bid).Set(x => x.HighestBidder, highestBidder));

        await _mediator.Publish(new ProductChangedEvent(product.Id));

        await _mediator.EntityUpdated(product);
    }

    public virtual async Task<IList<Product>> GetAuctionsToEnd()
    {
        return await _productRepository.ToListAsync(_productRepository.Table
            .Where(x => x.ProductTypeId == ProductType.Auction &&
                        !x.AuctionEnded && x.AvailableEndDateTimeUtc < DateTime.UtcNow));
    }

    public virtual async Task UpdateAuctionEnded(Product product, bool ended, bool endDate = false)
    {
        product.AuctionEnded = ended;
        var update = UpdateBuilder<Product>.Create().Set(x => x.AuctionEnded, ended);
        if (endDate)
        {
            product.AvailableEndDateTimeUtc = DateTime.UtcNow;
            update.Set(x => x.AvailableEndDateTimeUtc, product.AvailableEndDateTimeUtc);
        }

        await _productRepository.UpdateOneAsync(x => x.Id == product.Id, update);

        await _mediator.Publish(new ProductChangedEvent(product.Id));

        await _mediator.EntityUpdated(product);
    }

    /// <summary>
    ///     New bid
    /// </summary>
    /// <param name="customer"></param>
    /// <param name="product"></param>
    /// <param name="store"></param>
    /// <param name="warehouseId"></param>
    /// <param name="language"></param>
    /// <param name="amount"></param>
    public virtual async Task NewBid(Customer customer, Product product, Store store, Language language,
        string? warehouseId, double amount)
    {
        var latest = await GetLatestBid(product.Id);
        await InsertBid(new Bid {
            Date = DateTime.UtcNow,
            Amount = amount,
            CustomerId = customer.Id,
            ProductId = product.Id,
            StoreId = store.Id,
            WarehouseId = warehouseId
        });

        if (latest != null)
            if (latest.CustomerId != customer.Id)
                await _mediator.Send(new SendOutBidCustomerCommand {
                    Product = product,
                    Bid = latest,
                    Language = language
                });
        //only forward: a lower bid checked against the same state as a concurrent higher one never lowers the highest bid
        await _productRepository.UpdateOneAsync(x => x.Id == product.Id && x.HighestBid < amount,
            UpdateBuilder<Product>.Create().Set(x => x.HighestBid, amount).Set(x => x.HighestBidder, customer.Id));

        //the caller shows the product after the bid, so it gets the highest bid that was stored
        var stored = await _productRepository.GetByIdAsync(product.Id);
        product.HighestBid = stored?.HighestBid ?? amount;
        product.HighestBidder = stored?.HighestBidder ?? customer.Id;

        await _mediator.Publish(new ProductChangedEvent(product.Id));

        await _mediator.EntityUpdated(product);
    }

    /// <summary>
    ///     Cancel bid
    /// </summary>
    /// <param name="orderId">OrderId</param>
    public virtual async Task CancelBidByOrder(string orderId)
    {
        //one order can hold several auction items, each with its own bid
        var query = _bidRepository.Table.Where(x => x.OrderId == orderId);
        var bids = await _bidRepository.ToListAsync(query);
        foreach (var bid in bids)
        {
            await _bidRepository.DeleteAsync(bid);
            await _mediator.EntityDeleted(bid);

            var product = await _productRepository.GetByIdAsync(bid.ProductId);
            if (product == null) continue;

            //the auction stays ended - the store owner decides whether to list it again;
            //no bidder is set, so none of the remaining bids reads as the winner,
            //and the earlier bids of the customer who cancelled do not count
            var highestBid = (await GetBidsByProductId(bid.ProductId))
                .Where(x => x.CustomerId != bid.CustomerId)
                .GetWinningBid(null);
            await UpdateHighestBid(product, highestBid?.Amount ?? 0, "");
        }
    }
}