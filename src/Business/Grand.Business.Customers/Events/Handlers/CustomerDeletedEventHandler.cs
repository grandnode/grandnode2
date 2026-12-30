using Grand.Data;
using Grand.Domain.Customers;
using Grand.Infrastructure.Events;
using Grand.Mediator;

namespace Grand.Business.Customers.Events.Handlers;

/// <summary>
///     Erases the notes and the password history of a deleted customer
/// </summary>
public class CustomerDeletedEventHandler : INotificationHandler<EntityDeleted<Customer>>
{
    private readonly IRepository<CustomerHistoryPassword> _customerHistoryPasswordRepository;
    private readonly IRepository<CustomerNote> _customerNoteRepository;

    public CustomerDeletedEventHandler(IRepository<CustomerNote> customerNoteRepository,
        IRepository<CustomerHistoryPassword> customerHistoryPasswordRepository)
    {
        _customerNoteRepository = customerNoteRepository;
        _customerHistoryPasswordRepository = customerHistoryPasswordRepository;
    }

    public async Task Handle(EntityDeleted<Customer> notification, CancellationToken cancellationToken)
    {
        var customerId = notification.Entity.Id;
        await _customerNoteRepository.DeleteManyAsync(x => x.CustomerId == customerId);
        await _customerHistoryPasswordRepository.DeleteManyAsync(x => x.CustomerId == customerId);
    }
}
