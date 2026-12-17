using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Data;
using Grand.Mediator;

namespace Grand.Business.Customers.Events.Handlers;

public class CustomerLoggedInEventHandler : INotificationHandler<CustomerLoggedInEvent>
{
    private readonly ICustomerService _customerService;
    private readonly IResourceLock _resourceLock;

    public CustomerLoggedInEventHandler(ICustomerService customerService, IResourceLock resourceLock)
    {
        _customerService = customerService;
        _resourceLock = resourceLock;
    }

    public async Task Handle(CustomerLoggedInEvent notification, CancellationToken cancellationToken)
    {
        if (notification.Customer == null) return;

        await using var _ = await _resourceLock.Acquire([$"CustomerLogin:{notification.Customer.Id}"],
            cancellationToken);

        //the customer of the request was read before the sign-in, a parallel wrong password may have locked it since
        var customer = await _customerService.GetCustomerById(notification.Customer.Id);
        if (customer == null) return;

        //save last login date
        customer.LastLoginDateUtc = DateTime.UtcNow;
        //a lockout set meanwhile stays: the sign-in must not clear it
        if (!(customer.CannotLoginUntilDateUtc > DateTime.UtcNow))
        {
            customer.FailedLoginAttempts = 0;
            customer.CannotLoginUntilDateUtc = null;
        }

        await _customerService.UpdateCustomerLastLoginDate(customer);
    }
}
