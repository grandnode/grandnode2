using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Utilities.Customers;
using Grand.Data;
using Grand.Domain.Customers;
using Grand.Mediator;

namespace Grand.Business.Customers.Services;

public class CustomerLoginAttemptService(
    ICustomerService customerService,
    IEncryptionService encryptionService,
    IResourceLock resourceLock,
    IMediator mediator,
    CustomerSettings customerSettings) : ICustomerLoginAttemptService
{
    public async Task<CustomerLoginResults> CheckPassword(Customer customer, string? password)
    {
        ArgumentNullException.ThrowIfNull(customer);

        //refused without the lock, so guesses at a locked-out account do not queue up for it
        if (customer.CannotLoginUntilDateUtc > DateTime.UtcNow)
            return CustomerLoginResults.LockedOut;

        if (customerSettings.FailedPasswordAllowedAttempts <= 0)
        {
            //no lockout, so nothing to count
            if (VerifyPassword(customer, password))
                return CustomerLoginResults.Successful;
        }
        else
        {
            try
            {
                //checked and counted under one lock: parallel guesses are checked one by one, each seeing the lockout
                //the ones before it set
                await using var _ = await resourceLock.Acquire([CustomerLoginLock.Key(customer.Id)]);

                var current = await customerService.GetCustomerById(customer.Id);
                if (current == null)
                    return CustomerLoginResults.WrongPassword;
                if (current.CannotLoginUntilDateUtc > DateTime.UtcNow)
                    return CustomerLoginResults.LockedOut;
                if (VerifyPassword(current, password))
                    return CustomerLoginResults.Successful;

                current.FailedLoginAttempts++;
                if (current.FailedLoginAttempts >= customerSettings.FailedPasswordAllowedAttempts)
                {
                    current.CannotLoginUntilDateUtc =
                        DateTime.UtcNow.AddMinutes(customerSettings.FailedPasswordLockoutMinutes);
                    current.FailedLoginAttempts = 0;
                }

                await customerService.UpdateCustomerLastLoginDate(current);
            }
            catch (ResourceLockTimeoutException)
            {
                //other guesses kept the account busy for the whole wait: refused without checking this one
                return CustomerLoginResults.LockedOut;
            }
        }

        await mediator.Publish(new CustomerLoginFailedEvent(customer, "wrong credentials"));
        return CustomerLoginResults.WrongPassword;
    }

    public async Task SignedIn(Customer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);

        try
        {
            await using var _ = await resourceLock.Acquire([CustomerLoginLock.Key(customer.Id)]);

            var current = await customerService.GetCustomerById(customer.Id);
            if (current == null)
                return;

            current.LastLoginDateUtc = DateTime.UtcNow;
            //a lockout set by a parallel request after this sign-in read the account stays
            if (!(current.CannotLoginUntilDateUtc > DateTime.UtcNow) ||
                current.CannotLoginUntilDateUtc == customer.CannotLoginUntilDateUtc)
            {
                current.FailedLoginAttempts = 0;
                current.CannotLoginUntilDateUtc = null;
            }

            await customerService.UpdateCustomerLastLoginDate(current);
        }
        catch (ResourceLockTimeoutException)
        {
            //the sign-in stands; the failed attempts and the last login date wait for the next one
        }
    }

    private bool VerifyPassword(Customer customer, string? password)
    {
        return encryptionService.VerifyPassword(password, customer.PasswordFormatId, customer.Password,
            customer.PasswordSalt, customerSettings.HashedPasswordFormat);
    }
}
