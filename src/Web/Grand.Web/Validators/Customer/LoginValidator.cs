using FluentValidation;
using Grand.Business.Core.Interfaces.Authentication;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Infrastructure.Models;
using Grand.Infrastructure.Validators;
using Grand.SharedKernel.Captcha;
using Grand.Web.Common.Validators;
using Grand.Web.Models.Customer;
using Grand.Web.Common.Localization;

namespace Grand.Web.Validators.Customer;

public class LoginValidator : BaseGrandValidator<LoginModel>
{
    public LoginValidator(
        IEnumerable<IValidatorConsumer<LoginModel>> validators,
        IEnumerable<IValidatorConsumer<ICaptchaValidModel>> validatorsCaptcha,
        ICustomerService customerService, IGroupService groupService,
        ICustomerLoginAttemptService customerLoginAttemptService,
        IRequestTranslationService translationService, CustomerSettings customerSettings, CaptchaSettings captchaSettings,
        IHttpContextAccessor contextAccessor, IGoogleReCaptchaValidator googleReCaptchaValidator,
        IContextAccessor workContextAccessor,
        IExternalSignInPolicy externalSignInPolicy)
        : base(validators)
    {
        var storeId = workContextAccessor.StoreContext.CurrentStore.Id;

        if (!customerSettings.UsernamesEnabled)
        {
            RuleFor(x => x.Email).NotEmpty()
                .WithMessage(translationService.GetResource("Account.Login.Fields.Email.Required"));

            RuleFor(x => x.Email).EmailAddress().WithMessage(translationService.GetResource("Common.WrongEmail"));
        }
        else
        {
            RuleFor(x => x.Username).NotEmpty()
                .WithMessage(translationService.GetResource("Account.Login.Fields.UserName.Required"));
        }

        RuleFor(x => x.Password).NotEmpty()
            .WithMessage(translationService.GetResource("Account.Login.Fields.Password.Required"));

        RuleFor(x => x).CustomAsync(async (x, context, _) =>
        {
            var customer = customerSettings.UsernamesEnabled
                ? await customerService.GetCustomerByUsername(x.Username, storeId)
                : await customerService.GetCustomerByEmail(x.Email, storeId);

            //an address without an account answers as a wrong password, so the form does not tell which addresses
            //have one; whether an account is active is told only to someone who knows its password
            switch (customer)
            {
                case null or { Deleted: true }:
                    context.AddFailure(translationService.GetResource("Account.Login.WrongCredentials"));
                    break;
                case not null when !await groupService.IsRegistered(customer):
                    context.AddFailure(translationService.GetResource("Account.Login.WrongCredentials"));
                    break;
                case { CannotLoginUntilDateUtc: not null }
                    when customer!.CannotLoginUntilDateUtc.Value > DateTime.UtcNow:
                    context.AddFailure(translationService.GetResource("Account.Login.WrongCredentials.LockedOut"));
                    break;
                case not null:
                    {
                        //a parallel guess may have locked the account since it was read above
                        var result = await customerLoginAttemptService.CheckPassword(customer, x.Password);
                        if (result == CustomerLoginResults.LockedOut)
                        {
                            context.AddFailure(translationService.GetResource("Account.Login.WrongCredentials.LockedOut"));
                        }
                        else if (result != CustomerLoginResults.Successful)
                        {
                            context.AddFailure(translationService.GetResource("Account.Login.WrongCredentials"));
                        }
                        else if (!customer.Active)
                        {
                            context.AddFailure(translationService.GetResource("Account.Login.WrongCredentials.NotActive"));
                        }
                        else if (await externalSignInPolicy.PasswordSignIn(customer, SignInSurface.Storefront) is { Allowed: false } decision)
                        {
                            context.AddFailure(decision.Provider != null
                                ? string.Format(
                                    translationService.GetResource("Account.Login.WrongCredentials.ExternalSignInRequired"),
                                    decision.Provider.FriendlyName)
                                : translationService.GetResource("Account.Login.ExternalSignInUnavailable"));
                        }

                        break;
                    }
            }
        });

        if (captchaSettings.Enabled && captchaSettings.ShowOnLoginPage)
        {
            RuleFor(x => x.Captcha).NotNull().WithMessage(translationService.GetResource("Account.Captcha.Required"));
            RuleFor(x => x.Captcha)
                .SetValidator(new CaptchaValidator(validatorsCaptcha, contextAccessor, googleReCaptchaValidator));
        }
    }
}