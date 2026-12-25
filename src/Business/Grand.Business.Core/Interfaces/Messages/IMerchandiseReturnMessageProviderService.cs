using Grand.Domain.Orders;
using Grand.Domain.Stores;

namespace Grand.Business.Core.Interfaces.Messages;

public interface IMerchandiseReturnMessageProviderService
{
    /// <summary>
    ///     Sends 'New Merchandise Return' message to a store owner
    /// </summary>
    /// <param name="merchandiseReturn">Merchandise return</param>
    /// <param name="order">Order</param>
    /// <param name="languageId">Message language identifier</param>
    /// <returns>Queued email identifier</returns>
    /// <param name="host">
    ///     Host of the storefront request; links use it when it is one of the store's domains, else the primary domain
    /// </param>
    Task<int> SendNewMerchandiseReturnStoreOwnerMessage(MerchandiseReturn merchandiseReturn, Order order,
        string? languageId, DomainHost? host = null);

    /// <summary>
    ///     Sends the customer the message of the status the merchandise return reached (accepted, received, rejected,
    ///     completed), or the generic 'Merchandise Return status changed' one when that status has none, or it is
    ///     inactive or missing
    /// </summary>
    /// <param name="merchandiseReturn">Merchandise return</param>
    /// <param name="order">Order item</param>
    /// <param name="languageId">Message language identifier</param>
    /// <param name="statusNote">The note shown to the customer with the change, e.g. why the return was rejected</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendMerchandiseReturnStatusChangedCustomerMessage(MerchandiseReturn merchandiseReturn, Order order,
        string? languageId, string? statusNote = null);

    /// <summary>
    ///     Sends 'New Merchandise Return' message to a customer
    /// </summary>
    /// <param name="merchandiseReturn"></param>
    /// <param name="order"></param>
    /// <param name="languageId"></param>
    /// <returns></returns>
    /// <param name="host">
    ///     Host of the storefront request; links use it when it is one of the store's domains, else the primary domain
    /// </param>
    Task<int> SendNewMerchandiseReturnCustomerMessage(MerchandiseReturn merchandiseReturn, Order order,
        string? languageId, DomainHost? host = null);

    /// <summary>
    ///     Sends the acknowledgement of a withdrawal from the contract: the items the return covers and when it was
    ///     declared, to the address the withdrawal named
    /// </summary>
    /// <param name="merchandiseReturn">The return the withdrawal saved</param>
    /// <param name="order">Order</param>
    /// <param name="email">The order's address the withdrawal named for the acknowledgement</param>
    /// <param name="languageId">Language identifier</param>
    /// <param name="host">
    ///     Host of the storefront request; links use it when it is one of the store's domains, else the primary domain
    /// </param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendContractWithdrawalCustomerMessage(MerchandiseReturn merchandiseReturn, Order order, string email,
        string? languageId, DomainHost? host = null);

    /// <summary>
    ///     Sends a new merchandise return note added notification to a customer
    /// </summary>
    /// <param name="merchandiseReturn">Merchandise return</param>
    /// <param name="merchandiseReturnNote">Merchandise return note</param>
    /// <param name="order">Order</param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendNewMerchandiseReturnNoteAddedCustomerMessage(MerchandiseReturn merchandiseReturn,
        MerchandiseReturnNote merchandiseReturnNote, Order order);

    /// <summary>
    ///     Sends the store, and the vendor of a vendor's return, the message a customer wrote on a merchandise return
    /// </summary>
    /// <param name="merchandiseReturn">Merchandise return</param>
    /// <param name="merchandiseReturnNote">The customer's note</param>
    /// <param name="order">Order</param>
    /// <param name="languageId">Message language identifier</param>
    /// <param name="host">
    ///     Host of the storefront request; links use it when it is one of the store's domains, else the primary domain
    /// </param>
    /// <returns>Queued email identifier</returns>
    Task<int> SendNewMerchandiseReturnNoteAddedStoreOwnerMessage(MerchandiseReturn merchandiseReturn,
        MerchandiseReturnNote merchandiseReturnNote, Order order, string? languageId, DomainHost? host = null);
}
