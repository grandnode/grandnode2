using Grand.Business.Marketing.Events;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Customers;
using Grand.Domain.Messages;
using Grand.Infrastructure.Events;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Business.Marketing.Tests.Events;

[TestClass]
public class CustomerDeletedEventHandlerTests
{
    private readonly MongoDBRepositoryTest<ContactUs> _contactUsRepository;
    private readonly CustomerDeletedEventHandler _handler;

    public CustomerDeletedEventHandlerTests()
    {
        _contactUsRepository = new MongoDBRepositoryTest<ContactUs>();
        _handler = new CustomerDeletedEventHandler(_contactUsRepository);
    }

    [TestMethod]
    public async Task Handle_DeletesContactMessagesOfTheCustomer_KeepsOthers()
    {
        //Arrange
        var customer = new Customer();
        await _contactUsRepository.InsertAsync(new ContactUs {
            CustomerId = customer.Id, Email = "a@example.com", FullName = "A", Enquiry = "enquiry",
            IpAddress = "127.0.0.1"
        });
        await _contactUsRepository.InsertAsync(new ContactUs {
            CustomerId = "other", Email = "b@example.com", FullName = "B", Enquiry = "enquiry"
        });
        //Act
        await _handler.Handle(new EntityDeleted<Customer>(customer), CancellationToken.None);
        //Assert
        Assert.AreEqual(0, _contactUsRepository.Table.Count(x => x.CustomerId == customer.Id));
        Assert.AreEqual(1, _contactUsRepository.Table.Count(x => x.CustomerId == "other"));
    }
}
