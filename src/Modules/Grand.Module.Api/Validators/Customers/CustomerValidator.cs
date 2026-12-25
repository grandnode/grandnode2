using FluentValidation;
using Grand.Module.Api.Extensions;
using Grand.Module.Api.DTOs.Customers;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Customers;
using Grand.Infrastructure;
using Grand.Infrastructure.Validators;

namespace Grand.Module.Api.Validators.Customers;

public class CustomerValidator : BaseGrandValidator<CustomerDto>
{
    public CustomerValidator(
        IEnumerable<IValidatorConsumer<CustomerDto>> validators,
        ITranslationService translationService,
        IContextAccessor contextAccessor, ICountryService countryService,
        ICustomerService customerService, IStoreService storeService, CustomerSettings customerSettings,
        IGroupService groupService)
        : base(validators)
    {
        var languageId = contextAccessor.WorkingLanguageId();

        //with per-store identity the e-mail and the username are unique within the customer's store
        RuleFor(x => x).MustAsync(async (x, _) =>
        {
            var customer = await customerService.GetCustomerByEmail(x.Email, x.StoreId);
            return customer == null || customer.Id == x.Id;
        }).WithMessage(translationService.GetResource("Api.Customers.Customer.Fields.Email.Registered", languageId));

        RuleFor(x => x).MustAsync(async (x, _) =>
        {
            var username = await customerService.GetCustomerByUsername(x.Username, x.StoreId);
            return username == null || username.Id == x.Id || !customerSettings.UsernamesEnabled;
        }).WithMessage(translationService.GetResource("Api.Customers.Customer.Fields.Username.Registered", languageId));

        RuleFor(x => x).MustAsync(async (x, _) =>
        {
            var customer = await customerService.GetCustomerByGuid(x.CustomerGuid);
            return customer == null || customer.Id == x.Id;
        }).WithMessage(translationService.GetResource("Api.Customers.Customer.Fields.Guid.Exists", languageId));

        //only administrators manage administrators: give the role, or change an administrator's account
        RuleFor(x => x).MustAsync(async (x, _) =>
        {
            if (await groupService.IsAdmin(contextAccessor.WorkContext.CurrentCustomer))
                return true;

            var administrators =
                await groupService.GetCustomerGroupBySystemName(SystemCustomerGroupNames.Administrators);
            if (administrators != null && x.Groups != null && x.Groups.Contains(administrators.Id))
                return false;

            var existing = string.IsNullOrEmpty(x.Id) ? null : await customerService.GetCustomerById(x.Id);
            return existing == null || !await groupService.IsAdmin(existing);
        }).WithMessage("Only administrators can assign role 'Administrators' or change an administrator");

        //only administrators manage store-independent back-office accounts, which have no store
        RuleFor(x => x).MustAsync(async (x, _) =>
        {
            if (string.IsNullOrEmpty(x.StoreId))
                return await groupService.IsAdmin(contextAccessor.WorkContext.CurrentCustomer);

            var store = await storeService.GetStoreById(x.StoreId);
            return store != null;
        }).WithMessage(translationService.GetResource("Api.Customers.Customer.Fields.StoreId.NotExists", languageId));


        //form fields
        if (customerSettings.CountryEnabled && customerSettings.CountryRequired)
            RuleFor(x => x.CountryId)
                .NotEqual("")
                .WithMessage(translationService.GetResource("Api.Customers.Customer.Fields.Country.Required", languageId));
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
                    if (country.StateProvinces.FirstOrDefault(stateProvince => stateProvince.Id == y) != null)
                        return true;
                }

                return false;
            }).WithMessage(translationService.GetResource("pi.Customers.Customer.Fields.StateProvince.Required", languageId));
        if (customerSettings.CompanyRequired && customerSettings.CompanyEnabled)
            RuleFor(x => x.Company).NotEmpty()
                .WithMessage(
                    translationService.GetResource("Api.Customers.Customer.Customers.Customers.Fields.Company.Required", languageId));
        if (customerSettings.StreetAddressRequired && customerSettings.StreetAddressEnabled)
            RuleFor(x => x.StreetAddress).NotEmpty().WithMessage(
                translationService.GetResource("Api.Customers.Customer.Customers.Customers.Fields.StreetAddress.Required", languageId));
        if (customerSettings.StreetAddress2Required && customerSettings.StreetAddress2Enabled)
            RuleFor(x => x.StreetAddress2).NotEmpty().WithMessage(
                translationService.GetResource("Api.Customers.Customer.Customers.Customers.Fields.StreetAddress2.Required", languageId));
        if (customerSettings.ZipPostalCodeRequired && customerSettings.ZipPostalCodeEnabled)
            RuleFor(x => x.ZipPostalCode).NotEmpty().WithMessage(
                translationService.GetResource("Api.Customers.Customer.Customers.Customers.Fields.ZipPostalCode.Required", languageId));
        if (customerSettings.CityRequired && customerSettings.CityEnabled)
            RuleFor(x => x.City).NotEmpty()
                .WithMessage(
                    translationService.GetResource("Api.Customers.Customer.Customers.Customers.Fields.City.Required", languageId));
        if (customerSettings.PhoneRequired && customerSettings.PhoneEnabled)
            RuleFor(x => x.Phone).NotEmpty()
                .WithMessage(
                    translationService.GetResource("Api.Customers.Customer.Customers.Customers.Fields.Phone.Required", languageId));
        if (customerSettings.FaxRequired && customerSettings.FaxEnabled)
            RuleFor(x => x.Fax).NotEmpty()
                .WithMessage(
                    translationService.GetResource("Api.Customers.Customer.Customers.Customers.Fields.Fax.Required", languageId));
    }
}