using Grand.Data;
using Grand.Domain;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;
using Shipping.ByWeight.Domain;

namespace Shipping.ByWeight.Services;

public class ShippingByWeightService : IShippingByWeightService
{
    #region Ctor

    public ShippingByWeightService(ICacheBase cacheBase,
        IRepository<ShippingByWeightRecord> sbwRepository,
        IMediator mediator)
    {
        _cacheBase = cacheBase;
        _sbwRepository = sbwRepository;
        _mediator = mediator;
    }

    #endregion

    #region Constants

    private const string SHIPPINGBYWEIGHT_ALL_KEY = "Grand.shippingbyweight.all-{0}-{1}-{2}";
    internal const string SHIPPINGBYWEIGHT_PATTERN_KEY = "Grand.shippingbyweight.";

    #endregion

    #region Fields

    private readonly IRepository<ShippingByWeightRecord> _sbwRepository;
    private readonly ICacheBase _cacheBase;
    private readonly IMediator _mediator;

    #endregion

    #region Methods

    public virtual async Task DeleteShippingByWeightRecord(ShippingByWeightRecord shippingByWeightRecord)
    {
        ArgumentNullException.ThrowIfNull(shippingByWeightRecord);

        await _sbwRepository.DeleteAsync(shippingByWeightRecord);

        await _mediator.EntityDeleted(shippingByWeightRecord);
    }

    public virtual async Task<IPagedList<ShippingByWeightRecord>> GetAll(string? storeId = "", int pageIndex = 0,
        int pageSize = int.MaxValue)
    {
        var key = string.Format(SHIPPINGBYWEIGHT_ALL_KEY, storeId, pageIndex, pageSize);
        return await _cacheBase.GetAsync(key, async () =>
        {
            var query = _sbwRepository.Table.AsQueryable();
            //filter by store when requested; an empty storeId returns records of all stores
            if (!string.IsNullOrEmpty(storeId))
                query = query.Where(sbw => sbw.StoreId == storeId);

            return await _sbwRepository.PagedAsync(query, pageIndex, pageSize);
        });
    }

    public virtual async Task<ShippingByWeightRecord?> FindRecord(string shippingMethodId,
        string storeId, string? warehouseId,
        string? countryId, string? stateProvinceId, string? zip, double weight)
    {
        zip ??= string.Empty;
        zip = zip.Trim();

        var existingRates = (await GetAll())
            .Where(sbw => sbw.ShippingMethodId == shippingMethodId && weight >= sbw.From && weight <= sbw.To)
            .ToList();

        existingRates = MatchOrEmpty(existingRates, x => x.WarehouseId, warehouseId);
        existingRates = MatchOrEmpty(existingRates, x => x.StoreId, storeId);
        existingRates = MatchOrEmpty(existingRates, x => x.CountryId, countryId);
        existingRates = MatchOrEmpty(existingRates, x => x.StateProvinceId, stateProvinceId);
        existingRates = MatchOrEmpty(existingRates, x => x.Zip, zip);

        return existingRates.FirstOrDefault();
    }

    /// <summary>
    ///     Keeps the records set to the requested value, or the records left empty when none is set to it.
    ///     An empty requested value keeps only the records left empty.
    /// </summary>
    private static List<ShippingByWeightRecord> MatchOrEmpty(List<ShippingByWeightRecord> records,
        Func<ShippingByWeightRecord, string?> field, string? value)
    {
        return !string.IsNullOrEmpty(value) && records.Any(x => field(x) == value)
            ? records.Where(x => field(x) == value).ToList()
            : records.Where(x => string.IsNullOrEmpty(field(x))).ToList();
    }

    public virtual Task<ShippingByWeightRecord?> GetById(string? shippingByWeightRecordId)
    {
        return _sbwRepository.GetByIdAsync(shippingByWeightRecordId);
    }

    public virtual async Task InsertShippingByWeightRecord(ShippingByWeightRecord shippingByWeightRecord)
    {
        ArgumentNullException.ThrowIfNull(shippingByWeightRecord);

        await _sbwRepository.InsertAsync(shippingByWeightRecord);

        await _mediator.EntityInserted(shippingByWeightRecord);
    }

    public virtual async Task UpdateShippingByWeightRecord(ShippingByWeightRecord shippingByWeightRecord)
    {
        ArgumentNullException.ThrowIfNull(shippingByWeightRecord);

        await _sbwRepository.UpdateAsync(shippingByWeightRecord);

        await _mediator.EntityUpdated(shippingByWeightRecord);
    }

    #endregion
}