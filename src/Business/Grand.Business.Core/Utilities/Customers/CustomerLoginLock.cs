namespace Grand.Business.Core.Utilities.Customers;

/// <summary>
///     The resource lock key every writer of a customer's sign-in fields (failed attempts, lockout, last login date)
///     holds
/// </summary>
public static class CustomerLoginLock
{
    public static string Key(string customerId)
    {
        return $"CustomerLogin:{customerId}";
    }
}
