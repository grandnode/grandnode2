using Grand.Business.Marketing.Events;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Customers;
using Grand.Domain.Messages;
using Grand.Domain.PushNotifications;
using Grand.Infrastructure.Events;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Grand.Business.Marketing.Tests.Events;

[TestClass]
public class CustomerDeletedEventHandlerTests
{
    private readonly MongoDBRepositoryTest<ContactUs> _contactUsRepository;
    private readonly CustomerDeletedEventHandler _handler;
    private readonly MongoDBRepositoryTest<PushRegistration> _pushRegistrationRepository;

    public CustomerDeletedEventHandlerTests()
    {
        _contactUsRepository = new MongoDBRepositoryTest<ContactUs>();
        _pushRegistrationRepository = new MongoDBRepositoryTest<PushRegistration>();
        _handler = new CustomerDeletedEventHandler(_contactUsRepository, _pushRegistrationRepository);
    }

    [TestMethod]
    public async Task Handle_DeletesContactMessagesAndPushRegistrationsOfTheCustomer_KeepsOthers()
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
        await _pushRegistrationRepository.InsertAsync(new PushRegistration { CustomerId = customer.Id, Token = "1" });
        await _pushRegistrationRepository.InsertAsync(new PushRegistration { CustomerId = "other", Token = "2" });
        //Act
        await _handler.Handle(new EntityDeleted<Customer>(customer), CancellationToken.None);
        //Assert
        Assert.AreEqual(0, _contactUsRepository.Table.Count(x => x.CustomerId == customer.Id));
        Assert.AreEqual(1, _contactUsRepository.Table.Count(x => x.CustomerId == "other"));
        Assert.AreEqual(0, _pushRegistrationRepository.Table.Count(x => x.CustomerId == customer.Id));
        Assert.AreEqual(1, _pushRegistrationRepository.Table.Count(x => x.CustomerId == "other"));
    }
}
