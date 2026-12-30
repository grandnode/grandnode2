using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Marketing.Newsletters;
using Grand.Data;
using Grand.Domain.Customers;
using Grand.Domain.Messages;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;

namespace Grand.Business.Marketing.Events;

/// <summary>
///     Removes the newsletter subscriptions of a deleted customer in every store: the ones linked to the account and
///     the ones of the e-mail it had, except in a store where another account still has that e-mail
/// </summary>
public class CustomerDeletedNewsletterEventHandler : INotificationHandler<CustomerDeletedEvent>
{
    private readonly CustomerConfig _customerConfig;
    private readonly IRepository<Customer> _customerRepository;
    private readonly INewsLetterSubscriptionService _newsLetterSubscriptionService;
    private readonly IRepository<NewsLetterSubscription> _subscriptionRepository;

    public CustomerDeletedNewsletterEventHandler(IRepository<NewsLetterSubscription> subscriptionRepository,
        IRepository<Customer> customerRepository,
        INewsLetterSubscriptionService newsLetterSubscriptionService,
        CustomerConfig customerConfig)
    {
        _subscriptionRepository = subscriptionRepository;
        _customerRepository = customerRepository;
        _newsLetterSubscriptionService = newsLetterSubscriptionService;
        _customerConfig = customerConfig;
    }

    public async Task Handle(CustomerDeletedEvent notification, CancellationToken cancellationToken)
    {
        var customerId = notification.Customer.Id;
        var email = notification.Email?.Trim().ToLowerInvariant();

        var query = string.IsNullOrEmpty(email)
            ? _subscriptionRepository.Table.Where(x => x.CustomerId == customerId)
            : _subscriptionRepository.Table.Where(x => x.CustomerId == customerId || x.Email.ToLower() == email);
        var subscriptions = await _subscriptionRepository.ToListAsync(query, cancellationToken);
        if (subscriptions.Count == 0)
            return;

        //the stores of the other accounts that still have the e-mail: the same e-mail registered in another store,
        //or the account that won a race to register it
        IList<string?> holderStores = [];
        if (!string.IsNullOrEmpty(email))
        {
            var holders = _customerRepository.Table.Where(x => x.Email == email && !x.Deleted && x.Id != customerId)
                .Select(x => x.StoreId);
            holderStores = await _customerRepository.ToListAsync(holders, cancellationToken);
        }

        foreach (var subscription in subscriptions)
        {
            if (subscription.CustomerId != customerId && HasHolder(holderStores, subscription.StoreId))
                continue;

            await _newsLetterSubscriptionService.DeleteNewsLetterSubscription(subscription);
        }
    }

    /// <summary>
    ///     Whether another account has the e-mail in the subscription's store: without per-store identity the e-mail
    ///     is one account's in every store, with it a store-independent account has it in every store
    /// </summary>
    private bool HasHolder(IList<string?> holderStores, string? storeId)
    {
        return _customerConfig.RegisterCustomersPerStore
            ? holderStores.Any(x => string.IsNullOrEmpty(x) || x == storeId)
            : holderStores.Count > 0;
    }
}
