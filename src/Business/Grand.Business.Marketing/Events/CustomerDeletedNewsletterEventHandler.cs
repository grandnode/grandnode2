using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Marketing.Newsletters;
using Grand.Data;
using Grand.Domain.Customers;
using Grand.Domain.Messages;
using Grand.Mediator;

namespace Grand.Business.Marketing.Events;

/// <summary>
///     Removes the newsletter subscriptions of a deleted customer in every store: the ones linked to the account and
///     the ones of the e-mail it had
/// </summary>
public class CustomerDeletedNewsletterEventHandler : INotificationHandler<CustomerDeletedEvent>
{
    private readonly IRepository<Customer> _customerRepository;
    private readonly INewsLetterSubscriptionService _newsLetterSubscriptionService;
    private readonly IRepository<NewsLetterSubscription> _subscriptionRepository;

    public CustomerDeletedNewsletterEventHandler(IRepository<NewsLetterSubscription> subscriptionRepository,
        IRepository<Customer> customerRepository,
        INewsLetterSubscriptionService newsLetterSubscriptionService)
    {
        _subscriptionRepository = subscriptionRepository;
        _customerRepository = customerRepository;
        _newsLetterSubscriptionService = newsLetterSubscriptionService;
    }

    public async Task Handle(CustomerDeletedEvent notification, CancellationToken cancellationToken)
    {
        var customerId = notification.Customer.Id;
        var email = notification.Email?.Trim().ToLowerInvariant();

        //the e-mail keeps its subscriptions while another account still has it: the same e-mail registered
        //in another store, or the account that won a race to register it
        var byEmail = !string.IsNullOrEmpty(email);
        if (byEmail)
        {
            var holders = _customerRepository.Table.Where(x => x.Email == email && !x.Deleted && x.Id != customerId);
            byEmail = !await _customerRepository.AnyAsync(holders, cancellationToken);
        }

        var query = byEmail
            ? _subscriptionRepository.Table.Where(x => x.CustomerId == customerId || x.Email.ToLower() == email)
            : _subscriptionRepository.Table.Where(x => x.CustomerId == customerId);
        var subscriptions = await _subscriptionRepository.ToListAsync(query, cancellationToken);

        foreach (var subscription in subscriptions)
            await _newsLetterSubscriptionService.DeleteNewsLetterSubscription(subscription);
    }
}
