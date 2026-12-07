using Grand.Data;
using Grand.Domain.Customers;
using Grand.Domain.Messages;
using Grand.Domain.PushNotifications;
using Grand.Infrastructure.Events;
using Grand.Mediator;

namespace Grand.Business.Marketing.Events;

/// <summary>
///     Erases the contact form messages and the push notification registrations of a deleted customer
/// </summary>
public class CustomerDeletedEventHandler : INotificationHandler<EntityDeleted<Customer>>
{
    private readonly IRepository<ContactUs> _contactUsRepository;
    private readonly IRepository<PushRegistration> _pushRegistrationRepository;

    public CustomerDeletedEventHandler(IRepository<ContactUs> contactUsRepository,
        IRepository<PushRegistration> pushRegistrationRepository)
    {
        _contactUsRepository = contactUsRepository;
        _pushRegistrationRepository = pushRegistrationRepository;
    }

    public async Task Handle(EntityDeleted<Customer> notification, CancellationToken cancellationToken)
    {
        var customerId = notification.Entity.Id;
        await _contactUsRepository.DeleteManyAsync(x => x.CustomerId == customerId);
        await _pushRegistrationRepository.DeleteManyAsync(x => x.CustomerId == customerId);
    }
}
