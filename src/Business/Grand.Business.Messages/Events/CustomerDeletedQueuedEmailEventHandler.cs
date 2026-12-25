using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Data;
using Grand.Domain.Customers;
using Grand.Mediator;

namespace Grand.Business.Messages.Events;

/// <summary>
///     Deletes the queued e-mails sent to a deleted customer, whoever deleted the account. A queued e-mail names no
///     store, so the e-mails stay while another account still has that e-mail address
/// </summary>
public class CustomerDeletedQueuedEmailEventHandler : INotificationHandler<CustomerDeletedEvent>
{
    private readonly IRepository<Customer> _customerRepository;
    private readonly IQueuedEmailService _queuedEmailService;

    public CustomerDeletedQueuedEmailEventHandler(IRepository<Customer> customerRepository,
        IQueuedEmailService queuedEmailService)
    {
        _customerRepository = customerRepository;
        _queuedEmailService = queuedEmailService;
    }

    public async Task Handle(CustomerDeletedEvent notification, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(notification.Email))
            return;

        var customerId = notification.Customer.Id;
        var email = notification.Email.ToLowerInvariant();
        var holders = _customerRepository.Table.Where(x => x.Email == email && !x.Deleted && x.Id != customerId);
        if (await _customerRepository.AnyAsync(holders, cancellationToken))
            return;

        await _queuedEmailService.DeleteCustomerEmail(notification.Email);
    }
}
