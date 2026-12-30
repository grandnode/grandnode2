using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Marketing.Newsletters;
using Grand.Business.Marketing.Events;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Customers;
using Grand.Domain.Messages;
using Grand.Infrastructure.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Marketing.Tests.Events;

[TestClass]
public class CustomerDeletedNewsletterEventHandlerTests
{
    private const string Email = "customer@example.com";
    private readonly CustomerConfig _customerConfig = new();
    private readonly MongoDBRepositoryTest<Customer> _customerRepository;
    private readonly CustomerDeletedNewsletterEventHandler _handler;
    private readonly Mock<INewsLetterSubscriptionService> _newsLetterSubscriptionServiceMock;
    private readonly MongoDBRepositoryTest<NewsLetterSubscription> _subscriptionRepository;

    public CustomerDeletedNewsletterEventHandlerTests()
    {
        _subscriptionRepository = new MongoDBRepositoryTest<NewsLetterSubscription>();
        _customerRepository = new MongoDBRepositoryTest<Customer>();
        _newsLetterSubscriptionServiceMock = new Mock<INewsLetterSubscriptionService>();
        _handler = new CustomerDeletedNewsletterEventHandler(_subscriptionRepository, _customerRepository,
            _newsLetterSubscriptionServiceMock.Object, _customerConfig);
    }

    private async Task<NewsLetterSubscription> Subscribe(string email, string storeId, string? customerId = null)
    {
        var subscription = new NewsLetterSubscription { Email = email, StoreId = storeId, CustomerId = customerId };
        await _subscriptionRepository.InsertAsync(subscription);
        return subscription;
    }

    private void VerifyDeleted(NewsLetterSubscription subscription, Times times)
    {
        _newsLetterSubscriptionServiceMock.Verify(n => n.DeleteNewsLetterSubscription(
            It.Is<NewsLetterSubscription>(s => s.Id == subscription.Id), It.IsAny<bool>()), times);
    }

    [TestMethod]
    public async Task Handle_RemovesSubscriptionsOfTheEmailInEveryStoreAndOfTheAccount_KeepsOthers()
    {
        //Arrange
        var customer = new Customer { Email = "DELETED_@1.COM", Deleted = true };
        var store1 = await Subscribe(Email, "store-1", "guest");
        var store2 = await Subscribe("Customer@Example.com", "store-2");
        var linked = await Subscribe("old@example.com", "store-3", customer.Id);
        var other = await Subscribe("other@example.com", "store-1", "other");
        //Act
        await _handler.Handle(new CustomerDeletedEvent(customer, Email), CancellationToken.None);
        //Assert
        VerifyDeleted(store1, Times.Once());
        VerifyDeleted(store2, Times.Once());
        VerifyDeleted(linked, Times.Once());
        VerifyDeleted(other, Times.Never());
    }

    [TestMethod]
    public async Task Handle_WhenAnotherAccountHasTheEmail_RemovesOnlyTheSubscriptionsOfTheAccount()
    {
        //Arrange
        await _customerRepository.InsertAsync(new Customer { Email = Email, StoreId = "store-2" });
        var customer = new Customer { Email = "DELETED_@1.COM", Deleted = true };
        var byEmail = await Subscribe(Email, "store-2", "holder");
        var linked = await Subscribe(Email, "store-1", customer.Id);
        //Act
        await _handler.Handle(new CustomerDeletedEvent(customer, Email), CancellationToken.None);
        //Assert
        VerifyDeleted(byEmail, Times.Never());
        VerifyDeleted(linked, Times.Once());
    }

    [TestMethod]
    public async Task Handle_PerStore_WhenAnotherStoresAccountHasTheEmail_KeepsOnlyThatStoresSubscription()
    {
        //Arrange
        _customerConfig.RegisterCustomersPerStore = true;
        await _customerRepository.InsertAsync(new Customer { Email = Email, StoreId = "store-2" });
        var customer = new Customer { Email = "DELETED_@1.COM", StoreId = "store-1", Deleted = true };
        var ownStore = await Subscribe(Email, "store-1", "guest");
        var holderStore = await Subscribe(Email, "store-2", "holder");
        //Act
        await _handler.Handle(new CustomerDeletedEvent(customer, Email), CancellationToken.None);
        //Assert
        VerifyDeleted(ownStore, Times.Once());
        VerifyDeleted(holderStore, Times.Never());
    }

    [TestMethod]
    public async Task Handle_PerStore_WhenAStoreIndependentAccountHasTheEmail_KeepsTheSubscriptionsOfTheEmail()
    {
        //Arrange
        _customerConfig.RegisterCustomersPerStore = true;
        await _customerRepository.InsertAsync(new Customer { Email = Email, StoreId = "" });
        var customer = new Customer { Email = "DELETED_@1.COM", StoreId = "store-1", Deleted = true };
        var byEmail = await Subscribe(Email, "store-1", "guest");
        //Act
        await _handler.Handle(new CustomerDeletedEvent(customer, Email), CancellationToken.None);
        //Assert
        VerifyDeleted(byEmail, Times.Never());
    }

    [TestMethod]
    public async Task Handle_WithoutEmail_RemovesTheSubscriptionsOfTheAccount()
    {
        //Arrange
        var customer = new Customer { Deleted = true };
        var linked = await Subscribe(Email, "store-1", customer.Id);
        var other = await Subscribe("other@example.com", "store-1", "other");
        //Act
        await _handler.Handle(new CustomerDeletedEvent(customer, null), CancellationToken.None);
        //Assert
        VerifyDeleted(linked, Times.Once());
        VerifyDeleted(other, Times.Never());
    }
}
