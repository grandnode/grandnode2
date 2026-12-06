using Grand.Domain;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Documents;

namespace Grand.Business.Core.Interfaces.Marketing.Documents;

public interface IDocumentService
{
    /// <summary>
    ///     Gets a document
    /// </summary>
    /// <param name="id">document identifier</param>
    /// <returns>Document</returns>
    Task<Document?> GetById(string? id);

    /// <summary>
    ///     Gets all documents
    /// </summary>
    /// <returns>Documents</returns>
    Task<IPagedList<Document>> GetAll(string? name = "", string? number = "", string? email = "",
        string? customerId = "", string username = "",
        Reference reference = Reference.None, string? objectId = "", string seId = "", int status = -1,
        int pageIndex = 0, int pageSize = int.MaxValue);

    /// <summary>
    ///     Insert a document
    /// </summary>
    /// <param name="document">Document</param>
    Task Insert(Document document);

    /// <summary>
    ///     Update a document type
    /// </summary>
    /// <param name="document">Document</param>
    Task Update(Document document);

    /// <summary>
    ///     Delete a document type
    /// </summary>
    /// <param name="document">Document</param>
    Task Delete(Document document);

    /// <summary>
    ///     Gets the published documents of a customer that the customer's groups may see in a store
    /// </summary>
    /// <param name="customer">Customer</param>
    /// <param name="storeId">Store identifier</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <returns>Documents ordered by display order</returns>
    Task<IPagedList<Document>> GetByCustomer(Customer customer, string storeId, int pageIndex = 0,
        int pageSize = int.MaxValue);
}