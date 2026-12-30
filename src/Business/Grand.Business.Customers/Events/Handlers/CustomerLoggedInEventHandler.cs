using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Mediator;

namespace Grand.Business.Customers.Events.Handlers;

public class CustomerLoggedInEventHandler : INotificationHandler<CustomerLoggedInEvent>
{
    private readonly ICustomerLoginAttemptService _customerLoginAttemptService;

    public CustomerLoggedInEventHandler(ICustomerLoginAttemptService customerLoginAttemptService)
    {
        _customerLoginAttemptService = customerLoginAttemptService;
    }

    public async Task Handle(CustomerLoggedInEvent notification, CancellationToken cancellationToken)
    {
        if (notification.Customer == null) return;

        await _customerLoginAttemptService.SignedIn(notification.Customer);
    }
}