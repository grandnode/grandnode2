using Grand.Domain.Customers;
using Grand.Mediator;

namespace Grand.Business.Core.Events.Customers;

/// <summary>
///     Customer deleted event, published after the personal data of the account was erased
/// </summary>
public class CustomerDeletedEvent : INotification
{
    public CustomerDeletedEvent(Customer customer, string? email)
    {
        Customer = customer;
        Email = email;
    }

    /// <summary>
    ///     Customer, already anonymized
    /// </summary>
    public Customer Customer { get; }

    /// <summary>
    ///     E-mail the account had before it was deleted; null when it had none
    /// </summary>
    public string? Email { get; }
}
