using Grand.Domain;
using Grand.Domain.Common;
using LiteDB;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;

namespace Grand.Data.LiteDb;

public class LiteDBContext : IDatabaseContext
{
    private const int MaxIndexNameLength = 32;

    private readonly LiteDatabase _database;

    public LiteDBContext(LiteDatabase database)
    {
        _database = database;
    }
   
    public async Task<bool> DatabaseExist()
    {
        return await Task.FromResult(_database.CollectionExists(nameof(GrandNodeVersion)));
    }

    public Task<IList<string>> GetTableNames()
    {
        return Task.FromResult<IList<string>>(_database.GetCollectionNames().ToList());
    }

    public Task CreateTable(string name, string collation)
    {
        //Not supported by LiteDB
        return Task.CompletedTask;
    }

    public Task DeleteTable(string name)
    {
        ArgumentNullException.ThrowIfNullOrEmpty(name);

        _database.DropCollection(name);

        return Task.CompletedTask;
    }

    public Task CreateIndex<T>(IRepository<T> repository, OrderBuilder<T> orderBuilder, string indexName,
        bool unique = false) where T : BaseEntity
    {
        ArgumentNullException.ThrowIfNullOrEmpty(indexName);
        //duplicates on a unique index must reach the caller
        var fields = orderBuilder.Fields.ToList();
        //a field given by name is a path into an array of documents (e.g. "OrderItems.ProductId"); LiteDB indexes
        //such a path element by element, so it cannot be a part of a unique key - fail rather than narrow the key
        if (unique && fields.Any(x => x.selector == null))
            throw new NotSupportedException(
                $"LiteDB cannot build the unique index {indexName} over a field given by name");

        var col = _database.GetCollection<T>();
        var selectors = fields.Where(x => x.selector != null).Select(x => x.selector!).ToList();
        var compound = fields.Count > 1;

        //LiteDB has no compound indexes - every field gets an index of its own for the lookups, unique only when it
        //is the whole key
        foreach (var selector in selectors)
            col.EnsureIndex(selector, unique && !compound);

        //the uniqueness of a compound key is kept by one index over a document of its fields
        if (unique && compound)
            col.EnsureIndex(IndexName(indexName), CompoundKey(selectors), true);

        return Task.CompletedTask;
    }

    public Task CreateTextIndex<T>(IRepository<T> repository, string[] fieldNames, string indexName,
        CancellationToken cancellationToken = default) where T : BaseEntity
    {
        //Not supported by LiteDB
        return Task.CompletedTask;
    }

    public IQueryable<T> TextSearch<T>(IRepository<T> repository, string search) where T : BaseEntity
    {
        //no text index to narrow by; the caller's own filters decide the match
        return repository.Table;
    }

    public Task DeleteIndex<T>(IRepository<T> repository, string indexName) where T : BaseEntity
    {
        if (string.IsNullOrEmpty(indexName))
            throw new ArgumentNullException(nameof(indexName));
        //returns false, does not throw, when there is no such index
        _database.GetCollection<T>().DropIndex(IndexName(indexName));

        return Task.CompletedTask;
    }

    private BsonExpression CompoundKey<T>(IEnumerable<Expression<Func<T, object?>>> selectors)
    {
        //a document compares field by field, its values keep their types
        var fields = selectors.Select((selector, i) => $"k{i}:{_database.Mapper.GetExpression(selector).Source}");
        return BsonExpression.Create("{" + string.Join(",", fields) + "}");
    }

    private static string IndexName(string name)
    {
        //LiteDB caps an index name; a longer one is cut and told apart by a hash of the whole name
        if (name.Length <= MaxIndexNameLength)
            return name;

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..8];
        return $"{name[..(MaxIndexNameLength - hash.Length - 1)]}_{hash}";
    }
}
