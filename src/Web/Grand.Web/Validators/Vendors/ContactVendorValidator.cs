using FluentValidation;
using Grand.Domain.Common;
using Grand.Infrastructure.Models;
using Grand.Infrastructure.Validators;
using Grand.SharedKernel.Captcha;
using Grand.Web.Common.Security.Captcha;
using Grand.Web.Common.Validators;
using Grand.Web.Models.Vendors;
using Grand.Web.Common.Localization;
using Grand.Web.Validators.Contact;

namespace Grand.Web.Validators.Vendors;

public class ContactVendorValidator : BaseGrandValidator<ContactVendorModel>
{
    public ContactVendorValidator(
        IEnumerable<IValidatorConsumer<ContactVendorModel>> validators,
        IEnumerable<IValidatorConsumer<ICaptchaValidModel>> validatorsCaptcha,
        CaptchaSettings captchaSettings,
        IHttpContextAccessor contextAccessor, IGoogleReCaptchaValidator googleReCaptchaValidator,
        IRequestTranslationService translationService, CommonSettings commonSettings)
        : base(validators)
    {
        RuleFor(x => x.Email).NotEmpty().WithMessage(translationService.GetResource("ContactVendor.Email.Required"));
        RuleFor(x => x.Email).EmailAddress().WithMessage(translationService.GetResource("Common.WrongEmail"));
        RuleFor(x => x.FullName).NotEmpty()
            .WithMessage(translationService.GetResource("ContactVendor.FullName.Required"));
        if (commonSettings.SubjectFieldOnContactUsForm)
        {
            RuleFor(x => x.Subject).NotEmpty()
                .WithMessage(translationService.GetResource("ContactVendor.Subject.Required"));
            RuleFor(x => x.Subject).MaximumLength(ContactUsValidator.MaxSubjectLength)
                .WithMessage(string.Format(translationService.GetResource("ContactUs.TextboxMaximumLength"),
                    translationService.GetResource("ContactVendor.Subject"), ContactUsValidator.MaxSubjectLength));
        }
        RuleFor(x => x.Enquiry).NotEmpty()
            .WithMessage(translationService.GetResource("ContactVendor.Enquiry.Required"));

        if (captchaSettings.Enabled && captchaSettings.ShowOnContactUsPage)
        {
            RuleFor(x => x.Captcha).NotNull().WithMessage(translationService.GetResource("Account.Captcha.Required"));
            RuleFor(x => x.Captcha)
                .SetValidator(new CaptchaValidator(validatorsCaptcha, contextAccessor, googleReCaptchaValidator));
        }
    }
}