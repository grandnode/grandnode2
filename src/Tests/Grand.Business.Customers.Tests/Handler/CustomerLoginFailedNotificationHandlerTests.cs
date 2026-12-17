using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Customers.Events.Handlers;
using Grand.Domain.Customers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Customers.Tests.Handler;

[TestClass]
public class CustomerLoginFailedNotificationHandlerTests
{
    private Mock<ICustomerService> _customerServiceMock;
    private CustomerSettings _customerSettings;
    private CustomerLoginFailedEventHandler _handler;

    public CustomerLoginFailedNotificationHandlerTests()
    {
        _customerServiceMock = new Mock<ICustomerService>();
        _customerSettings = new CustomerSettings { FailedPasswordAllowedAttempts = 10, FailedPasswordLockoutMinutes = 10 };
        _handler = new CustomerLoginFailedEventHandler(_customerServiceMock.Object, _customerSettings,
            new InMemoryResourceLock());
    }

    private void Stores(Customer stored) =>
        _customerServiceMock.Setup(c => c.GetCustomerById(stored.Id)).ReturnsAsync(stored);

    [TestMethod]
    public async Task HandleTest_FailedLoginAttempts_Inc()
    {
        //Arrange
        var customer = new Customer {
            FailedLoginAttempts = 1,
            CannotLoginUntilDateUtc = null
        };
        Stores(customer);
        //Act
        await _handler.Handle(new CustomerLoginFailedEvent(customer), CancellationToken.None);

        //Assert
        Assert.AreEqual(2, customer.FailedLoginAttempts);
        _customerServiceMock.Verify(c => c.UpdateCustomerLastLoginDate(customer), Times.Once);
    }

    [TestMethod]
    public async Task HandleTest_CannotLoginUntilDate_Set()
    {
        //Arrange
        var customer = new Customer {
            FailedLoginAttempts = 10,
            CannotLoginUntilDateUtc = null
        };
        Stores(customer);
        //Act
        await _handler.Handle(new CustomerLoginFailedEvent(customer), CancellationToken.None);

        //Assert
        Assert.IsNotNull(customer.CannotLoginUntilDateUtc);
        _customerServiceMock.Verify(c => c.UpdateCustomerLastLoginDate(customer), Times.Once);
    }

    [TestMethod]
    public async Task HandleTest_CountsFromTheStoredCustomer_NotTheOneOfTheRequest()
    {
        //Arrange: a parallel request advanced the counter after this request read its copy
        var stored = new Customer { Id = "c1", FailedLoginAttempts = 4 };
        var read = new Customer { Id = "c1", FailedLoginAttempts = 1 };
        Stores(stored);
        //Act
        await _handler.Handle(new CustomerLoginFailedEvent(read), CancellationToken.None);

        //Assert
        Assert.AreEqual(5, stored.FailedLoginAttempts);
    }

    [TestMethod]
    public async Task HandleTest_ParallelFailures_AllCountedAndLockOutAtTheLimit()
    {
        //Arrange: a store that hands out copies and keeps what was written, with a gap between read and write
        var stored = new Customer { Id = "c1" };
        _customerServiceMock.Setup(c => c.GetCustomerById("c1")).Returns(async () => {
            var copy = new Customer {
                Id = stored.Id,
                FailedLoginAttempts = stored.FailedLoginAttempts,
                CannotLoginUntilDateUtc = stored.CannotLoginUntilDateUtc
            };
            await Task.Delay(5);
            return copy;
        });
        _customerServiceMock.Setup(c => c.UpdateCustomerLastLoginDate(It.IsAny<Customer>()))
            .Returns<Customer>(async c => {
                await Task.Delay(5);
                stored.FailedLoginAttempts = c.FailedLoginAttempts;
                stored.CannotLoginUntilDateUtc = c.CannotLoginUntilDateUtc;
            });

        //Act: nine wrong passwords at once stay below the limit of 10
        await Task.WhenAll(Enumerable.Range(0, 9).Select(_ =>
            _handler.Handle(new CustomerLoginFailedEvent(new Customer { Id = "c1" }), CancellationToken.None)));

        //Assert
        Assert.AreEqual(9, stored.FailedLoginAttempts);
        Assert.IsNull(stored.CannotLoginUntilDateUtc);

        //Act: the tenth one reaches the limit
        await _handler.Handle(new CustomerLoginFailedEvent(new Customer { Id = "c1" }), CancellationToken.None);

        //Assert
        Assert.AreEqual(0, stored.FailedLoginAttempts);
        Assert.IsTrue(stored.CannotLoginUntilDateUtc > DateTime.UtcNow);
    }
}
