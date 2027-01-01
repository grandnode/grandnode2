using FluentValidation;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Validators;
using Grand.SharedKernel.Extensions;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Customers;
using System.Text.RegularExpressions;
using Grand.Web.Common.Localization;

namespace Grand.Web.AdminShared.Validators.Customers;

public class CustomerValidator : BaseGrandValidator<CustomerModel>
{
    public CustomerValidator(
        IEnumerable<IValidatorConsumer<CustomerModel>> validators,
        IRequestTranslationService translationService,
        ICountryService countryService,
        IContextAccessor contextAccessor,
        ICustomerService customerService,
        IGroupService groupService,
        CustomerSettings customerSettings,
        CustomerConfig customerConfig,
        IAdminDataScope<Customer> scope)
        : base(validators)
    {
        CustomerCreateValidator();
        CustomerEditValidator();

        //customer email - a guest has none, and staying a guest must not take inventing one
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage(translationService.GetResource("Admin.Customers.Customers.Fields.Email.Required"))
            .EmailAddress().WithMessage(translationService.GetResource("Admin.Customers.Customers.Fields.Email.Required"))
            .WhenAsync(async (x, _) => !string.IsNullOrEmpty(x.Email) || !await StaysGuestWithoutEmail(x));

        //store - required only when the editor is not an administrator (admins may manage store-independent
        //back-office/system accounts that have no store)
        RuleFor(x => x.StoreId).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Customers.Customers.Fields.Store.Required"))
            .WhenAsync(async (_, _) => !await groupService.IsAdmin(contextAccessor.WorkContext.CurrentCustomer));

        //a store manager can only assign a customer to his own store
        RuleFor(x => x.StoreId).MustAsync(async (storeId, _) =>
                !await groupService.IsStoreManager(contextAccessor.WorkContext.CurrentCustomer) ||
                storeId == contextAccessor.WorkContext.CurrentCustomer.StaffStoreId)
            .WithMessage(
                translationService.GetResource("Admin.Customers.Customers.Fields.Store.MustBeCurrentStore"));

        //form fields
        if (customerSettings.CountryEnabled && customerSettings.CountryRequired)
            RuleFor(x => x.CountryId)
                .NotEqual("")
                .WithMessage(translationService.GetResource("Account.Fields.Country.Required"));

        if (customerSettings.CountryEnabled &&
            customerSettings.StateProvinceEnabled &&
            customerSettings.StateProvinceRequired)
            RuleFor(x => x.StateProvinceId).MustAsync(async (x, y, _) =>
            {
                var countryId = !string.IsNullOrEmpty(x.CountryId) ? x.CountryId : "";
                var country = await countryService.GetCountryById(countryId);
                if (country != null && country.StateProvinces.Any())
                {
                    //if yes, then ensure that state is selected
                    if (string.IsNullOrEmpty(y)) return false;

                    if (country.StateProvinces.FirstOrDefault(x => x.Id == y) != null)
                        return true;
                }

                return false;
            }).WithMessage(translationService.GetResource("Account.Fields.StateProvince.Required"));

        if (customerSettings.CompanyRequired && customerSettings.CompanyEnabled)
            RuleFor(x => x.Company).NotEmpty()
                .WithMessage(translationService.GetResource("Admin.Customers.Customers.Fields.Company.Required"));
        if (customerSettings.StreetAddressRequired && customerSettings.StreetAddressEnabled)
            RuleFor(x => x.StreetAddress).NotEmpty().WithMessage(
                translationService.GetResource("Admin.Customers.Customers.Fields.StreetAddress.Required"));
        if (customerSettings.StreetAddress2Required && customerSettings.StreetAddress2Enabled)
            RuleFor(x => x.StreetAddress2).NotEmpty().WithMessage(
                translationService.GetResource("Admin.Customers.Customers.Fields.StreetAddress2.Required"));
        if (customerSettings.ZipPostalCodeRequired && customerSettings.ZipPostalCodeEnabled)
            RuleFor(x => x.ZipPostalCode).NotEmpty().WithMessage(
                translationService.GetResource("Admin.Customers.Customers.Fields.ZipPostalCode.Required"));
        if (customerSettings.CityRequired && customerSettings.CityEnabled)
            RuleFor(x => x.City).NotEmpty()
                .WithMessage(translationService.GetResource("Admin.Customers.Customers.Fields.City.Required"));
        if (customerSettings.PhoneRequired && customerSettings.PhoneEnabled)
            RuleFor(x => x.Phone).NotEmpty()
                .WithMessage(translationService.GetResource("Admin.Customers.Customers.Fields.Phone.Required"));
        if (customerSettings.FaxRequired && customerSettings.FaxEnabled)
            RuleFor(x => x.Fax).NotEmpty()
                .WithMessage(translationService.GetResource("Admin.Customers.Customers.Fields.Fax.Required"));

        //trade credit: both numbers or neither, and only on a company owner - a sub-account buys on its owner's
        RuleFor(x => x.CreditLimit).GreaterThanOrEqualTo(0).When(x => x.CreditLimit.HasValue)
            .WithMessage(translationService.GetResource("Admin.Customers.Customers.Fields.CreditLimit.Invalid"));
        RuleFor(x => x.PaymentTermDays).InclusiveBetween(0, 365).When(x => x.PaymentTermDays.HasValue)
            .WithMessage(translationService.GetResource("Admin.Customers.Customers.Fields.PaymentTermDays.Invalid"));
        RuleFor(x => x).Custom((x, context) =>
        {
            if (!x.CreditLimit.HasValue && !x.PaymentTermDays.HasValue)
                return;
            if (x.CreditLimit.HasValue != x.PaymentTermDays.HasValue)
                context.AddFailure(nameof(x.CreditLimit),
                    translationService.GetResource("Admin.Customers.Customers.Fields.TradeCredit.BothRequired"));
            if (!string.IsNullOrWhiteSpace(x.Owner))
                context.AddFailure(nameof(x.CreditLimit),
                    translationService.GetResource("Admin.Customers.Customers.Fields.TradeCredit.SubAccount"));
        });

        RuleFor(x => x).Custom((x, context) =>
        {
            if (!string.IsNullOrEmpty(x.Password) && !string.IsNullOrEmpty(customerSettings.PasswordRegularExpression))
            {
                var passwordRegex = new Regex(customerSettings.PasswordRegularExpression, RegexOptions.Compiled, TimeSpan.FromSeconds(1));
                if (!passwordRegex.Match(x.Password).Success)
                    context.AddFailure(translationService.GetResource("Account.Fields.Password.Validation"));
            }
            if (string.IsNullOrWhiteSpace(x.Username) && customerSettings.UsernamesEnabled)
                context.AddFailure("The username cannot be empty");
        });

        //the store the record is saved to: a panel with a default store (Store) replaces the posted value with it,
        //so e-mail and username have to be free there
        async Task<string?> TargetStoreId(CustomerModel model) =>
            await scope.GetDefaultStoreIdAsync() ?? model.StoreId;

        async Task<bool> StaysGuestWithoutEmail(CustomerModel model)
        {
            if (string.IsNullOrEmpty(model.Id)) return false;

            var customer = await customerService.GetCustomerById(model.Id);
            if (customer == null || !string.IsNullOrEmpty(customer.Email)) return false;

            var registered = await groupService.GetCustomerGroupBySystemName(SystemCustomerGroupNames.Registered);
            return registered == null || model.CustomerGroups == null || !model.CustomerGroups.Contains(registered.Id);
        }

        async Task<string> ValidateCustomerGroups(IList<CustomerGroup> customerGroups, CustomerModel customerModel)
        {
            ArgumentNullException.ThrowIfNull(customerGroups);

            //ensure a customer is not added to both 'Guests' and 'Registered' customer groups
            //ensure that a customer is in at least one required role ('Guests' and 'Registered')
            var isInGuestsGroup =
                customerGroups.FirstOrDefault(cr => cr.SystemName == SystemCustomerGroupNames.Guests) != null;
            var isInRegisteredGroup =
                customerGroups.FirstOrDefault(cr => cr.SystemName == SystemCustomerGroupNames.Registered) != null;
            var isAdminGroup =
                customerGroups.FirstOrDefault(cr => cr.SystemName == SystemCustomerGroupNames.Administrators) != null;
            var isVendorGroup =
                customerGroups.FirstOrDefault(cr => cr.SystemName == SystemCustomerGroupNames.Vendors) != null;
            var isStaffGroup = customerGroups.FirstOrDefault(cr => cr.SystemName == SystemCustomerGroupNames.StoreManager) !=
                               null;
            var isSalesGroup =
                customerGroups.FirstOrDefault(cr => cr.SystemName == SystemCustomerGroupNames.SalesManager) != null;

            switch (isInGuestsGroup)
            {
                case true when isInRegisteredGroup:
                    return "The customer cannot be in both 'Guests' and 'Registered' customer groups";
                case false when !isInRegisteredGroup:
                    return "Add the customer to 'Guests' or 'Registered' customer group";
            }

            if (await groupService.IsSalesManager(contextAccessor.WorkContext.CurrentCustomer) &&
                (isInGuestsGroup || customerGroups.Count != 1))
                return "Sales manager can assign role 'Registered' only";

            if (!await groupService.IsAdmin(contextAccessor.WorkContext.CurrentCustomer) && isAdminGroup)
                return "Only administrators can assign role 'Administrators'";

            switch (isAdminGroup)
            {
                case true when !string.IsNullOrEmpty(customerModel.VendorId):
                    return "A customer who is associated with a vendor can't be assigned the 'Administrator' role";
                case true when !string.IsNullOrEmpty(customerModel.StaffStoreId):
                    return "A customer who is associated with a staff can't be assigned the 'Administrator' role";
            }

            switch (isVendorGroup)
            {
                case true when string.IsNullOrEmpty(customerModel.VendorId):
                    return translationService.GetResource(
                        "Admin.Customers.Customers.CannotBeInVendoGroupWithoutVendorAssociated");
                case true when string.IsNullOrEmpty(customerModel.VendorId):
                    return translationService.GetResource(
                        "Admin.Customers.Customers.CannotBeInVendoGroupWithoutVendorAssociated");
                case true when isStaffGroup:
                    return translationService.GetResource("Admin.Customers.Customers.VendorShouldNotbeStaff");
            }

            if (isStaffGroup && string.IsNullOrEmpty(customerModel.StaffStoreId))
                return translationService.GetResource(
                    "Admin.Customers.Customers.CannotBeInStaffGroupWithoutStaffAssociated");

            if (isSalesGroup && string.IsNullOrEmpty(customerModel.SeId))
                return translationService.GetResource(
                    "Admin.Customers.Customers.CannotBeInSalesManagerGroupWithoutSalesEmployeeAssociated");

            //no errors
            return "";
        }

        //sub-accounts are one level deep: an owner is never a sub-account itself and a customer with
        //sub-accounts never becomes one, so the owner's access to their orders cannot chain further
        async Task ValidateOwner(CustomerModel x, Customer? customer, ValidationContext<CustomerModel> context)
        {
            if (string.IsNullOrWhiteSpace(x.Owner))
                return;

            //a panel with a default store (Store) cannot change the owner - the posted value is replaced before
            //the save - and checking it would tell a store manager about customers of other stores
            if (await scope.GetDefaultStoreIdAsync() is not null)
                return;

            var ownerEmail = x.Owner.Trim();

            //the owner already linked stays valid, so an unrelated edit of an existing account is never blocked -
            //unless the customer moves to another store, where the link has to hold in the new store's scope
            if (!string.IsNullOrEmpty(customer?.OwnerId) &&
                (!customerConfig.RegisterCustomersPerStore || customer.StoreId == x.StoreId))
            {
                var currentOwner = await customerService.GetCustomerById(customer.OwnerId);
                if (currentOwner != null &&
                    string.Equals(currentOwner.Email, ownerEmail, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            if (string.Equals(ownerEmail, x.Email?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                context.AddFailure(nameof(x.Owner),
                    translationService.GetResource("Admin.Customers.Customers.Fields.Owner.Self"));
                return;
            }

            var owner = await customerService.GetCustomerByEmail(ownerEmail, x.StoreId);
            if (owner == null || owner.Deleted)
            {
                context.AddFailure(nameof(x.Owner),
                    translationService.GetResource("Admin.Customers.Customers.Fields.Owner.NotFound"));
                return;
            }

            if (owner.Id == customer?.Id)
                context.AddFailure(nameof(x.Owner),
                    translationService.GetResource("Admin.Customers.Customers.Fields.Owner.Self"));
            else if (!string.IsNullOrEmpty(owner.OwnerId))
                context.AddFailure(nameof(x.Owner),
                    translationService.GetResource("Admin.Customers.Customers.Fields.Owner.IsSubAccount"));
            else if (!await groupService.IsRegistered(owner))
                context.AddFailure(nameof(x.Owner),
                    translationService.GetResource("Admin.Customers.Customers.Fields.Owner.NotRegistered"));
            else if (customer != null &&
                     (await customerService.GetAllCustomers(ownerId: customer.Id, pageSize: 1)).Count > 0)
                context.AddFailure(nameof(x.Owner),
                    translationService.GetResource("Admin.Customers.Customers.Fields.Owner.HasSubAccounts"));
        }

        void CustomerCreateValidator()
        {
            When(x => string.IsNullOrEmpty(x.Id), () =>
            {
                RuleFor(x => x).CustomAsync(async (x, context, y) =>
                {
                    if (!string.IsNullOrWhiteSpace(x.Email))
                    {
                        if (!CommonHelper.IsValidEmail(x.Email))
                            context.AddFailure(
                                translationService.GetResource("Account.EmailUsernameErrors.NewEmailIsNotValid"));

                        if (x.Email.Length > 100)
                            context.AddFailure(
                                translationService.GetResource("Account.EmailUsernameErrors.EmailTooLong"));

                        var customerByEmail = await customerService.GetCustomerByEmail(x.Email, await TargetStoreId(x));
                        if (customerByEmail != null)
                            context.AddFailure("Email is already registered");
                    }

                    await ValidateOwner(x, null, context);

                    if (!string.IsNullOrWhiteSpace(x.Username) && customerSettings.UsernamesEnabled)
                    {
                        var customerByUsername =
                            await customerService.GetCustomerByUsername(x.Username, await TargetStoreId(x));
                        if (customerByUsername != null)
                            context.AddFailure("Username is already registered");

                        if (x.Username.Length > 100)
                            context.AddFailure("Username is too long");
                    }

                    //validate customer groups
                    var allCustomerGroups = await groupService.GetAllCustomerGroups(showHidden: true);
                    var newCustomerGroups = allCustomerGroups.Where(customerGroup =>
                        x.CustomerGroups != null && x.CustomerGroups.Contains(customerGroup.Id)).ToList();
                    var customerGroupsError = await ValidateCustomerGroups(newCustomerGroups, x);
                    if (!string.IsNullOrEmpty(customerGroupsError)) context.AddFailure(customerGroupsError);
                });
            });
        }

        void CustomerEditValidator()
        {
            When(x => !string.IsNullOrEmpty(x.Id), () =>
            {
                RuleFor(x => x).CustomAsync(async (x, context, y) =>
                {
                    //validate customer groups
                    var allCustomerGroups = await groupService.GetAllCustomerGroups(showHidden: true);
                    var newCustomerGroups = allCustomerGroups.Where(customerGroup =>
                        x.CustomerGroups != null && x.CustomerGroups.Contains(customerGroup.Id)).ToList();

                    var customerGroupsError = await ValidateCustomerGroups(newCustomerGroups, x);
                    if (!string.IsNullOrEmpty(customerGroupsError)) context.AddFailure(customerGroupsError);

                    var customer = await customerService.GetCustomerById(x.Id);
                    await ValidateOwner(x, customer, context);

                    //only administrators manage an administrator: taking the role away would let anyone else
                    //change the account, its password included
                    if (customer != null && newCustomerGroups.All(g => g.SystemName != SystemCustomerGroupNames.Administrators) &&
                        await groupService.IsAdmin(customer) &&
                        !await groupService.IsAdmin(contextAccessor.WorkContext.CurrentCustomer))
                        context.AddFailure("Only administrators can remove role 'Administrators'");

                    if (await groupService.IsSalesManager(contextAccessor.WorkContext.CurrentCustomer) &&
                        customer?.Id == contextAccessor.WorkContext.CurrentCustomer.Id)
                        context.AddFailure("You can't edit own data from admin panel");

                    //an empty email is for the required rule above to judge: guests have none
                    //an unchanged one still has to be free in a store the customer is moved to
                    var movesToAnotherStore = customerConfig.RegisterCustomersPerStore && customer != null &&
                                              (customer.StoreId ?? "") != (x.StoreId ?? "");
                    if (customer != null && !string.IsNullOrWhiteSpace(x.Email) &&
                        (customer.Email != x.Email.ToLower() || movesToAnotherStore))
                    {
                        if (!CommonHelper.IsValidEmail(x.Email))
                            context.AddFailure(
                                translationService.GetResource("Account.EmailUsernameErrors.NewEmailIsNotValid"));

                        if (x.Email.Length > 100)
                            context.AddFailure(
                                translationService.GetResource("Account.EmailUsernameErrors.EmailTooLong"));

                        var customer2 = await customerService.GetCustomerByEmail(x.Email, await TargetStoreId(x));
                        if (customer2 != null && customer.Id != customer2.Id)
                            context.AddFailure(
                                translationService.GetResource("Account.EmailUsernameErrors.EmailAlreadyExists"));
                    }

                    if (customer != null && !string.IsNullOrWhiteSpace(x.Username) && customerSettings.UsernamesEnabled)
                    {
                        if (x.Username.Length > 100)
                            context.AddFailure("Username is too long");

                        var user2 = await customerService.GetCustomerByUsername(x.Username, await TargetStoreId(x));
                        if (user2 != null && customer.Id != user2.Id)
                            context.AddFailure("The username is already in use");
                    }
                });
            });
        }
    }
}