using FluentValidation;
using Grand.Module.Api.Models.Common;
using Grand.Business.Core.Interfaces.Authentication;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Validators;

namespace Grand.Module.Api.Validators.Common;

public class LoginWebValidator : BaseGrandValidator<LoginWebModel>
{
    public LoginWebValidator(
        IEnumerable<IValidatorConsumer<LoginWebModel>> validators,
        FrontendAPIConfig apiConfig,
        CustomerSettings customerSettings,
        ICustomerService customerService,
        ICustomerManagerService customerManagerService,
        IContextAccessor contextAccessor,
        ICustomerLoginAttemptService customerLoginAttemptService)
        : base(validators)
    {
        var storeId = contextAccessor.StoreContext.CurrentStore.Id;

        if (!apiConfig.Enabled)
        {
            RuleFor(x => x).Must(_ => false).WithMessage("API is disabled");
        }
        else
        {
            RuleFor(x => x.Email).NotEmpty().WithMessage("Email is required");
            RuleFor(x => x.Password).NotEmpty().WithMessage("Password is required");
            RuleFor(x => x).MustAsync(async (x, cancellationToken) =>
            {
                if (!string.IsNullOrEmpty(x.Email) && !string.IsNullOrEmpty(x.Password))
                {
                    var customer = await customerService.GetCustomerByEmail(x.Email.ToLowerInvariant(), storeId);
                    if (customer is { Active: true, Deleted: false } && !customer.IsSystemAccount())
                    {
                        string password;
                        try
                        {
                            password = Encoding.UTF8.GetString(Convert.FromBase64String(x.Password ?? ""));
                        }
                        catch (FormatException)
                        {
                            return false;
                        }

                        //a locked-out account cannot sign in here either, and a wrong password counts toward the
                        //lockout, as on the storefront login page
                        if (await customerLoginAttemptService.CheckPassword(customer, password) !=
                            CustomerLoginResults.Successful)
                            return false;

                        //LoginCustomer looks the customer up by username when usernames are enabled
                        var result = await customerManagerService.LoginCustomer(
                            customerSettings.UsernamesEnabled ? customer.Username : x.Email, password, storeId,
                            SignInSurface.FrontendApi);
                        if (result != CustomerLoginResults.Successful)
                            return false;

                        //a successful sign-in clears the failed attempts, as the login page's does
                        await customerLoginAttemptService.SignedIn(customer);
                        return true;
                    }
                }

                return false;
            }).WithMessage("Customer not exist or password is wrong");
        }
    }
}