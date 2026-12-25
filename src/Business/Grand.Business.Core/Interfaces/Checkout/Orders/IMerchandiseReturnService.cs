using Grand.Domain;
using Grand.Domain.Orders;

namespace Grand.Business.Core.Interfaces.Checkout.Orders;

/// <summary>
///     Merchandise return service interface
/// </summary>
public interface IMerchandiseReturnService
{
    /// <summary>
    ///     Gets a merchandise return
    /// </summary>
    /// <param name="merchandiseReturnId">Merchandise return identifier</param>
    /// <returns>Merchandise return</returns>
    Task<MerchandiseReturn?> GetMerchandiseReturnById(string? merchandiseReturnId);

    /// <summary>
    ///     Gets a merchandise return
    /// </summary>
    /// <param name="id">Merchandise return number</param>
    /// t
    /// <returns>Merchandise return</returns>
    Task<MerchandiseReturn?> GetMerchandiseReturnById(int id);

    /// <summary>
    ///     Search merchandise returns
    /// </summary>
    /// <param name="storeId">Store identifier; 0 to load all entries</param>
    /// <param name="customerId">Customer identifier; 0 to load all entries</param>
    /// <param name="orderItemId">Order item identifier; 0 to load all entries</param>
    /// <param name="vendorId">Vendor identifier</param>
    /// <param name="ownerId">Owner identifier</param>
    /// <param name="rs">Merchandise return status; null to load all entries</param>
    /// <param name="createdFromUtc">Created date from (UTC); null to load all records</param>
    /// <param name="createdToUtc">Created date to (UTC); null to load all records</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <param name="orderId">Order identifier; empty to load all entries</param>
    /// <param name="returnShippingProvider">System name of the return shipping provider; empty for any</param>
    /// <param name="reasonId">A return reason one of the items has; empty for any</param>
    /// <param name="openOnly">Only the returns still handled: pending, accepted or received</param>
    /// <param name="salesEmployeeId">Only the returns of this sales employee's orders; empty for any</param>
    /// <param name="contractWithdrawalOnly">Only the withdrawals from the contract the customers declared online</param>
    /// <returns>Merchandise returns</returns>
    Task<IPagedList<MerchandiseReturn>> SearchMerchandiseReturns(string storeId = "", string customerId = "",
        string orderItemId = "", string vendorId = "", string ownerId = "", MerchandiseReturnStatus? rs = null,
        int pageIndex = 0, int pageSize = int.MaxValue, DateTime? createdFromUtc = null, DateTime? createdToUtc = null,
        string orderId = "", string returnShippingProvider = "", string reasonId = "", bool openOnly = false,
        string salesEmployeeId = "", bool contractWithdrawalOnly = false);

    /// <summary>
    ///     Inserts a merchandise return
    /// </summary>
    /// <param name="merchandiseReturn">Merchandise return </param>
    Task InsertMerchandiseReturn(MerchandiseReturn merchandiseReturn);

    /// <summary>
    ///     Update the merchandise return
    /// </summary>
    /// <param name="merchandiseReturn"></param>
    Task UpdateMerchandiseReturn(MerchandiseReturn merchandiseReturn);

    /// <summary>
    ///     Saves only the return shipping of the merchandise return, so a change of its other fields saved in the
    ///     meantime is kept
    /// </summary>
    /// <param name="merchandiseReturn">Merchandise return</param>
    Task UpdateMerchandiseReturnShipping(MerchandiseReturn merchandiseReturn);

    /// <summary>
    ///     Deletes a merchandise return
    /// </summary>
    /// <param name="merchandiseReturn">Merchandise return</param>
    Task DeleteMerchandiseReturn(MerchandiseReturn merchandiseReturn);

    /// <summary>
    ///     Gets all merchandise return actions
    /// </summary>
    /// <param name="storeId">Store identifier; empty to load all entries</param>
    /// <returns>Merchandise return actions</returns>
    Task<IList<MerchandiseReturnAction>> GetAllMerchandiseReturnActions(string? storeId = "");

