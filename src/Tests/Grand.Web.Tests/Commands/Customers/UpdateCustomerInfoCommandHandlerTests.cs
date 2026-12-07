using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Marketing.Newsletters;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Domain.Customers;
using Grand.Domain.Messages;
using Grand.Domain.Tax;
using Grand.Infrastructure.Configuration;
using Grand.Web.Commands.Handler.Customers;
using Grand.Web.Commands.Models.Customers;
using Grand.Web.Common.Security.Authentication;
using Grand.Web.Models.Customer;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Linq.Expressions;

namespace Grand.Web.Tests.Commands.Customers;

[TestClass]
public class UpdateCustomerInfoCommandHandlerTests
{
    private Mock<ICustomerService>? _customerService;
    private Mock<INewsLetterSubscriptionService> _newsLetterSubscriptionService = new();
    private Mock<INewsletterMessageProviderService> _newsletterMessageProviderService = new();
    private bool _activationSent;

    private async Task<Customer> Update(OidcLoginConfig config, CustomerSettings? settings = null,
        Customer? customer = null, string email = "new@x.com", string? username = null, bool newsletter = false)
    {
        _customerService = new Mock<ICustomerService>();
        var handler = new UpdateCustomerInfoCommandHandler(new Mock<IGrandAuthenticationService>().Object,
            new Mock<IVatService>().Object, _newsLetterSubscriptionService.Object,
            _newsletterMessageProviderService.Object,
            _customerService.Object, settings ?? new CustomerSettings { AllowUsersToChangeEmail = true },
            new TaxSettings(), config);
        customer ??= new Customer { Id = "c1", Email = "old@x.com", Username = "old@x.com" };
        _activationSent = await handler.Handle(new UpdateCustomerInfoCommand {
            Customer = customer,
            Store = new Domain.Stores.Store { Id = "s1" },
            Host = new Domain.Stores.DomainHost { HostName = "shop.example" },
            Language = new Domain.Localization.Language { Id = "l1" },
            Model = new CustomerInfoModel {
                Email = email, Username = username, FirstName = "A", LastName = "B", Newsletter = newsletter
            },
            CustomerAttributes = []
        }, CancellationToken.None);
        return customer;
    }

    private Task<Customer> UpdateNewsletter(bool newsletter)
    {
        return Update(new OidcLoginConfig(), new CustomerSettings { NewsletterEnabled = true },
            new Customer { Id = "c1", Email = "old@x.com", Username = "old@x.com" }, email: "old@x.com",
            newsletter: newsletter);
    }

    private void SetSubscription(NewsLetterSubscription? subscription)
    {
        _newsLetterSubscriptionService.Setup(s => s.GetNewsLetterSubscriptionByEmailAndStoreId("old@x.com", "s1"))
            .ReturnsAsync(subscription);
    }

    [TestMethod]
    public async Task UpdateInfo_NewsletterTicked_NoSubscription_InsertsInactiveAndSendsActivation()
    {
        SetSubscription(null);

        await UpdateNewsletter(true);

        Assert.IsTrue(_activationSent);

        _newsLetterSubscriptionService.Verify(s => s.InsertNewsLetterSubscription(
            It.Is<NewsLetterSubscription>(n => !n.Active && n.Email == "old@x.com" && n.StoreId == "s1"),
            It.IsAny<bool>()), Times.Once);
        _newsletterMessageProviderService.Verify(m => m.SendNewsLetterSubscriptionActivationMessage(
            It.Is<NewsLetterSubscription>(n => !n.Active), "l1",
            It.Is<Domain.Stores.DomainHost>(h => h.HostName == "shop.example")), Times.Once);
    }

    [TestMethod]
    public async Task UpdateInfo_NewsletterTicked_InactiveSubscription_StaysInactiveAndSendsActivation()
    {
        var subscription = new NewsLetterSubscription { Id = "n1", Email = "old@x.com", StoreId = "s1" };
        SetSubscription(subscription);

        await UpdateNewsletter(true);

        Assert.IsTrue(_activationSent);
        Assert.IsFalse(subscription.Active);
        _newsletterMessageProviderService.Verify(m => m.SendNewsLetterSubscriptionActivationMessage(subscription,
            "l1", It.IsAny<Domain.Stores.DomainHost>()), Times.Once);
    }

    [TestMethod]
    public async Task UpdateInfo_NewsletterTicked_ActiveSubscription_StaysActiveWithoutActivation()
    {
        var subscription = new NewsLetterSubscription { Id = "n1", Email = "old@x.com", StoreId = "s1", Active = true };
        SetSubscription(subscription);

        await UpdateNewsletter(true);

        Assert.IsFalse(_activationSent);
        Assert.IsTrue(subscription.Active);
        _newsLetterSubscriptionService.Verify(s => s.InsertNewsLetterSubscription(It.IsAny<NewsLetterSubscription>(),
            It.IsAny<bool>()), Times.Never);
        _newsletterMessageProviderService.Verify(m => m.SendNewsLetterSubscriptionActivationMessage(
            It.IsAny<NewsLetterSubscription>(), It.IsAny<string>(), It.IsAny<Domain.Stores.DomainHost>()),
            Times.Never);
    }

