using Grand.Business.Authentication.Services;
using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Authentication;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Utilities.Authentication;
using Grand.Business.Core.Utilities.Customers;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Stores;
using Grand.Mediator;
using Grand.SharedKernel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Authentication.Tests.Services;

[TestClass]
public class ExternalAuthenticationServiceTests
{
    private Mock<ICustomerManagerService> _customerManagerServiceMock;
    private Mock<ICustomerService> _customerServiceMock;
    private IEnumerable<IExternalAuthenticationProvider> _externalAuthenticationProviders;
    private IRepository<ExternalAuthentication> _externalAuthenticationRecordRepository;

    private ExternalAuthenticationService _externalAuthenticationService;
    private Mock<IGroupService> _groupServiceMock;
    private Mock<IMediator> _mediatorMock;

    public ExternalAuthenticationServiceTests()
    {
        _customerServiceMock = new Mock<ICustomerService>();
        _groupServiceMock = new Mock<IGroupService>();
        _customerManagerServiceMock = new Mock<ICustomerManagerService>();
        _mediatorMock = new Mock<IMediator>();
        _externalAuthenticationRecordRepository = new MongoDBRepositoryTest<ExternalAuthentication>();
        _externalAuthenticationProviders = new List<IExternalAuthenticationProvider>
            { new ExternalAuthenticationProviderTest() };

        _externalAuthenticationService = CreateService(UserRegistrationType.Standard);
    }

    private ExternalAuthenticationService CreateService(UserRegistrationType userRegistrationType,
        bool usernamesEnabled = false)
    {
        var externalAuthenticationSetting = new ExternalAuthenticationSettings {
            ActiveAuthenticationMethodSystemNames = [
                "ExternalAuthenticationProviderTest"
            ]
        };

        return new ExternalAuthenticationService(_customerManagerServiceMock.Object, _customerServiceMock.Object,
            _groupServiceMock.Object, _mediatorMock.Object, _externalAuthenticationRecordRepository,
            _externalAuthenticationProviders,
            new CustomerSettings { UserRegistrationType = userRegistrationType, UsernamesEnabled = usernamesEnabled },
            externalAuthenticationSetting);
    }


    [TestMethod]
    public void LoadActiveAuthenticationProvidersTest()
    {
        //Act
        var result = _externalAuthenticationService.LoadActiveAuthenticationProviders(new Customer(), new Store());
        //Assert
        Assert.IsTrue(result.Any());
    }

    [TestMethod]
    public void LoadAuthenticationProviderBySystemNameTest()
    {
        //Act
        var result =
            _externalAuthenticationService.LoadAuthenticationProviderBySystemName("ExternalAuthenticationProviderTest");
        //Assert
        Assert.IsNotNull(result);
    }

    [TestMethod]
    public void LoadAllAuthenticationProvidersTest()
    {
        //Act
        var result = _externalAuthenticationService.LoadAllAuthenticationProviders();
        //Assert
        Assert.IsTrue(result.Any());
    }

    [TestMethod]
    public void AuthenticationProviderIsAvailableTest_Available()
    {
        //Act
        var result =
            _externalAuthenticationService.AuthenticationProviderIsAvailable("ExternalAuthenticationProviderTest",
                new Customer(), new Store());
        //Assert
        Assert.IsTrue(result);
    }

    [TestMethod]
    public void AuthenticationProviderIsAvailableTest_NotAvailable()
    {
        //Act
        var result = _externalAuthenticationService.AuthenticationProviderIsAvailable("123", new Customer(), new Store());
        //Assert
        Assert.IsFalse(result);
    }

