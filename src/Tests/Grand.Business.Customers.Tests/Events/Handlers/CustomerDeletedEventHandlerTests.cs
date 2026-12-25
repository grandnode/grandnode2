using Grand.Business.Customers.Events.Handlers;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Customers;
using Grand.Infrastructure.Events;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Business.Customers.Tests.Events.Handlers;

[TestClass]
public class CustomerDeletedEventHandlerTests
{
    private readonly CustomerDeletedEventHandler _handler;
    private readonly MongoDBRepositoryTest<CustomerHistoryPassword> _historyPasswordRepository;
    private readonly MongoDBRepositoryTest<CustomerNote> _noteRepository;

    public CustomerDeletedEventHandlerTests()
    {
        _noteRepository = new MongoDBRepositoryTest<CustomerNote>();
        _historyPasswordRepository = new MongoDBRepositoryTest<CustomerHistoryPassword>();
        _handler = new CustomerDeletedEventHandler(_noteRepository, _historyPasswordRepository);
    }

    [TestMethod]
    public async Task Handle_DeletesNotesAndPasswordHistoryOfTheCustomer_KeepsOthers()
    {
        //Arrange
        var customer = new Customer();
        await _noteRepository.InsertAsync(new CustomerNote { CustomerId = customer.Id, Note = "note" });
        await _noteRepository.InsertAsync(new CustomerNote { CustomerId = "other", Note = "note" });
        await _historyPasswordRepository.InsertAsync(
            new CustomerHistoryPassword { CustomerId = customer.Id, Password = "1" });
        await _historyPasswordRepository.InsertAsync(new CustomerHistoryPassword { CustomerId = "other", Password = "2" });
        //Act
        await _handler.Handle(new EntityDeleted<Customer>(customer), CancellationToken.None);
        //Assert
        Assert.AreEqual(0, _noteRepository.Table.Count(x => x.CustomerId == customer.Id));
        Assert.AreEqual(1, _noteRepository.Table.Count(x => x.CustomerId == "other"));
        Assert.AreEqual(0, _historyPasswordRepository.Table.Count(x => x.CustomerId == customer.Id));
        Assert.AreEqual(1, _historyPasswordRepository.Table.Count(x => x.CustomerId == "other"));
    }
}
