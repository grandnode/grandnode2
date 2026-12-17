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
    private Mock<ICustomerLoginAttemptService> _loginAttemptsMock;
    private CustomerLoggedInEventHandler _handler;

    public CustomerLoggedInNotificationHandlerTests()
    {
        _loginAttemptsMock = new Mock<ICustomerLoginAttemptService>();
        _handler = new CustomerLoggedInEventHandler(_loginAttemptsMock.Object);
    }

    [TestMethod]
    public async Task HandleTest()
    {
        //Arrange
        var customer = new Customer();
        //Act
        await _handler.Handle(new CustomerLoggedInEvent(customer, new Customer(), "", new Language()),
            CancellationToken.None);

        //Assert
        _loginAttemptsMock.Verify(s => s.SignedIn(customer), Times.Once);
    }
}