    [TestMethod]
    public void LoadActiveAuthenticationProviders_NullCustomerOrStore_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() =>
            _externalAuthenticationService.LoadActiveAuthenticationProviders(null!, new Store()));
        Assert.ThrowsExactly<ArgumentNullException>(() =>
            _externalAuthenticationService.LoadActiveAuthenticationProviders(new Customer(), null!));
    }

    [TestMethod]
    public void AuthenticationProviderIsAvailable_NullCustomerOrStore_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() =>
            _externalAuthenticationService.AuthenticationProviderIsAvailable("ExternalAuthenticationProviderTest",
                null!, new Store()));
        Assert.ThrowsExactly<ArgumentNullException>(() =>
            _externalAuthenticationService.AuthenticationProviderIsAvailable("ExternalAuthenticationProviderTest",
                new Customer(), null!));
    }

    [TestMethod]
    public async Task Authenticate_AssociatedUserFromGuest_PublishesLoggedInEventWithPassedCustomerStoreAndLanguage()
    {
        var user = new Customer { Id = "user" };
        var guest = new Customer { Id = "guest" };
        var language = new Language { Id = "lang1" };
        _customerServiceMock.Setup(c => c.GetCustomerById("user")).ReturnsAsync(user);
        var parameters = new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "1" };
        await _externalAuthenticationService.AssociateCustomer(user, parameters);

        var result =
            await _externalAuthenticationService.Authenticate(parameters, guest, new Store { Id = "store1" }, language);

        _mediatorMock.Verify(m => m.Publish(It.Is<CustomerLoggedInEvent>(e =>
            e.Customer == user && e.PreviousCustomer == guest && e.StoreId == "store1" && e.Language == language),
            default), Times.Once);
        Assert.AreEqual(ExternalAuthStatus.LoggedIn, result.Status);
        Assert.AreSame(user, result.Customer);
    }

    [TestMethod]
    public async Task Authenticate_UnknownIdentity_RegistersPassedCustomerInPassedStore()
    {
        var guest = new Customer { Id = "guest" };
        var language = new Language { Id = "lang1" };
        var parameters = new ExternalAuthParam {
            ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "new", Email = "new@test.com"
        };

        var result =
            await _externalAuthenticationService.Authenticate(parameters, guest, new Store { Id = "store1" }, language);

        _customerManagerServiceMock.Verify(m => m.RegisterCustomer(It.Is<RegistrationRequest>(r =>
            r.Customer == guest && r.StoreId == "store1" && r.Email == "new@test.com")), Times.Once);
        _mediatorMock.Verify(m => m.Publish(It.Is<CustomerRegisteredEvent>(e =>
                e.Customer == guest && e.Language == language), default),
            Times.Once);
        Assert.AreEqual("guest", _externalAuthenticationRecordRepository.Table.Single().CustomerId);
        Assert.AreEqual(ExternalAuthStatus.Registered, result.Status);
        Assert.AreSame(guest, result.Customer);
    }

    [TestMethod]
    public async Task Authenticate_UnknownIdentityWithEmailOfExistingCustomer_RegistersNobody()
    {
        _customerServiceMock.Setup(c => c.GetCustomerByEmail("taken@test.com", "store1"))
            .ReturnsAsync(new Customer { Id = "existing", Email = "taken@test.com" });
        var guest = new Customer { Id = "guest" };
        var parameters = new ExternalAuthParam {
            ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "new", Email = "taken@test.com"
        };

        var result =
            await _externalAuthenticationService.Authenticate(parameters, guest, new Store { Id = "store1" }, new Language());

        Assert.AreEqual(ExternalAuthStatus.EmailAlreadyExists, result.Status);
        Assert.IsNull(result.Customer);
        _customerManagerServiceMock.Verify(m => m.RegisterCustomer(It.IsAny<RegistrationRequest>()), Times.Never);
        Assert.IsFalse(_externalAuthenticationRecordRepository.Table.Any());
    }

    [TestMethod]
    public async Task Authenticate_UnknownIdentityWithEmailUsedAsUsername_RegistersNobody()
    {
        _customerServiceMock.Setup(c => c.GetCustomerByUsername("taken@test.com", "store1"))
            .ReturnsAsync(new Customer { Id = "existing", Username = "taken@test.com", Email = "other@test.com" });
        var parameters = new ExternalAuthParam {
            ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "new", Email = "taken@test.com"
        };

        var result = await CreateService(UserRegistrationType.Standard, usernamesEnabled: true)
            .Authenticate(parameters, new Customer { Id = "guest" }, new Store { Id = "store1" }, new Language());

        Assert.AreEqual(ExternalAuthStatus.EmailAlreadyExists, result.Status);
        _customerManagerServiceMock.Verify(m => m.RegisterCustomer(It.IsAny<RegistrationRequest>()), Times.Never);
    }

    [TestMethod]
    public async Task Authenticate_UnknownIdentityWithoutEmail_RegistersNobody()
    {
        var parameters = new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "new" };

        var result = await _externalAuthenticationService.Authenticate(parameters, new Customer { Id = "guest" },
            new Store { Id = "store1" }, new Language());

        Assert.AreEqual(ExternalAuthStatus.EmailRequired, result.Status);
        _customerManagerServiceMock.Verify(m => m.RegisterCustomer(It.IsAny<RegistrationRequest>()), Times.Never);
        Assert.IsFalse(_externalAuthenticationRecordRepository.Table.Any());
    }

    [TestMethod]
    public async Task Authenticate_UnknownIdentityWithEmailOfExistingCustomerAndRegistrationDisabled_IsEmailAlreadyExists()
    {
        _customerServiceMock.Setup(c => c.GetCustomerByEmail("taken@test.com", "store1"))
            .ReturnsAsync(new Customer { Id = "existing", Email = "taken@test.com" });
        var parameters = new ExternalAuthParam {
            ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "new", Email = "taken@test.com"
        };

        var result = await CreateService(UserRegistrationType.Disabled)
            .Authenticate(parameters, new Customer { Id = "guest" }, new Store { Id = "store1" }, new Language());

        Assert.AreEqual(ExternalAuthStatus.EmailAlreadyExists, result.Status);
    }

    [TestMethod]
    public async Task Authenticate_UnknownIdentityWithAdminApproval_IsAwaitingApproval()
    {
        var guest = new Customer { Id = "guest" };
        var parameters = new ExternalAuthParam {
            ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "new", Email = "new@test.com"
        };

        var result = await CreateService(UserRegistrationType.AdminApproval)
            .Authenticate(parameters, guest, new Store { Id = "store1" }, new Language());

        _customerManagerServiceMock.Verify(m => m.RegisterCustomer(It.Is<RegistrationRequest>(r =>
            r.Customer == guest && !r.IsApproved)), Times.Once);
        Assert.AreEqual(ExternalAuthStatus.AwaitingApproval, result.Status);
    }

    [TestMethod]
    public async Task Authenticate_UnknownIdentityWithRegistrationDisabled_RegistersNobody()
    {
        var parameters = new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "new" };

        var result = await CreateService(UserRegistrationType.Disabled)
            .Authenticate(parameters, new Customer { Id = "guest" }, new Store(), new Language());

        _customerManagerServiceMock.Verify(m => m.RegisterCustomer(It.IsAny<RegistrationRequest>()), Times.Never);
        Assert.AreEqual(ExternalAuthStatus.RegistrationDisabled, result.Status);
        Assert.IsFalse(_externalAuthenticationRecordRepository.Table.Any());
    }

    [TestMethod]
    public async Task Authenticate_UnknownIdentityWhileLoggedIn_AssociatesItWithLoggedInCustomer()
    {
        var customer = new Customer { Id = "registered" };
        _groupServiceMock.Setup(g => g.IsRegistered(customer)).ReturnsAsync(true);
        var parameters = new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "new" };

        var result = await _externalAuthenticationService.Authenticate(parameters, customer, new Store(), new Language());

        Assert.AreEqual(ExternalAuthStatus.Associated, result.Status);
        Assert.AreEqual("registered", _externalAuthenticationRecordRepository.Table.Single().CustomerId);
        _mediatorMock.Verify(m => m.Publish(It.IsAny<CustomerLoggedInEvent>(), default), Times.Never);
    }

    [TestMethod]
    public async Task Authenticate_SecondAccountOfSameProviderWhileLoggedIn_IsRefused()
    {
        var customer = new Customer { Id = "registered" };
        _groupServiceMock.Setup(g => g.IsRegistered(customer)).ReturnsAsync(true);
        await _externalAuthenticationService.AssociateCustomer(customer,
            new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "A" });
        var parameters = new ExternalAuthParam { ProviderSystemName = "externalauthenticationprovidertest", Identifier = "B" };

        var result = await _externalAuthenticationService.Authenticate(parameters, customer, new Store(), new Language());

        Assert.AreEqual(ExternalAuthStatus.ProviderAlreadyConnected, result.Status);
        Assert.IsEmpty(result.Errors);
        Assert.AreEqual("A", _externalAuthenticationRecordRepository.Table.Single().ExternalIdentifier);
    }

    [TestMethod]
    public async Task Authenticate_SameAccountLinkedMeanwhileWhileLoggedIn_IsAssociated()
    {
        //the other request inserted the link after this one looked the identifier up
        var customer = new Customer { Id = "registered", Email = "own@example.com" };
        _groupServiceMock.Setup(g => g.IsRegistered(customer)).ReturnsAsync(true);
        var parameters = new ExternalAuthParam {
            ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "A", Email = "other@example.com"
        };
        await _externalAuthenticationService.AssociateCustomer(customer, parameters);

        var result = await _externalAuthenticationService.Authenticate(parameters, customer, new Store(), new Language());

        Assert.AreEqual(ExternalAuthStatus.Associated, result.Status);
        Assert.AreEqual("A", _externalAuthenticationRecordRepository.Table.Single().ExternalIdentifier);
    }

    [TestMethod]
    [DataRow("A", ExternalAuthStatus.Associated)]
    [DataRow("B", ExternalAuthStatus.ProviderAlreadyConnected)]
    public async Task Authenticate_ConcurrentLinkWinsTheInsertWhileLoggedIn_ReportsWhetherItIsTheSameAccount(
        string winner, ExternalAuthStatus expected)
    {
        var customer = new Customer { Id = "registered" };
        _groupServiceMock.Setup(g => g.IsRegistered(customer)).ReturnsAsync(true);
        var service = new LosingTheInsertService(winner, _customerManagerServiceMock.Object,
            _customerServiceMock.Object, _groupServiceMock.Object, _mediatorMock.Object,
            _externalAuthenticationRecordRepository, _externalAuthenticationProviders);
        var parameters = new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "A" };

        var result = await service.Authenticate(parameters, customer, new Store(), new Language());

        Assert.AreEqual(expected, result.Status);
        Assert.AreEqual(winner, _externalAuthenticationRecordRepository.Table.Single().ExternalIdentifier);
    }

    /// <summary>
    ///     Another request links the winner identifier just before this one inserts its link
    /// </summary>
    private sealed class LosingTheInsertService(
        string winner,
        ICustomerManagerService customerManagerService,
        ICustomerService customerService,
        IGroupService groupService,
        IMediator mediator,
        IRepository<ExternalAuthentication> repository,
        IEnumerable<IExternalAuthenticationProvider> providers)
        : ExternalAuthenticationService(customerManagerService, customerService, groupService, mediator, repository,
            providers, new CustomerSettings(),
            new ExternalAuthenticationSettings {
                ActiveAuthenticationMethodSystemNames = ["ExternalAuthenticationProviderTest"]
            })
    {
        public override async Task AssociateCustomer(Customer customer, ExternalAuthParam parameters)
        {
            await base.AssociateCustomer(customer,
                new ExternalAuthParam { ProviderSystemName = parameters.ProviderSystemName, Identifier = winner });
            await base.AssociateCustomer(customer, parameters);
        }
    }

    [TestMethod]
    public async Task Authenticate_AccountOfAnotherProviderWhileLoggedIn_IsAssociated()
    {
        var customer = new Customer { Id = "registered" };
        _groupServiceMock.Setup(g => g.IsRegistered(customer)).ReturnsAsync(true);
        await _externalAuthenticationService.AssociateCustomer(customer,
            new ExternalAuthParam { ProviderSystemName = "OtherProvider", Identifier = "A" });
        var parameters = new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "B" };

        var result = await _externalAuthenticationService.Authenticate(parameters, customer, new Store(), new Language());

        Assert.AreEqual(ExternalAuthStatus.Associated, result.Status);
        Assert.AreEqual(2, _externalAuthenticationRecordRepository.Table.Count(r => r.CustomerId == "registered"));
    }

    [TestMethod]
    public async Task Authenticate_SameProviderLinkedByAnotherCustomerWhileLoggedIn_IsAssociated()
    {
        var customer = new Customer { Id = "registered" };
        _groupServiceMock.Setup(g => g.IsRegistered(customer)).ReturnsAsync(true);
        await _externalAuthenticationService.AssociateCustomer(new Customer { Id = "other" },
            new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "A" });
        var parameters = new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "B" };

        var result = await _externalAuthenticationService.Authenticate(parameters, customer, new Store(), new Language());

        Assert.AreEqual(ExternalAuthStatus.Associated, result.Status);
        Assert.AreEqual("B", _externalAuthenticationRecordRepository.Table.Single(r => r.CustomerId == "registered").ExternalIdentifier);
    }

    [TestMethod]
    public async Task Authenticate_NewIdentifierOfOwnAccountWhileLoggedIn_RefreshesTheLink()
    {
        var customer = new Customer { Id = "registered", Email = "me@test.com" };
        _groupServiceMock.Setup(g => g.IsRegistered(customer)).ReturnsAsync(true);
        await _externalAuthenticationService.AssociateCustomer(customer,
            new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "old", Email = "me@test.com" });
        var parameters = new ExternalAuthParam {
            ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "new", Email = "ME@test.com"
        };

        var result = await _externalAuthenticationService.Authenticate(parameters, customer, new Store(), new Language());

        Assert.AreEqual(ExternalAuthStatus.Associated, result.Status);
        Assert.AreEqual("new", _externalAuthenticationRecordRepository.Table.Single().ExternalIdentifier);
    }

    [TestMethod]
    public async Task AssociateCustomer_SecondLinkOfSameProvider_IsRejectedByTheLinkIdentifier()
    {
        var customer = new Customer { Id = "registered" };
        await _externalAuthenticationService.AssociateCustomer(customer,
            new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "A" });

        //what a concurrent request that passed the check at the same time would do
        await Assert.ThrowsAsync<DuplicateKeyGrandException>(() => _externalAuthenticationService.AssociateCustomer(customer,
            new ExternalAuthParam { ProviderSystemName = "externalauthenticationprovidertest", Identifier = "B" }), "duplicate key");
        Assert.AreEqual(ExternalAuthenticationService.LinkId("ExternalAuthenticationProviderTest", "registered"),
            _externalAuthenticationRecordRepository.Table.Single().Id);
    }

    [TestMethod]
    public async Task Authenticate_RecordWithoutProviderNameWhileLoggedIn_IsIgnored()
    {
        var customer = new Customer { Id = "registered" };
        _groupServiceMock.Setup(g => g.IsRegistered(customer)).ReturnsAsync(true);
        await _externalAuthenticationRecordRepository.InsertAsync(new ExternalAuthentication {
            CustomerId = "registered", ExternalIdentifier = "legacy", ProviderSystemName = null
        });
        var parameters = new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "B" };

        var result = await _externalAuthenticationService.Authenticate(parameters, customer, new Store(), new Language());

        Assert.AreEqual(ExternalAuthStatus.Associated, result.Status);
    }

    [TestMethod]
    public async Task Authenticate_IdentityOfAnotherCustomerWhileLoggedIn_IsAlreadyAssigned()
    {
        var owner = new Customer { Id = "owner" };
        var customer = new Customer { Id = "registered" };
        _groupServiceMock.Setup(g => g.IsRegistered(customer)).ReturnsAsync(true);
        _customerServiceMock.Setup(c => c.GetCustomerById("owner")).ReturnsAsync(owner);
        var parameters = new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "1" };
        await _externalAuthenticationService.AssociateCustomer(owner, parameters);

        var result = await _externalAuthenticationService.Authenticate(parameters, customer, new Store(), new Language());

        Assert.AreEqual(ExternalAuthStatus.AlreadyAssigned, result.Status);
        Assert.IsEmpty(result.Errors);
    }

    [TestMethod]
    public async Task Authenticate_UnavailableProvider_IsError()
    {
        var parameters = new ExternalAuthParam { ProviderSystemName = "Unknown", Identifier = "1" };

        var result = await _externalAuthenticationService.Authenticate(parameters, new Customer(), new Store(), new Language());

        Assert.AreEqual(ExternalAuthStatus.Error, result.Status);
        _customerManagerServiceMock.Verify(m => m.RegisterCustomer(It.IsAny<RegistrationRequest>()), Times.Never);
    }

    [TestMethod]
    public async Task AssociateCustomerTest()
    {
        //Act
        await _externalAuthenticationService.AssociateCustomer(new Customer(),
            new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "1" });
        //Assert
        Assert.IsTrue(_externalAuthenticationRecordRepository.Table.Any());
    }

    [TestMethod]
    public async Task GetCustomerTest()
    {
        //Arrange
        var expectedCustomer = new Customer { Username = "John", Active = true };
        _customerServiceMock.Setup(c => c.GetCustomerById(It.IsAny<string>()))
            .ReturnsAsync(() => expectedCustomer);
        await _externalAuthenticationService.AssociateCustomer(expectedCustomer,
            new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "1" });
        //Act
        var customer = await _externalAuthenticationService.GetCustomer(new ExternalAuthParam
            { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "1" });
        //Assert
        Assert.IsNotNull(customer);
        Assert.AreEqual(customer.Username, expectedCustomer.Username);
    }

    [TestMethod]
    public async Task GetCustomer_IdentifierWithUpperCaseLetters_IsFound()
    {
        var expectedCustomer = new Customer { Username = "John", Active = true };
        _customerServiceMock.Setup(c => c.GetCustomerById(It.IsAny<string>()))
            .ReturnsAsync(() => expectedCustomer);
        await _externalAuthenticationService.AssociateCustomer(expectedCustomer,
            new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "AbC-123" });

        var customer = await _externalAuthenticationService.GetCustomer(new ExternalAuthParam
            { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "AbC-123" });

        Assert.IsNotNull(customer);
    }

    [TestMethod]
    public async Task GetCustomer_IdentifierInDifferentCase_IsNotFound()
    {
        var expectedCustomer = new Customer { Username = "John", Active = true };
        _customerServiceMock.Setup(c => c.GetCustomerById(It.IsAny<string>()))
            .ReturnsAsync(() => expectedCustomer);
        await _externalAuthenticationService.AssociateCustomer(expectedCustomer,
            new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "AbC-123" });

        var customer = await _externalAuthenticationService.GetCustomer(new ExternalAuthParam
            { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "abc-123" });

        Assert.IsNull(customer);
    }

    [TestMethod]
    public async Task GetCustomer_ProviderSystemNameInDifferentCase_IsFound()
    {
        var expectedCustomer = new Customer { Username = "John", Active = true };
        _customerServiceMock.Setup(c => c.GetCustomerById(It.IsAny<string>()))
            .ReturnsAsync(() => expectedCustomer);
        await _externalAuthenticationService.AssociateCustomer(expectedCustomer,
            new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "AbC-123" });

        var customer = await _externalAuthenticationService.GetCustomer(new ExternalAuthParam
            { ProviderSystemName = "externalauthenticationprovidertest", Identifier = "AbC-123" });

        Assert.IsNotNull(customer);
    }

    [TestMethod]
    public async Task GetExternalIdentifiersTest()
    {
        //Arrange
        var customer = new Customer { Username = "John", Active = true };
        await _externalAuthenticationService.AssociateCustomer(customer,
            new ExternalAuthParam { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "1" });
        //Act
        var result = await _externalAuthenticationService.GetExternalIdentifiers(customer);
        //Assert
        Assert.IsTrue(result.Any());
    }

    [TestMethod]
    public async Task DeleteExternalAuthenticationTest()
    {
        //Arrange
        var customer = new Customer { Username = "John", Active = true };
        var externalAuthParam = new ExternalAuthParam
            { ProviderSystemName = "ExternalAuthenticationProviderTest", Identifier = "1" };
        await _externalAuthenticationService.AssociateCustomer(customer, externalAuthParam);
        //Act
        await _externalAuthenticationService.DeleteExternalAuthentication(
            _externalAuthenticationRecordRepository.Table.First(x =>
                x.ExternalIdentifier == externalAuthParam.Identifier));
        //Assert
        Assert.IsFalse(_externalAuthenticationRecordRepository.Table.Any());
    }
}
