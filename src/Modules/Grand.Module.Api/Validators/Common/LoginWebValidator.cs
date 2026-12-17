using FluentValidation;
using Grand.Module.Api.Models.Common;
using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Authentication;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Data;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Validators;
using Grand.Mediator;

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
        IMediator mediator,
        IResourceLock resourceLock)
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
                    //a locked-out account cannot sign in here either, as on the storefront login page
                    if (customer is { Active: true, Deleted: false } && !customer.IsSystemAccount() &&
                        !(customer.CannotLoginUntilDateUtc > DateTime.UtcNow))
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

                        //LoginCustomer looks the customer up by username when usernames are enabled
                        var result = await customerManagerService.LoginCustomer(
                            customerSettings.UsernamesEnabled ? customer.Username : x.Email, password, storeId,
                            SignInSurface.FrontendApi);
                        //counted like a wrong password on the login page, so lockout applies to this sign-in too
                        if (result == CustomerLoginResults.WrongPassword)
                            await mediator.Publish(new CustomerLoginFailedEvent(customer, "wrong credentials"),
                                cancellationToken);
                        if (result != CustomerLoginResults.Successful)
                            return false;

                        //a successful sign-in clears the failed attempts, as the login page's does
                        await using var _ = await resourceLock.Acquire([$"CustomerLogin:{customer.Id}"],
                            cancellationToken);
                        //a parallel wrong password may have locked the account since it was read above
                        var current = await customerService.GetCustomerById(customer.Id);
                        if (current == null) return false;
                        current.LastLoginDateUtc = DateTime.UtcNow;
                        if (!(current.CannotLoginUntilDateUtc > DateTime.UtcNow))
                        {
                            current.FailedLoginAttempts = 0;
                            current.CannotLoginUntilDateUtc = null;
                        }

                        await customerService.UpdateCustomerLastLoginDate(current);
                        return true;
                    }
                }

                return false;
            }).WithMessage("Customer not exist or password is wrong");
        }
    }
}