    /// <summary>
    ///     Gets a merchandise return action
    /// </summary>
    /// <param name="merchandiseReturnActionId">Merchandise return action identifier</param>
    /// <returns>Merchandise return action</returns>
    Task<MerchandiseReturnAction?> GetMerchandiseReturnActionById(string? merchandiseReturnActionId);

    /// <summary>
    ///     Inserts a merchandise return action
    /// </summary>
    /// <param name="merchandiseReturnAction">Merchandise return action</param>
    Task InsertMerchandiseReturnAction(MerchandiseReturnAction merchandiseReturnAction);

    /// <summary>
    ///     Delete a merchandise return action
    /// </summary>
    /// <param name="merchandiseReturnAction">Merchandise return action</param>
    Task DeleteMerchandiseReturnAction(MerchandiseReturnAction merchandiseReturnAction);

    /// <summary>
    ///     Updates the  merchandise return action
    /// </summary>
    /// <param name="merchandiseReturnAction">Merchandise return action</param>
    Task UpdateMerchandiseReturnAction(MerchandiseReturnAction merchandiseReturnAction);

    /// <summary>
    ///     Gets all merchandise return reasons
    /// </summary>
    /// <param name="storeId">Store identifier; empty to load all entries</param>
    /// <returns>Merchandise return reasons</returns>
    Task<IList<MerchandiseReturnReason>> GetAllMerchandiseReturnReasons(string? storeId = "");

    /// <summary>
    ///     Gets a merchandise return reasons
    /// </summary>
    /// <param name="merchandiseReturnReasonId">Merchandise return reason identifier</param>
    /// <returns>Merchandise return reasons</returns>
    Task<MerchandiseReturnReason?> GetMerchandiseReturnReasonById(string? merchandiseReturnReasonId);

    /// <summary>
    ///     Inserts a merchandise return reasons
    /// </summary>
    /// <param name="merchandiseReturnReason">Merchandise return reason</param>
    Task InsertMerchandiseReturnReason(MerchandiseReturnReason merchandiseReturnReason);

    /// <summary>
    ///     Updates the merchandise return reasons
    /// </summary>
    /// <param name="merchandiseReturnReason">Merchandise return reason</param>
    Task UpdateMerchandiseReturnReason(MerchandiseReturnReason merchandiseReturnReason);

    /// <summary>
    ///     Delete a merchandise return reasons
    /// </summary>
    /// <param name="merchandiseReturnReason">Merchandise return reason</param>
    Task DeleteMerchandiseReturnReason(MerchandiseReturnReason merchandiseReturnReason);

    #region Merchandise return notes

    /// <summary>
    ///     Insert a merchandise return note
    /// </summary>
    /// <param name="merchandiseReturnNote">The merchandise return note</param>
    Task InsertMerchandiseReturnNote(MerchandiseReturnNote merchandiseReturnNote);

    /// <summary>
    ///     Deletes a merchandise return note
    /// </summary>
    /// <param name="merchandiseReturnNote">The merchandise return note</param>
    Task DeleteMerchandiseReturnNote(MerchandiseReturnNote merchandiseReturnNote);

    /// <summary>
    ///     Get notes for merchandise return
    /// </summary>
    /// <param name="merchandiseReturnId">Merchandise return identifier</param>
    /// <returns>MerchandiseReturnNote</returns>
    Task<IList<MerchandiseReturnNote>> GetMerchandiseReturnNotes(string merchandiseReturnId);

    /// <summary>
    ///     Get merchandise return note by id
    /// </summary>
    /// <param name="merchandiseReturnNoteId">Merchandise return note identifier</param>
    /// <returns>MerchandiseReturnNote</returns>
    Task<MerchandiseReturnNote?> GetMerchandiseReturnNote(string merchandiseReturnNoteId);

    #endregion
}