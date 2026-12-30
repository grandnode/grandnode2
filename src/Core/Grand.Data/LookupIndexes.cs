using Grand.Domain;
using Grand.Domain.Common;
using Grand.Domain.Media;
using Grand.Domain.Messages;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using MongoDB.Driver;

namespace Grand.Data;

/// <summary>
///     The indexes of frequent lookups that read the whole collection without them, shared by the installer and the 2.5
///     migration. None is unique, so duplicates in the existing data never block an upgrade. An index an operator already
///     created by hand on the same keys is kept, whatever its name
/// </summary>
public static class LookupIndexes
{
    //server error codes
    private const int IndexOptionsConflict = 85;
    private const int IndexKeySpecsConflict = 86;

    public static async Task Create(IDatabaseContext databaseContext, IRepository<QueuedEmail> queuedEmails,
        IRepository<Order> orders, IRepository<PaymentTransaction> paymentTransactions,
        IRepository<SearchTerm> searchTerms, IRepository<GiftVoucher> giftVouchers, IRepository<Download> downloads)
    {
        //the send task reads the unsent e-mails every minute, by priority and then the oldest first
        await CreateIndex(databaseContext, queuedEmails,
            OrderBuilder<QueuedEmail>.Create().Ascending(x => x.SentOnUtc).Descending(x => x.PriorityId)
                .Ascending(x => x.CreatedOnUtc), "SentOnUtc_1_PriorityId_-1_CreatedOnUtc_1");

        //an order and its payment transaction find each other by the order guid - payment notifications, refunds,
        //cancellation and the order page
        await CreateIndex(databaseContext, orders,
            OrderBuilder<Order>.Create().Ascending(x => x.OrderGuid), "OrderGuid_1");
        await CreateIndex(databaseContext, paymentTransactions,
            OrderBuilder<PaymentTransaction>.Create().Ascending(x => x.OrderGuid), "OrderGuid_1");

        //every storefront search counts its keyword in the store
        await CreateIndex(databaseContext, searchTerms,
            OrderBuilder<SearchTerm>.Create().Ascending(x => x.Keyword).Ascending(x => x.StoreId),
            "Keyword_1_StoreId_1");

        //a voucher code entered in the cart, and read again on every calculation of the order total
        await CreateIndex(databaseContext, giftVouchers,
            OrderBuilder<GiftVoucher>.Create().Ascending(x => x.Code), "Code_1");

        //a file uploaded by a customer - its link, and the cart and product page showing it
        await CreateIndex(databaseContext, downloads,
            OrderBuilder<Download>.Create().Ascending(x => x.DownloadGuid), "DownloadGuid_1");
    }

    private static async Task CreateIndex<T>(IDatabaseContext databaseContext, IRepository<T> repository,
        OrderBuilder<T> orderBuilder, string indexName) where T : BaseEntity
    {
        try
        {
            await databaseContext.CreateIndex(repository, orderBuilder, indexName);
        }
        catch (MongoCommandException ex) when (ex.Code is IndexOptionsConflict or IndexKeySpecsConflict)
        {
            //an index created by hand under another name or as a unique one serves the lookup as well
        }
    }
}
