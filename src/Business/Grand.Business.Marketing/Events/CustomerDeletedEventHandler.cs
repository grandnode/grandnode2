using Grand.Data;
using Grand.Domain.Customers;
using Grand.Domain.Messages;
using Grand.Infrastructure.Events;
using Grand.Mediator;

namespace Grand.Business.Marketing.Events;

/// <summary>
///     Erases the contact form messages of a deleted customer
/// </summary>
public class CustomerDeletedEventHandler : INotificationHandler<EntityDeleted<Customer>>
{
    private readonly IRepository<ContactUs> _contactUsRepository;

    public CustomerDeletedEventHandler(IRepository<ContactUs> contactUsRepository)
    {
        _contactUsRepository = contactUsRepository;
    }

    public async Task Handle(EntityDeleted<Customer> notification, CancellationToken cancellationToken)
    {
        var customerId = notification.Entity.Id;
        await _contactUsRepository.DeleteManyAsync(x => x.CustomerId == customerId);
    }
}
