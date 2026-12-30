using Grand.Domain.Customers;

namespace Grand.Business.Core.Interfaces.Customers;

/// <summary>
///     Counts password sign-ins toward the lockout of CustomerSettings
/// </summary>
public interface ICustomerLoginAttemptService
{
    /// <summary>
    ///     Checks the password of the customer: a locked-out account is refused without checking it, a wrong password
    ///     counts toward the lockout and raises CustomerLoginFailedEvent
    /// </summary>
    /// <param name="customer">Customer, as the request read it</param>
    /// <param name="password">Password given</param>
    /// <returns>Successful, WrongPassword or LockedOut</returns>
    Task<CustomerLoginResults> CheckPassword(Customer customer, string? password);

    /// <summary>
    ///     Saves the sign-in of the customer and clears the failed attempts and the lockout it got past
    /// </summary>
    /// <param name="customer">Customer, as the request read it before signing in</param>
    Task SignedIn(Customer customer);
}
