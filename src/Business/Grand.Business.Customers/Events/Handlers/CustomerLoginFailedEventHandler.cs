using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Data;
using Grand.Domain.Customers;
using Grand.Mediator;

namespace Grand.Business.Customers.Events.Handlers;

public class CustomerLoginFailedEventHandler : INotificationHandler<CustomerLoginFailedEvent>
{
    private readonly ICustomerService _customerService;
    private readonly CustomerSettings _customerSettings;
    private readonly IResourceLock _resourceLock;

    public CustomerLoginFailedEventHandler(ICustomerService customerService, CustomerSettings customerSettings,
        IResourceLock resourceLock)
    {
        _customerService = customerService;
        _customerSettings = customerSettings;
        _resourceLock = resourceLock;
    }

    public async Task Handle(CustomerLoginFailedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.Customer == null) return;

        //parallel wrong passwords of one account would each read the same count and write the same count + 1
        await using var _ = await _resourceLock.Acquire([$"CustomerLogin:{notification.Customer.Id}"],
            cancellationToken);

        //the customer of the request was read before the password check, a parallel request may have changed it since
        var customer = await _customerService.GetCustomerById(notification.Customer.Id);
        if (customer == null) return;

        //wrong password
        customer.FailedLoginAttempts++;
        if (_customerSettings.FailedPasswordAllowedAttempts > 0 &&
            customer.FailedLoginAttempts >= _customerSettings.FailedPasswordAllowedAttempts)
        {
            //lock out
            customer.CannotLoginUntilDateUtc = DateTime.UtcNow.AddMinutes(_customerSettings.FailedPasswordLockoutMinutes);
            //reset the counter
            customer.FailedLoginAttempts = 0;
        }

        await _customerService.UpdateCustomerLastLoginDate(customer);
    }
}
