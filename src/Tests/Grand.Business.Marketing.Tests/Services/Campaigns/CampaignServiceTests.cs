using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Utilities.Messages;
using Grand.Business.Marketing.Services.Campaigns;
using Grand.Data;
using Grand.Data.Tests.MongoDb;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Localization;
using Grand.Domain.Messages;
using Grand.Domain.Stores;
using Grand.Domain.Tax;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Marketing.Tests.Services.Campaigns;

[TestClass]
public class CampaignServiceTests
{
    private IRepository<CampaignHistory> _campaignHistoryRepository;
    private IRepository<Campaign> _campaignRepository;
    private CampaignService _campaignService;
    private IRepository<Customer> _customerRepository;
    private Mock<ICampaignMessageRenderer> _campaignMessageRendererMock;
    private Mock<IEmailSender> _emailSenderMock;
    private Mock<ILanguageService> _languageServiceMock;
    private Mock<IMediator> _mediatorMock;
    private IRepository<NewsLetterSubscription> _newsLetterSubscriptionRepository;
    private Mock<IQueuedEmailService> _queuedEmailServiceMock;
    private Mock<IStoreService> _storeServiceMock;

    public CampaignServiceTests()
    {
        _campaignRepository = new MongoDBRepositoryTest<Campaign>();
        _campaignHistoryRepository = new MongoDBRepositoryTest<CampaignHistory>();
        _newsLetterSubscriptionRepository = new MongoDBRepositoryTest<NewsLetterSubscription>();
        _customerRepository = new MongoDBRepositoryTest<Customer>();
        _mediatorMock = new Mock<IMediator>();
        _emailSenderMock = new Mock<IEmailSender>();
        _queuedEmailServiceMock = new Mock<IQueuedEmailService>();
        _storeServiceMock = new Mock<IStoreService>();
        _languageServiceMock = new Mock<ILanguageService>();
        _campaignMessageRendererMock = new Mock<ICampaignMessageRenderer>();
        _campaignMessageRendererMock.Setup(x => x.Render(It.IsAny<Campaign>(), It.IsAny<CampaignRecipient>()))
            .ReturnsAsync(new CampaignMessage("subject", "body"));
        _campaignService = new CampaignService(_campaignRepository, _campaignHistoryRepository,
            _newsLetterSubscriptionRepository, _customerRepository,
            _emailSenderMock.Object, _queuedEmailServiceMock.Object, _storeServiceMock.Object, _mediatorMock.Object,
            _languageServiceMock.Object, _campaignMessageRendererMock.Object);
    }

