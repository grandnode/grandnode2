using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Utilities.Customers;
using Grand.Business.Customers.Services;
using Grand.Data;
using Grand.Domain.Customers;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Customers.Tests.Services;

[TestClass]
public class CustomerLoginAttemptServiceTests
{
    private const string Password = "pw";

    private Mock<ICustomerService> _customerServiceMock;
    private Mock<IEncryptionService> _encryptionServiceMock;
    private Mock<IMediator> _mediatorMock;
    private CustomerSettings _customerSettings;
    private IResourceLock _resourceLock;
    private Customer _stored;
    private int _passwordChecks;

    public CustomerLoginAttemptServiceTests()
    {
        _stored = new Customer { Id = "c1", PasswordFormatId = PasswordFormat.Clear, Password = Password };
        _customerServiceMock = new Mock<ICustomerService>();
        //a store that hands out copies and keeps what was written, with a gap between read and write
        _customerServiceMock.Setup(c => c.GetCustomerById("c1")).Returns(async () => {
            var copy = Copy(_stored);
            await Task.Delay(5);
            return copy;
        });
        _customerServiceMock.Setup(c => c.UpdateCustomerLastLoginDate(It.IsAny<Customer>()))
            .Returns<Customer>(async c => {
                await Task.Delay(5);
                _stored.LastLoginDateUtc = c.LastLoginDateUtc;
                _stored.FailedLoginAttempts = c.FailedLoginAttempts;
                _stored.CannotLoginUntilDateUtc = c.CannotLoginUntilDateUtc;
            });
        _encryptionServiceMock = new Mock<IEncryptionService>();
        _encryptionServiceMock.Setup(e => e.VerifyPassword(It.IsAny<string>(), It.IsAny<PasswordFormat>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HashedPasswordFormat>()))
            .Returns((string entered, PasswordFormat _, string stored, string _, HashedPasswordFormat _) => {
                Interlocked.Increment(ref _passwordChecks);
                return entered == stored;
            });
        _mediatorMock = new Mock<IMediator>();
        _customerSettings = new CustomerSettings { FailedPasswordAllowedAttempts = 10, FailedPasswordLockoutMinutes = 10 };
        _resourceLock = new InMemoryResourceLock();
    }

    private CustomerLoginAttemptService Service() =>
        new(_customerServiceMock.Object, _encryptionServiceMock.Object, _resourceLock, _mediatorMock.Object,
            _customerSettings);

    private static Customer Copy(Customer customer) => new() {
        Id = customer.Id,
        PasswordFormatId = customer.PasswordFormatId,
        Password = customer.Password,
        FailedLoginAttempts = customer.FailedLoginAttempts,
        CannotLoginUntilDateUtc = customer.CannotLoginUntilDateUtc,
        LastLoginDateUtc = customer.LastLoginDateUtc
    };

    private static Mock<IResourceLock> BusyLock()
    {
        var resourceLock = new Mock<IResourceLock>();
        resourceLock.Setup(l => l.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ResourceLockTimeoutException(CustomerLoginLock.Key("c1")));
        return resourceLock;
    }

    [TestMethod]
    public async Task CheckPassword_RightPassword_Successful()
    {
        var result = await Service().CheckPassword(Copy(_stored), Password);

        Assert.AreEqual(CustomerLoginResults.Successful, result);
        _customerServiceMock.Verify(c => c.UpdateCustomerLastLoginDate(It.IsAny<Customer>()), Times.Never);
    }

