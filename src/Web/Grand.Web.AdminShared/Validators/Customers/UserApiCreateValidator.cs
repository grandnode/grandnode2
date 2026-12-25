using FluentValidation;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Infrastructure;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Customers;
using Grand.Web.Common.Localization;

#pragma warning disable CS0618 //API users stay supported until removed

namespace Grand.Web.AdminShared.Validators.Customers;

public class UserApiCreateValidator : BaseGrandValidator<UserApiCreateModel>
{
    public UserApiCreateValidator(
        IEnumerable<IValidatorConsumer<UserApiCreateModel>> validators,
        IRequestTranslationService translationService, ICustomerService customerService,
        IUserApiService userApiService, IGroupService groupService, IContextAccessor contextAccessor)
        : base(validators)
    {
        RuleFor(x => x.Password).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.System.UserApi.Password.Required"));
        RuleFor(x => x.Email).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.System.UserApi.Email.Required"));
        RuleFor(x => x).MustAsync(async (x, _, _) =>
        {
            if (!string.IsNullOrEmpty(x.Email))
            {
                var customer = await customerService.GetCustomerByEmail(x.Email.ToLowerInvariant());
                if (customer is { Active: true, IsSystemAccount: false })
                    return true;
            }

            return false;
        }).WithMessage(translationService.GetResource("Admin.System.UserApi.Email.CustomerNotExist"));
        RuleFor(x => x.Email).MustAsync(async (email, _) =>
            {
                if (string.IsNullOrEmpty(email))
                    return true;
                var customer = await customerService.GetCustomerByEmail(email.ToLowerInvariant());
                return customer == null || await groupService.IsAdmin(contextAccessor.WorkContext.CurrentCustomer) ||
                       !await groupService.IsAdmin(customer);
            })
            .WithMessage("Only administrators can manage an API user of an administrator");
        RuleFor(x => x.Email).MustAsync(async (email, _) =>
                string.IsNullOrEmpty(email) || await userApiService.GetUserByEmail(email) == null)
            .WithMessage(translationService.GetResource("Admin.System.UserApi.Email.Registered"));
    }
}