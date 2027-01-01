using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Messages.Services;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Messages;
using Grand.Domain.Stores;
using Grand.Domain.Vendors;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Messages.Tests.Services;

/// <summary>
///     The subject of a contact form is typed by the visitor: it is shown as typed and never read as a template
/// </summary>
[TestClass]
public class ContactMessageProviderServiceTests
{
    private const string TemplateSyntax =
        "{{Store.Name}} {% for i in (1..3) %}x{% endfor %} {{ContactUs.Subject}}";

    private const string SpecialCharacters = "Tom & Jerry <b> \"quoted\" 'single' &amp; zażółć";

    private readonly Store _store = new() { Url = "https://localhost/" };
    private readonly CustomerMessageProviderService _customerService;
    private readonly VendorMessageProviderService _vendorService;
    private QueuedEmail _queued = new();

    public ContactMessageProviderServiceTests()
    {
        var lookup = new Mock<IMessageLookupService>();
        lookup.Setup(x => x.EnsureLanguageIsActive(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new Language());
        lookup.Setup(x => x.GetMessageTemplate(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new MessageTemplate {
                Subject = "Message from {{ContactUs.SenderName}}",
                Body = "[{{ContactUs.Subject}}]"
            });
        lookup.Setup(x => x.GetEmailAccountOfMessageTemplate(It.IsAny<MessageTemplate>(), It.IsAny<string>()))
            .ReturnsAsync(new EmailAccount { Email = "store@example.com" });

        var queuedEmailService = new Mock<IQueuedEmailService>();
        queuedEmailService.Setup(x => x.InsertQueuedEmail(It.IsAny<QueuedEmail>()))
            .Callback<QueuedEmail>(email => _queued = email);
        var messageService = new MessageProviderService(queuedEmailService.Object);
        var mediator = new Mock<IMediator>();

        _customerService = new CustomerMessageProviderService(lookup.Object, messageService, mediator.Object,
            new CommonSettings());
        _vendorService = new VendorMessageProviderService(lookup.Object, messageService, mediator.Object,
            new CommonSettings());
    }

    private Task<int> SendContactUs(string subject) =>
        _customerService.SendContactUsMessage(new Customer(), _store, "1", "visitor@example.com", "Visitor",
            subject, "body", "", [], "");

    private Task<int> SendContactVendor(string subject) =>
        _vendorService.SendContactVendorMessage(new Customer(), _store,
            new Vendor { Name = "Vendor", Email = "vendor@example.com" }, "1", "visitor@example.com", "Visitor",
            subject, "body", "");

    [TestMethod]
    [DataRow(TemplateSyntax)]
    [DataRow(SpecialCharacters)]
    public async Task SendContactUsMessage_TypedSubject_QueuedAsTyped(string subject)
    {
        await SendContactUs(subject);

        Assert.AreEqual(subject, _queued.Subject);
    }

    [TestMethod]
    [DataRow(TemplateSyntax)]
    [DataRow(SpecialCharacters)]
    public async Task SendContactVendorMessage_TypedSubject_QueuedAsTyped(string subject)
    {
        await SendContactVendor(subject);

        Assert.AreEqual(subject, _queued.Subject);
    }

    [TestMethod]
    public async Task SendContactUsMessage_SubjectTokenInBody_IsHtmlEncoded()
    {
        await SendContactUs("<b>");

        Assert.AreEqual("[&lt;b&gt;]", _queued.Body);
    }

    [TestMethod]
    public async Task SendContactVendorMessage_SubjectTokenInBody_IsHtmlEncoded()
    {
        await SendContactVendor("<b>");

        Assert.AreEqual("[&lt;b&gt;]", _queued.Body);
    }

    [TestMethod]
    public async Task SendContactUsMessage_NoSubject_UsesTemplateSubject()
    {
        await SendContactUs("");

        Assert.AreEqual("Message from Visitor", _queued.Subject);
    }

    [TestMethod]
    public async Task SendContactVendorMessage_NoSubject_UsesTemplateSubject()
    {
        await SendContactVendor("");

        Assert.AreEqual("Message from Visitor", _queued.Subject);
    }
}
