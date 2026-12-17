using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Customers.Events.Handlers;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Customers.Tests.Handler;

[TestClass]
public class CustomerLoggedInNotificationHandlerTests
{
    private Mock<ICustomerService> _cumstomerServiceMock;
    private CustomerLoggedInEventHandler _handler;

    public CustomerLoggedInNotificationHandlerTests()
    {
        _cumstomerServiceMock = new Mock<ICustomerService>();
        _handler = new CustomerLoggedInEventHandler(_cumstomerServiceMock.Object, new InMemoryResourceLock());
    }

    [TestMethod]
    public async Task HandleTest()
    {
        //Arrange
        var customer = new Customer {
            FailedLoginAttempts = 1,
            CannotLoginUntilDateUtc = DateTime.UtcNow.AddMinutes(-1)
        };
        _cumstomerServiceMock.Setup(c => c.GetCustomerById(customer.Id)).ReturnsAsync(customer);
        //Act
        await _handler.Handle(new CustomerLoggedInEvent(customer, new Customer(), "", new Language()),
            CancellationToken.None);

        //Assert
        Assert.AreEqual(0, customer.FailedLoginAttempts);
        Assert.IsNull(customer.CannotLoginUntilDateUtc);
        _cumstomerServiceMock.Verify(c => c.UpdateCustomerLastLoginDate(customer), Times.Once);
    }

    [TestMethod]
    public async Task HandleTest_LockoutSetMeanwhile_IsKept()
    {
        //Arrange: a parallel wrong password locked the account after this request read its copy
        var read = new Customer { Id = "c1", FailedLoginAttempts = 9 };
        var stored = new Customer { Id = "c1", CannotLoginUntilDateUtc = DateTime.UtcNow.AddMinutes(10) };
        _cumstomerServiceMock.Setup(c => c.GetCustomerById("c1")).ReturnsAsync(stored);
        //Act
        await _handler.Handle(new CustomerLoggedInEvent(read, new Customer(), "", new Language()),
            CancellationToken.None);

        //Assert
        Assert.IsTrue(stored.CannotLoginUntilDateUtc > DateTime.UtcNow);
        _cumstomerServiceMock.Verify(c => c.UpdateCustomerLastLoginDate(stored), Times.Once);
    }
}
