using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Orders;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;
using Grand.SharedKernel;

namespace Grand.Business.Checkout.Services.Orders;

/// <summary>
///     Merchandise return service
/// </summary>
public class MerchandiseReturnService : IMerchandiseReturnService
{
    #region Ctor

    /// <summary>
    ///     Ctor
    /// </summary>
    /// <param name="merchandiseReturnRepository">Merchandise return repository</param>
    /// <param name="merchandiseReturnActionRepository">Merchandise return action repository</param>
    /// <param name="merchandiseReturnReasonRepository">Merchandise return reason repository</param>
    /// <param name="merchandiseReturnNoteRepository">Merchandise return note repository</param>
    /// <param name="cacheBase">Cache</param>
    /// <param name="mediator">Mediator</param>
    public MerchandiseReturnService(IRepository<MerchandiseReturn> merchandiseReturnRepository,
        IRepository<MerchandiseReturnAction> merchandiseReturnActionRepository,
        IRepository<MerchandiseReturnReason> merchandiseReturnReasonRepository,
        IRepository<MerchandiseReturnNote> merchandiseReturnNoteRepository,
        ICacheBase cacheBase,
        IMediator mediator)
    {
        _merchandiseReturnRepository = merchandiseReturnRepository;
        _merchandiseReturnActionRepository = merchandiseReturnActionRepository;
        _merchandiseReturnReasonRepository = merchandiseReturnReasonRepository;
        _merchandiseReturnNoteRepository = merchandiseReturnNoteRepository;
        _cacheBase = cacheBase;
        _mediator = mediator;
    }

    #endregion

    #region Fields

    /// <summary>
    ///     How many times a merchandise return insert is retried when another insert took the same return number
    /// </summary>
    private const int ReturnNumberAttempts = 5;

    private readonly IRepository<MerchandiseReturn> _merchandiseReturnRepository;
    private readonly IRepository<MerchandiseReturnAction> _merchandiseReturnActionRepository;
    private readonly IRepository<MerchandiseReturnReason> _merchandiseReturnReasonRepository;
    private readonly IRepository<MerchandiseReturnNote> _merchandiseReturnNoteRepository;
    private readonly ICacheBase _cacheBase;
    private readonly IMediator _mediator;

    #endregion

    #region Methods

    /// <summary>
    ///     Gets a merchandise return
    /// </summary>
    /// <param name="merchandiseReturnId">Merchandise return identifier</param>
    /// <returns>Merchandise return</returns>
    public virtual Task<MerchandiseReturn?> GetMerchandiseReturnById(string? merchandiseReturnId)
    {
        return _merchandiseReturnRepository.GetByIdAsync(merchandiseReturnId);
    }

    /// <summary>
    ///     Gets a merchandise return
    /// </summary>
    /// <param name="id">Merchandise return identifier</param>
    /// <returns>Merchandise return</returns>
    public virtual async Task<MerchandiseReturn?> GetMerchandiseReturnById(int id)
    {
        return await _merchandiseReturnRepository.FirstOrDefaultAsync(
            _merchandiseReturnRepository.Table.Where(x => x.ReturnNumber == id));
    }

    /// <summary>
    ///     Search merchandise returns
    /// </summary>
    /// <param name="storeId">Store identifier; 0 to load all entries</param>
    /// <param name="customerId">Customer identifier; null to load all entries</param>
    /// <param name="orderItemId">Order item identifier; 0 to load all entries</param>
    /// <param name="vendorId">Vendor identifier</param>
    /// <param name="ownerId">Owner identifier</param>
    /// <param name="createdFromUtc">Created date from (UTC); null to load all records</param>
    /// <param name="createdToUtc">Created date to (UTC); null to load all records</param>
    /// <param name="rs">Merchandise return status; null to load all entries</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <returns>Merchandise returns</returns>
    public virtual async Task<IPagedList<MerchandiseReturn>> SearchMerchandiseReturns(string storeId = "",
        string customerId = "",
        string orderItemId = "", string vendorId = "", string ownerId = "", MerchandiseReturnStatus? rs = null,
        int pageIndex = 0, int pageSize = int.MaxValue, DateTime? createdFromUtc = null, DateTime? createdToUtc = null,
        string orderId = "", string returnShippingProvider = "", string reasonId = "", bool openOnly = false,
        string salesEmployeeId = "", bool contractWithdrawalOnly = false)
    {
        var model = new GetMerchandiseReturnQuery {
            CreatedFromUtc = createdFromUtc,
            CreatedToUtc = createdToUtc,
            PageIndex = pageIndex,
            PageSize = pageSize,
            CustomerId = customerId,
            VendorId = vendorId,
            OwnerId = ownerId,
            StoreId = storeId,
            OrderItemId = orderItemId,
            Rs = rs,
            OrderId = orderId,
            ReturnShippingProvider = returnShippingProvider,
            ReasonId = reasonId,
            OpenOnly = openOnly,
            SalesEmployeeId = salesEmployeeId,
            ContractWithdrawalOnly = contractWithdrawalOnly
        };

        return await _mediator.Send(model);
    }