    [TestMethod]
    public async Task InsertCampaignTest()
    {
        //Act
        await _campaignService.InsertCampaign(new Campaign());
        //Assert
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityInserted<Campaign>>(), default), Times.Once);
        Assert.IsNotEmpty(_campaignRepository.Table);
    }

    [TestMethod]
    public async Task InsertCampaignHistoryTest()
    {
        //Act
        await _campaignService.InsertCampaignHistory(new CampaignHistory());
        //Assert
        Assert.IsNotEmpty(_campaignHistoryRepository.Table);
    }

    [TestMethod]
    public async Task UpdateCampaignTest()
    {
        //Arrange
        var campaign = new Campaign();
        await _campaignService.InsertCampaign(campaign);

        //Act
        campaign.Subject = "test";
        await _campaignService.UpdateCampaign(campaign);
        //Assert
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityUpdated<Campaign>>(), default), Times.Once);
        Assert.AreEqual("test", _campaignRepository.Table.First(x => x.Id == campaign.Id).Subject);
    }

    [TestMethod]
    public async Task DeleteCampaignTest()
    {
        //Arrange
        var campaign = new Campaign();
        await _campaignService.InsertCampaign(campaign);

        //Act
        await _campaignService.DeleteCampaign(campaign);
        //Assert
        _mediatorMock.Verify(c => c.Publish(It.IsAny<EntityDeleted<Campaign>>(), default), Times.Once);
        Assert.IsEmpty(_campaignRepository.Table);
    }

    [TestMethod]
    public async Task GetCampaignByIdTest()
    {
        //Arrange
        var campaign = new Campaign {
            Name = "test"
        };
        await _campaignRepository.InsertAsync(campaign);

        //Act
        var result = await _campaignService.GetCampaignById(campaign.Id);

        //Assert
        Assert.IsNotNull(result);
        Assert.AreEqual("test", result.Name);
    }

    [TestMethod]
    public async Task GetAllCampaignsTest()
    {
        //Arrange
        await _campaignRepository.InsertAsync(new Campaign());
        await _campaignRepository.InsertAsync(new Campaign());
        await _campaignRepository.InsertAsync(new Campaign());

        //Act
        var result = await _campaignService.GetAllCampaigns();

        //Assert
        Assert.HasCount(3, result);
    }

    [TestMethod]
    public async Task GetCampaignHistoryTest()
    {
        //Arrange
        var campaign = new Campaign {
            Name = "test"
        };
        await _campaignRepository.InsertAsync(campaign);
        await _campaignHistoryRepository.InsertAsync(new CampaignHistory { CampaignId = campaign.Id });
        await _campaignHistoryRepository.InsertAsync(new CampaignHistory { CampaignId = campaign.Id });

        //Act
        var result = await _campaignService.GetCampaignHistory(campaign);

        //Assert
        Assert.HasCount(2, result);
    }

    [TestMethod]
    public async Task CustomerSubscriptionsTest()
    {
        //Arrange
        var campaign = new Campaign {
            Name = "test",
            StoreId = "1"
        };
        await _campaignRepository.InsertAsync(campaign);
        await _newsLetterSubscriptionRepository.InsertAsync(new NewsLetterSubscription
            { StoreId = "1", Active = true });
        //Act
        var result = await _campaignService.CustomerSubscriptions(campaign);

        //Assert
        Assert.HasCount(1, result);
    }

    [TestMethod]
    [DataRow(CampaignCondition.True, "buyer")]
    [DataRow(CampaignCondition.False, "browser")]
    public async Task CustomerSubscriptions_CustomerHasOrders_KeepsTheMatchingCustomers(CampaignCondition hasOrders, string expected)
    {
        await _customerRepository.InsertAsync(new Customer { Id = "buyer", LastPurchaseDateUtc = DateTime.UtcNow.AddDays(-1) });
        await _customerRepository.InsertAsync(new Customer { Id = "browser" });
        await _newsLetterSubscriptionRepository.InsertAsync(new NewsLetterSubscription { StoreId = "1", Active = true, CustomerId = "buyer", Email = "buyer@x.com" });
        await _newsLetterSubscriptionRepository.InsertAsync(new NewsLetterSubscription { StoreId = "1", Active = true, CustomerId = "browser", Email = "browser@x.com" });

        //alone, and next to another customer condition
        foreach (var hasCart in new[] { CampaignCondition.All, CampaignCondition.False })
        {
            var campaign = new Campaign { StoreId = "1", CustomerHasOrders = hasOrders, CustomerHasShoppingCart = hasCart };

            var result = await _campaignService.CustomerSubscriptions(campaign);

            Assert.HasCount(1, result);
            Assert.AreEqual(expected, result[0].CustomerId);
        }
    }

    [TestMethod]
    public async Task SendCampaignTest()
    {
        //Arrange
        var campaign = new Campaign {
            Name = "test",
            StoreId = "1"
        };
        await _campaignRepository.InsertAsync(campaign);
        await _newsLetterSubscriptionRepository.InsertAsync(new NewsLetterSubscription
            { StoreId = "1", Active = true, Email = "test@test.com" });

        _languageServiceMock.Setup(x => x.GetLanguageById(It.IsAny<string>()))
            .ReturnsAsync(new Language());
        _storeServiceMock.Setup(x => x.GetStoreById(It.IsAny<string>()))
            .ReturnsAsync(new Store());

        //Act
        await _campaignService.SendCampaign(campaign, new EmailAccount { Host = "host.com" }, "test@test.com",
            new Currency(), TaxDisplayType.IncludingTax, new DomainHost { Url = "https://localhost/" });

        //Assert
        _emailSenderMock.Verify(
            c => c.SendEmail(It.IsAny<EmailAccount>(), "subject", "body", It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), null, null, null, null, null, null, null, null, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task SendCampaign_ToSubscriptions_RendersEachRecipientWithItsQueuedEmail()
    {
        //Arrange
        var campaign = new Campaign { Name = "test", StoreId = "1" };
        var customer = new Customer { Email = "test@test.com", Active = true };
        await _customerRepository.InsertAsync(customer);
        var subscription = new NewsLetterSubscription
            { StoreId = "1", Active = true, Email = "test@test.com", CustomerId = customer.Id };
        var store = new Store { Id = "1" };
        var language = new Language();
        var emailAccount = new EmailAccount { Email = "from@test.com" };
        var currency = new Currency();
        var host = new DomainHost { Url = "https://localhost/" };

        _languageServiceMock.Setup(x => x.GetLanguageById(It.IsAny<string>())).ReturnsAsync(language);
        _storeServiceMock.Setup(x => x.GetStoreById("1")).ReturnsAsync(store);
        QueuedEmail? queuedEmail = null;
        _queuedEmailServiceMock.Setup(x => x.InsertQueuedEmail(It.IsAny<QueuedEmail>()))
            .Callback<QueuedEmail>(x => queuedEmail = x);

        //Act
        var sent = await _campaignService.SendCampaign(campaign, emailAccount, [subscription], currency,
            TaxDisplayType.IncludingTax, host);

        //Assert
        Assert.AreEqual(1, sent);
        Assert.IsNotNull(queuedEmail);
        Assert.AreEqual("subject", queuedEmail.Subject);
        Assert.AreEqual("body", queuedEmail.Body);
        _campaignMessageRendererMock.Verify(x => x.Render(campaign, It.Is<CampaignRecipient>(r =>
                r.Store == store && r.Language == language && r.EmailAccount == emailAccount && r.Host == host &&
                r.Customer != null && r.Customer.Id == customer.Id && r.Currency == currency &&
                r.TaxDisplayType == TaxDisplayType.IncludingTax && r.Subscription == subscription &&
                r.QueuedEmailId == queuedEmail.Id)),
            Times.Once);
    }

    [TestMethod]
    public async Task SendCampaign_ToSubscriptions_FindsTheAccountByIdThenByEmail()
    {
        //Arrange
        await _customerRepository.InsertAsync(new Customer { Id = "byId", Email = "other@test.com", Active = true });
        await _customerRepository.InsertAsync(new Customer { Id = "byEmail", Email = "guest@test.com", Active = true });
        await _customerRepository.InsertAsync(new Customer { Id = "moved", Email = "gone@test.com", Active = true });
        await _customerRepository.InsertAsync(new Customer { Id = "inactive", Email = "inactive@test.com" });
        await _customerRepository.InsertAsync(new Customer { Id = "deleted", Email = "deleted@test.com", Active = true, Deleted = true });
        var recipients = SetupRecipients();

        //Act
        var sent = await Send([
            new NewsLetterSubscription { Email = "first@test.com", CustomerId = "byId" },
            new NewsLetterSubscription { Email = "Guest@Test.com" },
            new NewsLetterSubscription { Email = "nobody@test.com" },
            new NewsLetterSubscription { Email = "gone@test.com", CustomerId = "missing" },
            new NewsLetterSubscription { Email = "x@test.com", CustomerId = "inactive" },
            new NewsLetterSubscription { Email = "deleted@test.com" }
        ]);

        //Assert
        Assert.AreEqual(4, sent);
        CollectionAssert.AreEqual(new[] { "byId", "byEmail", null, "moved" },
            recipients.Select(x => x.Customer?.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "first@test.com", "Guest@Test.com", "nobody@test.com", "gone@test.com" },
            _campaignHistoryRepository.Table.ToList().Select(x => x.Email).ToArray());
    }

    [TestMethod]
    public async Task SendCampaign_EmailOfSeveralAccounts_TakesTheAccountASingleLookupFinds()
    {
        //Arrange - the same e-mail registered in two stores
        await _customerRepository.InsertAsync(new Customer { Email = "both@test.com", StoreId = "2", Active = true });
        await _customerRepository.InsertAsync(new Customer { Email = "both@test.com", StoreId = "1", Active = true });
        var expected = _customerRepository.Table.FirstOrDefault(x => x.Email == "both@test.com");
        var recipients = SetupRecipients();

        //Act
        await Send([new NewsLetterSubscription { Email = "both@test.com" }]);

        //Assert
        Assert.AreEqual(expected!.Id, recipients.Single().Customer?.Id);
    }

    [TestMethod]
    public async Task SendCampaign_LongList_ReadsTheAccountsInBatches()
    {
        //Arrange
        var subscriptions = new List<NewsLetterSubscription>();
        for (var i = 0; i < 1100; i++)
        {
            var customer = new Customer { Email = $"{i}@test.com", Active = true };
            await _customerRepository.InsertAsync(customer);
            //every other subscription has no account identifier, so its account is found by e-mail
            subscriptions.Add(new NewsLetterSubscription
                { Email = customer.Email, CustomerId = i % 2 == 0 ? customer.Id : "" });
        }

        var customerRepository = new Mock<IRepository<Customer>>();
        customerRepository.Setup(x => x.Table).Returns(() => _customerRepository.Table);
        customerRepository
            .Setup(x => x.ToListAsync(It.IsAny<IQueryable<Customer>>(), It.IsAny<CancellationToken>()))
            .Returns<IQueryable<Customer>, CancellationToken>(_customerRepository.ToListAsync);
        var recipients = SetupRecipients();
        var campaignService = new CampaignService(_campaignRepository, _campaignHistoryRepository,
            _newsLetterSubscriptionRepository, customerRepository.Object,
            _emailSenderMock.Object, _queuedEmailServiceMock.Object, _storeServiceMock.Object, _mediatorMock.Object,
            _languageServiceMock.Object, _campaignMessageRendererMock.Object);

        //Act
        var sent = await campaignService.SendCampaign(new Campaign { StoreId = "1" }, new EmailAccount(),
            subscriptions, new Currency(), TaxDisplayType.IncludingTax, new DomainHost { Url = "https://localhost/" });

        //Assert
        Assert.AreEqual(1100, sent);
        CollectionAssert.AreEqual(subscriptions.Select(x => x.Email).ToArray(),
            recipients.Select(x => x.Customer?.Email).ToArray());
        customerRepository.Verify(x => x.GetByIdAsync(It.IsAny<string>()), Times.Never);
        //three batches, each read once by identifier and once by e-mail
        customerRepository.Verify(
            x => x.ToListAsync(It.IsAny<IQueryable<Customer>>(), It.IsAny<CancellationToken>()), Times.Exactly(6));
    }

    private List<CampaignRecipient> SetupRecipients()
    {
        _languageServiceMock.Setup(x => x.GetLanguageById(It.IsAny<string>())).ReturnsAsync(new Language());
        _storeServiceMock.Setup(x => x.GetStoreById(It.IsAny<string>())).ReturnsAsync(new Store());
        var recipients = new List<CampaignRecipient>();
        _campaignMessageRendererMock.Setup(x => x.Render(It.IsAny<Campaign>(), It.IsAny<CampaignRecipient>()))
            .Callback<Campaign, CampaignRecipient>((_, recipient) => recipients.Add(recipient))
            .ReturnsAsync(new CampaignMessage("subject", "body"));
        return recipients;
    }

    private Task<int> Send(List<NewsLetterSubscription> subscriptions)
    {
        return _campaignService.SendCampaign(new Campaign { StoreId = "1" }, new EmailAccount(), subscriptions,
            new Currency(), TaxDisplayType.IncludingTax, new DomainHost { Url = "https://localhost/" });
    }
}