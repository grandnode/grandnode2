using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Common.Addresses;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Marketing.Newsletters;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Messages;
using Grand.Domain.Stores;
using Grand.Domain.Tax;
using Grand.Web.Commands.Handler.Customers;
using Grand.Web.Commands.Models.Customers;
using Grand.Web.Models.Customer;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Commands.Customers;

[TestClass]
public class CustomerRegisteredCommandHandlerTests
{
    private CustomerRegisteredCommandHandler _handler = null!;
    private Mock<INewsletterMessageProviderService> _newsletterMessageProviderService = null!;
    private Mock<INewsLetterSubscriptionService> _newsLetterSubscriptionService = null!;

    [TestInitialize]
    public void Init()
    {
        _newsLetterSubscriptionService = new Mock<INewsLetterSubscriptionService>();
        _newsletterMessageProviderService = new Mock<INewsletterMessageProviderService>();
        _handler = new CustomerRegisteredCommandHandler(new Mock<IVatService>().Object,
            new Mock<ICustomerMessageProviderService>().Object, _newsLetterSubscriptionService.Object,
            _newsletterMessageProviderService.Object, new Mock<IAddressAttributeService>().Object,
            new Mock<ICountryService>().Object, new Mock<ICustomerService>().Object, new TaxSettings(),
            new CustomerSettings { NewsletterEnabled = true }, new AddressSettings(), new LanguageSettings());
    }

    private Task<bool> Register(bool newsletter)
    {
        return _handler.Handle(new CustomerRegisteredCommand {
            Customer = new Customer { Id = "c1", Email = "new@x.com" },
            Store = new Domain.Stores.Store { Id = "s1" },
            Host = new DomainHost { HostName = "shop.example" },
            Language = new Language { Id = "l1" },
            Model = new RegisterModel { Email = "new@x.com", Newsletter = newsletter },
            CustomerAttributes = []
        }, CancellationToken.None);
    }

    private void SetSubscription(NewsLetterSubscription? subscription)
    {
        _newsLetterSubscriptionService.Setup(s => s.GetNewsLetterSubscriptionByEmailAndStoreId("new@x.com", "s1"))
            .ReturnsAsync(subscription);
    }

    [TestMethod]
    public async Task Register_NewsletterTicked_NoSubscription_InsertsInactiveAndSendsActivation()
    {
        SetSubscription(null);

        var activationSent = await Register(true);

        Assert.IsTrue(activationSent);

        _newsLetterSubscriptionService.Verify(s => s.InsertNewsLetterSubscription(
            It.Is<NewsLetterSubscription>(n =>
                !n.Active && n.Email == "new@x.com" && n.CustomerId == "c1" && n.StoreId == "s1"),
            It.IsAny<bool>()), Times.Once);
        _newsletterMessageProviderService.Verify(m => m.SendNewsLetterSubscriptionActivationMessage(
            It.Is<NewsLetterSubscription>(n => !n.Active && n.Email == "new@x.com"), "l1",
            It.Is<DomainHost>(h => h.HostName == "shop.example")), Times.Once);
    }

    [TestMethod]
    public async Task Register_NewsletterTicked_InactiveSubscription_StaysInactiveAndSendsActivation()
    {
        var subscription = new NewsLetterSubscription { Id = "n1", Email = "new@x.com", StoreId = "s1" };
        SetSubscription(subscription);

        var activationSent = await Register(true);

        Assert.IsTrue(activationSent);
        Assert.IsFalse(subscription.Active);
        _newsLetterSubscriptionService.Verify(s => s.UpdateNewsLetterSubscription(subscription, It.IsAny<bool>()),
            Times.Once);
        _newsletterMessageProviderService.Verify(m => m.SendNewsLetterSubscriptionActivationMessage(subscription,
            "l1", It.IsAny<DomainHost>()), Times.Once);
    }

    [TestMethod]
    public async Task Register_NewsletterTicked_ActiveSubscription_StaysActiveWithoutActivation()
    {
        var subscription = new NewsLetterSubscription { Id = "n1", Email = "new@x.com", StoreId = "s1", Active = true };
        SetSubscription(subscription);

        var activationSent = await Register(true);

        Assert.IsFalse(activationSent);
        Assert.IsTrue(subscription.Active);
        _newsLetterSubscriptionService.Verify(s => s.InsertNewsLetterSubscription(It.IsAny<NewsLetterSubscription>(),
            It.IsAny<bool>()), Times.Never);
        _newsletterMessageProviderService.Verify(m => m.SendNewsLetterSubscriptionActivationMessage(
            It.IsAny<NewsLetterSubscription>(), It.IsAny<string>(), It.IsAny<DomainHost>()), Times.Never);
    }

    [TestMethod]
    public async Task Register_NewsletterUnticked_NoSubscriptionAndNoMessage()
    {
        SetSubscription(null);

        var activationSent = await Register(false);

        Assert.IsFalse(activationSent);

        _newsLetterSubscriptionService.Verify(s => s.InsertNewsLetterSubscription(It.IsAny<NewsLetterSubscription>(),
            It.IsAny<bool>()), Times.Never);
        _newsletterMessageProviderService.Verify(m => m.SendNewsLetterSubscriptionActivationMessage(
            It.IsAny<NewsLetterSubscription>(), It.IsAny<string>(), It.IsAny<DomainHost>()), Times.Never);
    }
}