    /// <summary>
    ///     Gets all merchandise return actions
    /// </summary>
    /// <param name="storeId">Store identifier; empty to load all entries</param>
    /// <returns>Merchandise return actions</returns>
    public virtual async Task<IList<MerchandiseReturnAction>> GetAllMerchandiseReturnActions(string? storeId = "")
    {
        var key = string.Format(CacheKey.MERCHANDISE_RETURN_ACTIONS_ALL_KEY, storeId);
        return await _cacheBase.GetAsync(key, async () =>
        {
            IQueryable<MerchandiseReturnAction> query = from rra in _merchandiseReturnActionRepository.Table
                orderby rra.DisplayOrder
                select rra;
            if (!string.IsNullOrEmpty(storeId))
                query = query.Where(x => !x.LimitedToStores || x.Stores.Contains(storeId));
            var actions = query.ToList();
            return await Task.FromResult(actions);
        });
    }

    /// <summary>
    ///     Gets a merchandise return action
    /// </summary>
    /// <param name="merchandiseReturnActionId">Merchandise return action identifier</param>
    /// <returns>Merchandise return action</returns>
    public virtual Task<MerchandiseReturnAction?> GetMerchandiseReturnActionById(string? merchandiseReturnActionId)
    {
        return _merchandiseReturnActionRepository.GetByIdAsync(merchandiseReturnActionId);
    }

