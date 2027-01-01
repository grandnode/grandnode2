using Grand.Business.Core.Interfaces.Marketing.Contacts;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Messages;
using Grand.Infrastructure;
using Grand.Infrastructure.Models;
using Grand.Infrastructure.Validators;
using Grand.SharedKernel.Captcha;
using Grand.Web.Common.Localization;
using Grand.Web.Common.Security.Captcha;
using Grand.Web.Models.Contact;
using Grand.Web.Models.Vendors;
using Grand.Web.Validators.Contact;
using Grand.Web.Validators.Vendors;
using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Validators.Contact;

[TestClass]
public class ContactSubjectValidatorTests
{
    private const string TooLong = "ContactUs.TextboxMaximumLength";

    private readonly CommonSettings _commonSettings = new() { SubjectFieldOnContactUsForm = true };
    private readonly Mock<IRequestTranslationService> _translation = new();

    public ContactSubjectValidatorTests()
    {
        _translation.Setup(x => x.GetResource(It.IsAny<string>())).Returns((string key) => key);
        _translation.Setup(x => x.GetResource(TooLong)).Returns("{0}|{1}");
    }

    private ContactUsValidator ContactUs()
    {
        var parser = new Mock<IContactAttributeParser>();
        parser.Setup(x => x.ParseContactAttributes(It.IsAny<IList<CustomAttribute>>())).ReturnsAsync([]);
        var attributes = new Mock<IContactAttributeService>();
        attributes.Setup(x => x.GetAllContactAttributes(It.IsAny<CatalogAccess>()))
            .ReturnsAsync([]);
        var context = new Mock<IContextAccessor>();
        context.Setup(x => x.WorkContext.CurrentCustomer).Returns(new Customer());
        context.Setup(x => x.StoreContext.CurrentStore).Returns(new Domain.Stores.Store());

        return new ContactUsValidator(new List<IValidatorConsumer<ContactUsModel>>(),
            new List<IValidatorConsumer<ICaptchaValidModel>>(), parser.Object, attributes.Object, context.Object,
            _translation.Object, _commonSettings, new CaptchaSettings(), Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IGoogleReCaptchaValidator>());
    }

    private ContactVendorValidator ContactVendor() =>
        new(new List<IValidatorConsumer<ContactVendorModel>>(),
            new List<IValidatorConsumer<ICaptchaValidModel>>(), new CaptchaSettings(),
            Mock.Of<IHttpContextAccessor>(), Mock.Of<IGoogleReCaptchaValidator>(), _translation.Object,
            _commonSettings);

    private static ContactUsModel ContactUsModel(string subject) =>
        new() { Email = "ann@example.com", FullName = "Ann", Enquiry = "Hello", Subject = subject };

    private static ContactVendorModel ContactVendorModel(string subject) =>
        new() { Email = "ann@example.com", FullName = "Ann", Enquiry = "Hello", Subject = subject };

    [TestMethod]
    public async Task ContactUs_SubjectAtLimit_Valid()
    {
        var result = await ContactUs()
            .ValidateAsync(ContactUsModel(new string('a', ContactUsValidator.MaxSubjectLength)));

        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ContactUs_SubjectOverLimit_Error()
    {
        var result = await ContactUs()
            .ValidateAsync(ContactUsModel(new string('a', ContactUsValidator.MaxSubjectLength + 1)));

        Assert.AreEqual($"ContactUs.Subject|{ContactUsValidator.MaxSubjectLength}",
            result.Errors.Single().ErrorMessage);
    }

    [TestMethod]
    public async Task ContactVendor_SubjectAtLimit_Valid()
    {
        var result = await ContactVendor()
            .ValidateAsync(ContactVendorModel(new string('a', ContactUsValidator.MaxSubjectLength)));

        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ContactVendor_SubjectOverLimit_Error()
    {
        var result = await ContactVendor()
            .ValidateAsync(ContactVendorModel(new string('a', ContactUsValidator.MaxSubjectLength + 1)));

        Assert.AreEqual($"ContactVendor.Subject|{ContactUsValidator.MaxSubjectLength}",
            result.Errors.Single().ErrorMessage);
    }
}
