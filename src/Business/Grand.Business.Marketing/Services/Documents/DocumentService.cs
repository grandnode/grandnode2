using Grand.Business.Core.Interfaces.Marketing.Documents;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Documents;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;

namespace Grand.Business.Marketing.Services.Documents;

public class DocumentService : IDocumentService
{
    private readonly AccessControlConfig _accessControlConfig;
    private readonly IRepository<Document> _documentRepository;
    private readonly IMediator _mediator;

    public DocumentService(IRepository<Document> documentRepository, IMediator mediator,
        AccessControlConfig accessControlConfig)
    {
        _documentRepository = documentRepository;
        _mediator = mediator;
        _accessControlConfig = accessControlConfig;
    }

    public virtual async Task Delete(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);

        await _documentRepository.DeleteAsync(document);

        //event notification
        await _mediator.EntityDeleted(document);
    }

    public virtual async Task<IPagedList<Document>> GetAll(string? name = "", string? number = "", string? email = "",
        string? customerId = "", string username = "",
        Reference reference = Reference.None, string? objectId = "", string seId = "", int status = -1,
        int pageIndex = 0, int pageSize = int.MaxValue)
    {
        var query = from d in _documentRepository.Table
            select d;

        if (!string.IsNullOrWhiteSpace(name))
            query = query.Where(m => m.Name != null && m.Name.ToLower().Contains(name.ToLower()));

        if (!string.IsNullOrWhiteSpace(number))
            query = query.Where(m => m.Number != null && m.Number.ToLower().Contains(number.ToLower()));

        if (!string.IsNullOrWhiteSpace(email))
            query = query.Where(m => m.CustomerEmail == email.ToLower());

        if (!string.IsNullOrWhiteSpace(customerId))
            query = query.Where(m => m.CustomerId == customerId);

        if (!string.IsNullOrWhiteSpace(username))
            query = query.Where(m => m.Username == username);

        if (!string.IsNullOrWhiteSpace(objectId))
            query = query.Where(m => m.ObjectId == objectId);

        if (!string.IsNullOrWhiteSpace(seId))
            query = query.Where(m => m.SeId == seId);

        if (reference > 0)
            query = query.Where(m => m.ReferenceId == reference);

        if (status >= 0)
            query = query.Where(d => d.StatusId == (DocumentStatus)status);

        return await _documentRepository.PagedAsync(query, pageIndex, pageSize);
    }


    public virtual Task<Document?> GetById(string? id)
    {
        return _documentRepository.GetByIdAsync(id);
    }

    public virtual async Task Insert(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);

        await _documentRepository.InsertAsync(document);

        //event notification
        await _mediator.EntityInserted(document);
    }

    public virtual async Task Update(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);

        await _documentRepository.UpdateAsync(document);

        //event notification
        await _mediator.EntityUpdated(document);
    }

    public virtual async Task<IPagedList<Document>> GetByCustomer(Customer customer, string storeId,
        int pageIndex = 0, int pageSize = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(customer);
        ArgumentException.ThrowIfNullOrEmpty(customer.Id);

        var query = from d in _documentRepository.Table
            where d.CustomerId == customer.Id && d.Published
            select d;

        if (!_accessControlConfig.IgnoreAcl)
        {
            var allowedCustomerGroupsIds = customer.GetCustomerGroupIds();
            query = from d in query
                where !d.LimitedToGroups || allowedCustomerGroupsIds.Any(x => d.CustomerGroups.Contains(x))
                select d;
        }

        //Store acl
        if (!string.IsNullOrEmpty(storeId) && !_accessControlConfig.IgnoreStoreLimitations)
            query = from d in query
                where !d.LimitedToStores || d.Stores.Contains(storeId)
                select d;

        query = query.OrderBy(d => d.DisplayOrder).ThenBy(d => d.Id);
        return await _documentRepository.PagedAsync(query, pageIndex, pageSize);
    }
}