    /// <summary>
    ///     Inserts a merchandise return
    /// </summary>
    /// <param name="merchandiseReturn">Merchandise return </param>
    public virtual async Task InsertMerchandiseReturn(MerchandiseReturn merchandiseReturn)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturn);

        //the return number is taken from the collection itself, so two concurrent inserts can read the same
        //value - the unique index on ReturnNumber rejects the loser and the number is read again
        var query = _merchandiseReturnRepository.Table.OrderByDescending(x => x.ReturnNumber)
            .Select(x => x.ReturnNumber);
        for (var attempt = 1;; attempt++)
        {
            var lastReturnNumber = await _merchandiseReturnRepository.FirstOrDefaultAsync(query);
            merchandiseReturn.ReturnNumber = lastReturnNumber + 1;

            try
            {
                await _merchandiseReturnRepository.InsertAsync(merchandiseReturn);
                break;
            }
            catch (DuplicateKeyGrandException) when (attempt < ReturnNumberAttempts)
            {
            }
        }

        //event notification
        await _mediator.EntityInserted(merchandiseReturn);
    }

    /// <summary>
    /// </summary>
    /// <param name="merchandiseReturn"></param>
    public virtual async Task UpdateMerchandiseReturn(MerchandiseReturn merchandiseReturn)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturn);

        await _merchandiseReturnRepository.UpdateAsync(merchandiseReturn);

        //event notification
        await _mediator.EntityUpdated(merchandiseReturn);
    }

    /// <summary>
    ///     Saves only the return shipping of the merchandise return
    /// </summary>
    /// <param name="merchandiseReturn">Merchandise return</param>
    public virtual async Task UpdateMerchandiseReturnShipping(MerchandiseReturn merchandiseReturn)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturn);

        await _merchandiseReturnRepository.UpdateField(merchandiseReturn.Id, x => x.ReturnShipping,
            merchandiseReturn.ReturnShipping);

        //event notification
        await _mediator.EntityUpdated(merchandiseReturn);
    }

    /// <summary>
    ///     Deletes a merchandise return
    /// </summary>
    /// <param name="merchandiseReturn">Merchandise return</param>
    public virtual async Task DeleteMerchandiseReturn(MerchandiseReturn merchandiseReturn)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturn);

        await _merchandiseReturnRepository.DeleteAsync(merchandiseReturn);

        //event notification
        await _mediator.EntityDeleted(merchandiseReturn);
    }

    /// <summary>
    ///     Inserts a merchandise return action
    /// </summary>
    /// <param name="merchandiseReturnAction">Merchandise return action</param>
    public virtual async Task InsertMerchandiseReturnAction(MerchandiseReturnAction merchandiseReturnAction)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturnAction);

        await _merchandiseReturnActionRepository.InsertAsync(merchandiseReturnAction);

        //event notification
        await _mediator.EntityInserted(merchandiseReturnAction);
    }

    /// <summary>
    ///     Updates the  merchandise return action
    /// </summary>
    /// <param name="merchandiseReturnAction">Merchandise return action</param>
    public virtual async Task UpdateMerchandiseReturnAction(MerchandiseReturnAction merchandiseReturnAction)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturnAction);

        await _merchandiseReturnActionRepository.UpdateAsync(merchandiseReturnAction);

        //event notification
        await _mediator.EntityUpdated(merchandiseReturnAction);
    }

    /// <summary>
    ///     Delete a merchandise return action
    /// </summary>
    /// <param name="merchandiseReturnAction">Merchandise return action</param>
    public virtual async Task DeleteMerchandiseReturnAction(MerchandiseReturnAction merchandiseReturnAction)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturnAction);

        await _merchandiseReturnActionRepository.DeleteAsync(merchandiseReturnAction);

        //event notification
        await _mediator.EntityDeleted(merchandiseReturnAction);
    }

    /// <summary>
    ///     Delete a merchandise return reason
    /// </summary>
    /// <param name="merchandiseReturnReason">Merchandise return reason</param>
    public virtual async Task DeleteMerchandiseReturnReason(MerchandiseReturnReason merchandiseReturnReason)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturnReason);

        await _merchandiseReturnReasonRepository.DeleteAsync(merchandiseReturnReason);

        //event notification
        await _mediator.EntityDeleted(merchandiseReturnReason);
    }

    /// <summary>
    ///     Gets all merchandise return reasons
    /// </summary>
    /// <param name="storeId">Store identifier; empty to load all entries</param>
    /// <returns>Merchandise return reasons</returns>
    public virtual async Task<IList<MerchandiseReturnReason>> GetAllMerchandiseReturnReasons(string? storeId = "")
    {
        var key = string.Format(CacheKey.MERCHANDISE_RETURN_REASONS_ALL_KEY, storeId);
        return await _cacheBase.GetAsync(key, async () =>
        {
            IQueryable<MerchandiseReturnReason> query = from rra in _merchandiseReturnReasonRepository.Table
                orderby rra.DisplayOrder
                select rra;
            if (!string.IsNullOrEmpty(storeId))
                query = query.Where(x => !x.LimitedToStores || x.Stores.Contains(storeId));
            var reasons = query.ToList();
            return await Task.FromResult(reasons);
        });
    }

    /// <summary>
    ///     Gets a merchandise return reasons
    /// </summary>
    /// <param name="merchandiseReturnReasonId">Merchandise return reasons identifier</param>
    /// <returns>Merchandise return reasons</returns>
    public virtual Task<MerchandiseReturnReason?> GetMerchandiseReturnReasonById(string? merchandiseReturnReasonId)
    {
        return _merchandiseReturnReasonRepository.GetByIdAsync(merchandiseReturnReasonId);
    }

    /// <summary>
    ///     Inserts a merchandise return reasons
    /// </summary>
    /// <param name="merchandiseReturnReason">Merchandise return reasons</param>
    public virtual async Task InsertMerchandiseReturnReason(MerchandiseReturnReason merchandiseReturnReason)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturnReason);

        await _merchandiseReturnReasonRepository.InsertAsync(merchandiseReturnReason);

        //event notification
        await _mediator.EntityInserted(merchandiseReturnReason);
    }

    /// <summary>
    ///     Updates the  merchandise return reasons
    /// </summary>
    /// <param name="merchandiseReturnReason">Merchandise return reasons</param>
    public virtual async Task UpdateMerchandiseReturnReason(MerchandiseReturnReason merchandiseReturnReason)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturnReason);

        await _merchandiseReturnReasonRepository.UpdateAsync(merchandiseReturnReason);

        //event notification
        await _mediator.EntityUpdated(merchandiseReturnReason);
    }

    #region Merchandise return notes

    /// <summary>
    ///     Deletes a merchandise return note
    /// </summary>
    /// <param name="merchandiseReturnNote">The merchandise return note</param>
    public virtual async Task DeleteMerchandiseReturnNote(MerchandiseReturnNote merchandiseReturnNote)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturnNote);

        await _merchandiseReturnNoteRepository.DeleteAsync(merchandiseReturnNote);

        //event notification
        await _mediator.EntityDeleted(merchandiseReturnNote);
    }

    /// <summary>
    ///     Inserts a merchandise return note
    /// </summary>
    /// <param name="merchandiseReturnNote">The merchandise return note</param>
    public virtual async Task InsertMerchandiseReturnNote(MerchandiseReturnNote merchandiseReturnNote)
    {
        ArgumentNullException.ThrowIfNull(merchandiseReturnNote);

        await _merchandiseReturnNoteRepository.InsertAsync(merchandiseReturnNote);

        //event notification
        await _mediator.EntityInserted(merchandiseReturnNote);
    }

    /// <summary>
    ///     Get notes related to merchandise return
    /// </summary>
    /// <param name="merchandiseReturnId">The merchandise return identifier</param>
    /// <returns>List of merchandise return notes</returns>
    public virtual async Task<IList<MerchandiseReturnNote>> GetMerchandiseReturnNotes(string merchandiseReturnId)
    {
        var query = from merchandiseReturnNote in _merchandiseReturnNoteRepository.Table
            where merchandiseReturnNote.MerchandiseReturnId == merchandiseReturnId
            orderby merchandiseReturnNote.CreatedOnUtc descending
            select merchandiseReturnNote;

        return await _merchandiseReturnNoteRepository.ToListAsync(query);
    }

    /// <summary>
    ///     Get merchandise return note by id
    /// </summary>
    /// <param name="merchandiseReturnNoteId">The merchandise return note identifier</param>
    /// <returns>MerchandiseReturnNote</returns>
    public virtual async Task<MerchandiseReturnNote?> GetMerchandiseReturnNote(string merchandiseReturnNoteId)
    {
        return await _merchandiseReturnNoteRepository.FirstOrDefaultAsync(
            _merchandiseReturnNoteRepository.Table.Where(x => x.Id == merchandiseReturnNoteId));
    }

    #endregion

    #endregion
}