using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Messages.Events;
using Grand.Data;
using Grand.Domain.Customers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Messages.Tests.Events;

[TestClass]
public class CustomerDeletedQueuedEmailEventHandlerTests
{
    private const string Email = "customer@example.com";
    private readonly List<Customer> _customers = [];
    private readonly CustomerDeletedQueuedEmailEventHandler _handler;
    private readonly Mock<IQueuedEmailService> _queuedEmailService = new();

    public CustomerDeletedQueuedEmailEventHandlerTests()
    {
        var customerRepository = new Mock<IRepository<Customer>>();
        customerRepository.Setup(c => c.Table).Returns(() => _customers.AsQueryable());
        customerRepository.Setup(c => c.AnyAsync(It.IsAny<IQueryable<Customer>>(), It.IsAny<CancellationToken>()))
            .Returns((IQueryable<Customer> query, CancellationToken _) => Task.FromResult(query.Any()));
        _handler = new CustomerDeletedQueuedEmailEventHandler(customerRepository.Object, _queuedEmailService.Object);
    }

    [TestMethod]
    public async Task Handle_DeletesTheEmailsSentToTheAddressTheAccountHad()
    {
        var customer = new Customer { Email = "DELETED_@1.COM", Deleted = true };
        _customers.Add(customer);

        await _handler.Handle(new CustomerDeletedEvent(customer, Email), CancellationToken.None);

        _queuedEmailService.Verify(c => c.DeleteCustomerEmail(Email), Times.Once);
    }

    [TestMethod]
    public async Task Handle_WhenAnotherAccountHasTheEmail_KeepsTheEmails()
    {
        //the same e-mail registered in another store
        _customers.Add(new Customer { Email = Email, StoreId = "store-2" });
        var customer = new Customer { Email = "DELETED_@1.COM", Deleted = true };

        await _handler.Handle(new CustomerDeletedEvent(customer, Email), CancellationToken.None);

        _queuedEmailService.Verify(c => c.DeleteCustomerEmail(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_WhenADeletedAccountHadTheEmail_DeletesTheEmails()
    {
        _customers.Add(new Customer { Email = Email, Deleted = true });
        var customer = new Customer { Email = "DELETED_@1.COM", Deleted = true };

        await _handler.Handle(new CustomerDeletedEvent(customer, Email), CancellationToken.None);

        _queuedEmailService.Verify(c => c.DeleteCustomerEmail(Email), Times.Once);
    }

    [TestMethod]
    public async Task Handle_WithoutEmail_DeletesNothing()
    {
        await _handler.Handle(new CustomerDeletedEvent(new Customer { Deleted = true }, null), CancellationToken.None);

        _queuedEmailService.Verify(c => c.DeleteCustomerEmail(It.IsAny<string>()), Times.Never);
    }
}
