using Grand.Data.Mongo;
using Grand.Domain;
using Grand.Domain.Common;
using Grand.Domain.Media;
using Grand.Domain.Messages;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Grand.Data.Tests.MongoDb;

[TestClass]
public class LookupIndexesTests
{
    private readonly MongoDBContext _context = new(
        DriverTestConfiguration.Client.GetDatabase(DriverTestConfiguration.DatabaseNamespace.DatabaseName));
    private readonly MongoDBRepositoryTest<QueuedEmail> _queuedEmails = new();
    private readonly MongoDBRepositoryTest<Order> _orders = new();
    private readonly MongoDBRepositoryTest<PaymentTransaction> _paymentTransactions = new();
    private readonly MongoDBRepositoryTest<SearchTerm> _searchTerms = new();
    private readonly MongoDBRepositoryTest<GiftVoucher> _giftVouchers = new();
    private readonly MongoDBRepositoryTest<Download> _downloads = new();

    [TestMethod]
    public async Task Create_RunTwiceOverDuplicates_CreatesNonUniqueIndexes()
    {
        var orderGuid = Guid.NewGuid();
        await _orders.InsertAsync(new Order { OrderGuid = orderGuid });
        await _orders.InsertAsync(new Order { OrderGuid = orderGuid });

        await Create();
        await Create();

        AssertIndex(_queuedEmails, "SentOnUtc_1_PriorityId_-1_CreatedOnUtc_1",
            new BsonDocument { { "SentOnUtc", 1 }, { "PriorityId", -1 }, { "CreatedOnUtc", 1 } });
        AssertIndex(_orders, "OrderGuid_1", new BsonDocument("OrderGuid", 1));
        AssertIndex(_paymentTransactions, "OrderGuid_1", new BsonDocument("OrderGuid", 1));
        AssertIndex(_searchTerms, "Keyword_1_StoreId_1", new BsonDocument { { "Keyword", 1 }, { "StoreId", 1 } });
        AssertIndex(_giftVouchers, "Code_1", new BsonDocument("Code", 1));
        AssertIndex(_downloads, "DownloadGuid_1", new BsonDocument("DownloadGuid", 1));
    }

    [TestMethod]
    public async Task Create_IndexCreatedByHand_IsKept()
    {
        await _orders.Collection.Indexes.CreateOneAsync(
            new CreateIndexModel<Order>(Builders<Order>.IndexKeys.Ascending(x => x.OrderGuid)));

        await Create();

        AssertIndex(_orders, "OrderGuid_1", new BsonDocument("OrderGuid", 1));
    }

    [TestMethod]
    [DataRow("by_hand", false)]
    [DataRow("OrderGuid_1", true)]
    public async Task Create_IndexCreatedByHandWithOtherOptions_IsKeptAndTheRestCreated(string name, bool unique)
    {
        await _orders.Collection.Indexes.CreateOneAsync(new CreateIndexModel<Order>(
            Builders<Order>.IndexKeys.Ascending(x => x.OrderGuid), new CreateIndexOptions { Name = name, Unique = unique }));

        await Create();

        var orderIndexes = _orders.Collection.Indexes.List().ToList();
        Assert.HasCount(2, orderIndexes);
        Assert.AreEqual(unique, orderIndexes.Single(x => x["name"] == name).GetValue("unique", false).ToBoolean());
        AssertIndex(_paymentTransactions, "OrderGuid_1", new BsonDocument("OrderGuid", 1));
        AssertIndex(_downloads, "DownloadGuid_1", new BsonDocument("DownloadGuid", 1));
    }

    private Task Create()
    {
        return LookupIndexes.Create(_context, _queuedEmails, _orders, _paymentTransactions, _searchTerms, _giftVouchers,
            _downloads);
    }

    private static void AssertIndex<T>(MongoRepository<T> repository, string name, BsonDocument keys) where T : BaseEntity
    {
        var index = repository.Collection.Indexes.List().ToList().Single(x => x["name"] == name);
        Assert.AreEqual(keys, index["key"].AsBsonDocument);
        Assert.IsFalse(index.GetValue("unique", false).ToBoolean());
    }
}