    [TestMethod]
    public async Task CheckPassword_WrongPassword_CountedAndReported()
    {
        _stored.FailedLoginAttempts = 1;

        var result = await Service().CheckPassword(Copy(_stored), "wrong");

        Assert.AreEqual(CustomerLoginResults.WrongPassword, result);
        Assert.AreEqual(2, _stored.FailedLoginAttempts);
        _mediatorMock.Verify(m => m.Publish(It.IsAny<CustomerLoginFailedEvent>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task CheckPassword_LastAllowedAttempt_LocksOut()
    {
        _stored.FailedLoginAttempts = 9;

        await Service().CheckPassword(Copy(_stored), "wrong");

        Assert.AreEqual(0, _stored.FailedLoginAttempts);
        Assert.IsTrue(_stored.CannotLoginUntilDateUtc > DateTime.UtcNow);
    }

    [TestMethod]
    public async Task CheckPassword_CountsFromTheStoredCustomer_NotTheOneOfTheRequest()
    {
        //a parallel request advanced the counter after this request read its copy
        var read = Copy(_stored);
        _stored.FailedLoginAttempts = 4;

        await Service().CheckPassword(read, "wrong");

        Assert.AreEqual(5, _stored.FailedLoginAttempts);
    }

    [TestMethod]
    public async Task CheckPassword_LockedOutWhenRead_RefusedWithoutCheckingThePassword()
    {
        _stored.CannotLoginUntilDateUtc = DateTime.UtcNow.AddMinutes(5);

        var result = await Service().CheckPassword(Copy(_stored), Password);

        Assert.AreEqual(CustomerLoginResults.LockedOut, result);
        Assert.AreEqual(0, _passwordChecks);
    }

    [TestMethod]
    public async Task CheckPassword_LockedOutMeanwhile_RefusedWithoutCheckingThePassword()
    {
        var read = Copy(_stored);
        _stored.CannotLoginUntilDateUtc = DateTime.UtcNow.AddMinutes(5);

        var result = await Service().CheckPassword(read, Password);

        Assert.AreEqual(CustomerLoginResults.LockedOut, result);
        Assert.AreEqual(0, _passwordChecks);
    }

    [TestMethod]
    public async Task CheckPassword_ParallelGuesses_NoMoreCheckedThanTheLimit()
    {
        //twenty wrong passwords at once, all read before any was counted
        var reads = Enumerable.Range(0, 20).Select(_ => Copy(_stored)).ToList();

        var results = await Task.WhenAll(reads.Select(read => Service().CheckPassword(read, "wrong")));

        Assert.AreEqual(10, _passwordChecks);
        Assert.AreEqual(10, results.Count(r => r == CustomerLoginResults.WrongPassword));
        Assert.AreEqual(10, results.Count(r => r == CustomerLoginResults.LockedOut));
        Assert.IsTrue(_stored.CannotLoginUntilDateUtc > DateTime.UtcNow);
    }

    [TestMethod]
    public async Task CheckPassword_LockoutDisabled_NeitherLockedNorCounted()
    {
        _customerSettings.FailedPasswordAllowedAttempts = 0;
        var resourceLock = new Mock<IResourceLock>();
        _resourceLock = resourceLock.Object;

        var result = await Service().CheckPassword(Copy(_stored), "wrong");

        Assert.AreEqual(CustomerLoginResults.WrongPassword, result);
        resourceLock.Verify(l => l.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _customerServiceMock.Verify(c => c.UpdateCustomerLastLoginDate(It.IsAny<Customer>()), Times.Never);
        _mediatorMock.Verify(m => m.Publish(It.IsAny<CustomerLoginFailedEvent>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task CheckPassword_LockKeptBusy_RefusedWithoutCheckingThePassword()
    {
        _resourceLock = BusyLock().Object;

        var result = await Service().CheckPassword(Copy(_stored), Password);

        Assert.AreEqual(CustomerLoginResults.LockedOut, result);
        Assert.AreEqual(0, _passwordChecks);
    }

    [TestMethod]
    public async Task CheckPassword_TakesTheLockOfTheCustomer()
    {
        var resourceLock = new Mock<IResourceLock>();
        resourceLock.Setup(l => l.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Mock<IAsyncDisposable>().Object);
        _resourceLock = resourceLock.Object;

        await Service().CheckPassword(Copy(_stored), "wrong");

        resourceLock.Verify(l => l.Acquire(It.Is<IEnumerable<string>>(k => k.Single() == "CustomerLogin:c1"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task SignedIn_ClearsTheFailedAttemptsAndAnEndedLockout()
    {
        _stored.FailedLoginAttempts = 3;
        _stored.CannotLoginUntilDateUtc = DateTime.UtcNow.AddMinutes(-1);

        await Service().SignedIn(Copy(_stored));

        Assert.AreEqual(0, _stored.FailedLoginAttempts);
        Assert.IsNull(_stored.CannotLoginUntilDateUtc);
        Assert.IsNotNull(_stored.LastLoginDateUtc);
    }

    [TestMethod]
    public async Task SignedIn_LockoutSetMeanwhile_IsKept()
    {
        //a parallel wrong password locked the account after this sign-in read it
        var read = Copy(_stored);
        _stored.CannotLoginUntilDateUtc = DateTime.UtcNow.AddMinutes(10);

        await Service().SignedIn(read);

        Assert.IsTrue(_stored.CannotLoginUntilDateUtc > DateTime.UtcNow);
        Assert.IsNotNull(_stored.LastLoginDateUtc);
    }

    [TestMethod]
    public async Task SignedIn_PastTheLockoutItRead_ClearsIt()
    {
        //an external sign-in does not stop at the lockout, and has always cleared it
        _stored.FailedLoginAttempts = 3;
        _stored.CannotLoginUntilDateUtc = DateTime.UtcNow.AddMinutes(10);

        await Service().SignedIn(Copy(_stored));

        Assert.AreEqual(0, _stored.FailedLoginAttempts);
        Assert.IsNull(_stored.CannotLoginUntilDateUtc);
    }

    [TestMethod]
    public async Task SignedIn_LockKeptBusy_DoesNotThrow()
    {
        _resourceLock = BusyLock().Object;

        await Service().SignedIn(Copy(_stored));

        _customerServiceMock.Verify(c => c.UpdateCustomerLastLoginDate(It.IsAny<Customer>()), Times.Never);
    }
}