    [TestMethod]
    public async Task UpdateInfo_NewsletterUnticked_ActiveSubscription_IsDeactivatedWithoutMessage()
    {
        var subscription = new NewsLetterSubscription { Id = "n1", Email = "old@x.com", StoreId = "s1", Active = true };
        SetSubscription(subscription);

        await UpdateNewsletter(false);

        Assert.IsFalse(_activationSent);
        Assert.IsFalse(subscription.Active);
        _newsLetterSubscriptionService.Verify(s => s.UpdateNewsLetterSubscription(subscription, It.IsAny<bool>()),
            Times.Once);
        _newsletterMessageProviderService.Verify(m => m.SendNewsLetterSubscriptionActivationMessage(
            It.IsAny<NewsLetterSubscription>(), It.IsAny<string>(), It.IsAny<Domain.Stores.DomainHost>()),
            Times.Never);
    }

    [TestMethod]
    public async Task UpdateInfo_ProviderOnly_EmailNotChanged()
    {
        var customer = await Update(new OidcLoginConfig { SignInMode = OidcSignInMode.ProviderOnly });
        Assert.AreEqual("old@x.com", customer.Email);
    }

    [TestMethod]
    public async Task UpdateInfo_Mixed_EmailChanged()
    {
        var customer = await Update(new OidcLoginConfig());
        Assert.AreEqual("new@x.com", customer.Email);
    }

    [TestMethod]
    public async Task UpdateInfo_MixedCaseEmail_IsStoredLowercased()
    {
        //stored as typed, the lowercased sign-in lookup missed it and the customer could no longer sign in
        var customer = await Update(new OidcLoginConfig(), email: "  New.Me@X.COM ");

        Assert.AreEqual("new.me@x.com", customer.Email);
        Assert.IsNotNull(_customerService);
        _customerService.Verify(c => c.UpdateCustomerField(customer,
            It.IsAny<Expression<Func<Customer, string>>>(), "new.me@x.com"), Times.AtLeastOnce);
    }

    [TestMethod]
    public async Task UpdateInfo_NewEmail_UsernamesDisabled_UsernameFollows()
    {
        var customer = await Update(new OidcLoginConfig());

        Assert.AreEqual("new@x.com", customer.Username);
    }

    [TestMethod]
    public async Task UpdateInfo_SameEmailInOtherCase_ChangesNothing()
    {
        var customer = await Update(new OidcLoginConfig(), email: "OLD@X.com");

        Assert.AreEqual("old@x.com", customer.Email);
        Assert.IsNotNull(_customerService);
        _customerService.Verify(c => c.UpdateCustomerField(It.IsAny<Customer>(),
            It.IsAny<Expression<Func<Customer, string>>>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    [DataRow(false, OidcSignInMode.Mixed)]
    [DataRow(true, OidcSignInMode.ProviderOnly)]
    public async Task UpdateInfo_EmailStoredInMixedCaseByOlderEdits_IsRepaired(bool allowChange, OidcSignInMode mode)
    {
        //the same address, so repaired even where changing the e-mail is not allowed
        var customer = await Update(new OidcLoginConfig { SignInMode = mode },
            new CustomerSettings { AllowUsersToChangeEmail = allowChange },
            new Customer { Id = "c1", Email = "Old@X.com", Username = "Old@X.com" }, email: "Old@X.com");

        Assert.AreEqual("old@x.com", customer.Email);
    }

    [TestMethod]
    public async Task UpdateInfo_EmailChangeNotAllowed_OtherAddressIsNotTaken()
    {
        var customer = await Update(new OidcLoginConfig(), new CustomerSettings { AllowUsersToChangeEmail = false });

        Assert.AreEqual("old@x.com", customer.Email);
    }

    [TestMethod]
    public async Task UpdateInfo_MixedCaseUsername_IsStoredLowercased()
    {
        var settings = new CustomerSettings { UsernamesEnabled = true, AllowUsersToChangeUsernames = true };
        var customer = await Update(new OidcLoginConfig(), settings,
            new Customer { Id = "c1", Email = "old@x.com", Username = "old" }, email: "old@x.com", username: " John ");

        Assert.AreEqual("john", customer.Username);
        //with usernames on, the e-mail does not drive the username
        Assert.AreEqual("old@x.com", customer.Email);
    }

    [TestMethod]
    public async Task UpdateInfo_SameUsernameInOtherCase_ChangesNothing()
    {
        var settings = new CustomerSettings { UsernamesEnabled = true, AllowUsersToChangeUsernames = true };
        await Update(new OidcLoginConfig(), settings,
            new Customer { Id = "c1", Email = "old@x.com", Username = "john" }, email: "old@x.com", username: "John");

        Assert.IsNotNull(_customerService);
        _customerService.Verify(c => c.UpdateCustomerField(It.IsAny<Customer>(),
            It.IsAny<Expression<Func<Customer, string>>>(), It.IsAny<string>()), Times.Never);
    }
}
