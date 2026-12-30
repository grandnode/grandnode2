using Grand.Business.Core.Extensions;
using Grand.Business.Core.Events.Customers;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Seo;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Common;
using Grand.Domain.Directory;
using Grand.Domain.Discounts;
using Grand.Domain.Vendors;
using Grand.SharedKernel.Extensions;
using Grand.Web.AdminShared.Extensions;
using Grand.Web.AdminShared.Extensions.Mapping;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Common;
using Grand.Web.AdminShared.Models.Vendors;
using Grand.Mediator;
using Microsoft.AspNetCore.Mvc.Rendering;
using Grand.Web.Common.Localization;

namespace Grand.Web.AdminShared.Services;

public class VendorViewModelService(
    IDiscountService discountService,
    IVendorService vendorService,
    ICustomerService customerService,
    IRequestTranslationService translationService,
    IDateTimeService dateTimeService,
    ICountryService countryService,
    IStoreService storeService,
    IPictureService pictureService,
    IMediator mediator,
    VendorSettings vendorSettings,
    ISeNameService seNameService)
    : IVendorViewModelService
{
    public virtual async Task PrepareDiscountModel(VendorModel model, Vendor? vendor, bool excludeProperties)
    {
        ArgumentNullException.ThrowIfNull(model);

        model.AvailableDiscounts = (await discountService
                .GetDiscountsQuery(DiscountType.AssignedToVendors))
            .Select(d => d.ToModel(dateTimeService))
            .ToList();

        if (!excludeProperties && vendor != null) model.SelectedDiscountIds = vendor.AppliedDiscounts.ToArray();
    }

    public virtual async Task PrepareVendorReviewModel(VendorReviewModel model,
        VendorReview vendorReview, bool excludeProperties, bool formatReviewText)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(vendorReview);

        var vendor = await vendorService.GetVendorById(vendorReview.VendorId);
        var customer = await customerService.GetCustomerById(vendorReview.CustomerId);

        model.Id = vendorReview.Id;
        model.VendorId = vendorReview.VendorId;
        model.VendorName = vendor?.Name;
        model.CustomerId = vendorReview.CustomerId;
        model.CustomerInfo = customer != null
            ? !string.IsNullOrEmpty(customer.Email)
                ? customer.Email
                : translationService.GetResource("Admin.Customers.Guest")
            : "";
        model.Rating = vendorReview.Rating;
        model.CreatedOn = dateTimeService.ConvertToUserTime(vendorReview.CreatedOnUtc, DateTimeKind.Utc);
        if (!excludeProperties)
        {
            model.Title = vendorReview.Title;
            model.ReviewText = formatReviewText
                ? FormatText.ConvertText(vendorReview.ReviewText)
                : vendorReview.ReviewText;
            model.IsApproved = vendorReview.IsApproved;
        }
    }

    public virtual async Task PrepareVendorAddressModel(VendorModel model, Vendor? vendor)
    {
        model.Address ??= new AddressModel();

        model.Address.FirstNameEnabled = false;
        model.Address.FirstNameRequired = false;
        model.Address.LastNameEnabled = false;
        model.Address.LastNameRequired = false;
        model.Address.EmailEnabled = false;
        model.Address.EmailRequired = false;
        model.Address.CompanyEnabled = vendorSettings.AddressSettings.CompanyEnabled;
        model.Address.CountryEnabled = vendorSettings.AddressSettings.CountryEnabled;
        model.Address.StateProvinceEnabled = vendorSettings.AddressSettings.StateProvinceEnabled;
        model.Address.CityEnabled = vendorSettings.AddressSettings.CityEnabled;
        model.Address.CityRequired = vendorSettings.AddressSettings.CityRequired;
        model.Address.StreetAddressEnabled = vendorSettings.AddressSettings.StreetAddressEnabled;
        model.Address.StreetAddressRequired = vendorSettings.AddressSettings.StreetAddressRequired;
        model.Address.StreetAddress2Enabled = vendorSettings.AddressSettings.StreetAddress2Enabled;
        model.Address.ZipPostalCodeEnabled = vendorSettings.AddressSettings.ZipPostalCodeEnabled;
        model.Address.ZipPostalCodeRequired = vendorSettings.AddressSettings.ZipPostalCodeRequired;
        model.Address.PhoneEnabled = vendorSettings.AddressSettings.PhoneEnabled;
        model.Address.PhoneRequired = vendorSettings.AddressSettings.PhoneRequired;
        model.Address.FaxEnabled = vendorSettings.AddressSettings.FaxEnabled;
        model.Address.FaxRequired = vendorSettings.AddressSettings.FaxRequired;
        model.Address.NoteEnabled = vendorSettings.AddressSettings.NoteEnabled;
        model.Address.AddressTypeEnabled = false;

        //address
        model.Address.AvailableCountries.Add(new SelectListItem
            { Text = translationService.GetResource("Admin.Address.SelectCountry"), Value = "" });
        foreach (var c in await countryService.GetAllCountries(showHidden: true))
            model.Address.AvailableCountries.Add(new SelectListItem
                { Text = c.Name, Value = c.Id, Selected = vendor != null && c.Id == vendor.Address.CountryId });

        var states = !string.IsNullOrEmpty(model.Address.CountryId)
            ? (await countryService.GetCountryById(model.Address.CountryId))?.StateProvinces
            : new List<StateProvince>();
        if (states?.Count > 0)
            foreach (var s in states)
                model.Address.AvailableStates.Add(new SelectListItem {
                    Text = s.Name, Value = s.Id, Selected = vendor != null && s.Id == vendor.Address.StateProvinceId
                });
    }

    public virtual async Task PrepareStore(VendorModel model)
    {
        model.AvailableStores.Add(new SelectListItem {
            Text = "[None]",
            Value = ""
        });

        foreach (var s in await storeService.GetAllStores())
            model.AvailableStores.Add(new SelectListItem {
                Text = s.Shortcut,
                Value = s.Id
            });
    }

    public virtual async Task<VendorModel> PrepareVendorModel()
    {
        var model = new VendorModel();
        //discounts
        await PrepareDiscountModel(model, null, true);
        //default values
        model.PageSize = 6;
        model.Active = true;
        model.AllowCustomersToSelectPageSize = true;
        model.PageSizeOptions = vendorSettings.DefaultVendorPageSizeOptions;

        //default value
        model.Active = true;

        //stores
        await PrepareStore(model);

        //prepare address model
        await PrepareVendorAddressModel(model, null);
        return model;
    }

    public virtual async Task<IList<VendorModel.AssociatedCustomerInfo>> AssociatedCustomers(string vendorId)
    {
        return (await customerService
                .GetAllCustomers(vendorId: vendorId))
            .Select(c => new VendorModel.AssociatedCustomerInfo {
                Id = c.Id,
                Email = c.Email
            })
            .ToList();
    }

    public virtual async Task<Vendor> InsertVendorModel(VendorModel model)
    {
        var vendor = model.ToEntity();
        //a picture is uploaded once the record is saved, so a new record never points at an existing one
        vendor.PictureId = "";
        vendor.Address = model.Address.ToEntity();
        //discounts
        var allDiscounts = await discountService.GetDiscountsQuery(DiscountType.AssignedToVendors);
        foreach (var discount in allDiscounts)
            if (model.SelectedDiscountIds != null && model.SelectedDiscountIds.Contains(discount.Id))
                vendor.AppliedDiscounts.Add(discount.Id);
        
        vendor.Locales = await seNameService.TranslationSeNameProperties(model.Locales, vendor, x => x.Name);
        vendor.SeName = await seNameService.ValidateSeName(vendor, model.SeName, vendor.Name, true);
        
        await vendorService.InsertVendor(vendor);
        await seNameService.SaveSeName(vendor);

        return vendor;
    }

    public virtual async Task<Vendor> UpdateVendorModel(Vendor vendor, VendorModel model)
    {
        var prevPictureId = vendor.PictureId;
        vendor = model.ToEntity(vendor);
        vendor.PictureId = await pictureService.AcceptPictureId(vendor.PictureId, prevPictureId, Reference.Vendor, vendor.Id);
        vendor.Locales = await seNameService.TranslationSeNameProperties(model.Locales, vendor, x => x.Name);
        vendor.SeName = await seNameService.ValidateSeName(vendor, model.SeName, vendor.Name, true);
        vendor.Address = model.Address.ToEntity(vendor.Address);

        //discounts
        var allDiscounts = await discountService.GetDiscountsQuery(DiscountType.AssignedToVendors);
        foreach (var discount in allDiscounts)
            if (model.SelectedDiscountIds != null && model.SelectedDiscountIds.Contains(discount.Id))
            {
                //new discount
                if (vendor.AppliedDiscounts.Count(d => d == discount.Id) == 0)
                    vendor.AppliedDiscounts.Add(discount.Id);
            }
            else
            {
                //remove discount
                if (vendor.AppliedDiscounts.Count(d => d == discount.Id) > 0)
                    vendor.AppliedDiscounts.Remove(discount.Id);
            }

        await vendorService.UpdateVendor(vendor);
        //search engine name                
        await seNameService.SaveSeName(vendor);
        
        //delete an old picture (if deleted or updated)
        await pictureService.DeleteReplacedPicture(prevPictureId, vendor.PictureId, Reference.Vendor, vendor.Id);

        //update picture seo file name
        await pictureService.UpdatePictureSeoName(vendor.PictureId, Reference.Vendor, vendor.Id, vendor.Name);
        return vendor;
    }

    public virtual async Task DeleteVendor(Vendor vendor)
    {
        //clear associated customer references
        var associatedCustomers = await customerService.GetAllCustomers(vendorId: vendor.Id);
        foreach (var customer in associatedCustomers)
        {
            customer.VendorId = "";
            await customerService.UpdateCustomer(customer);
        }

        await vendorService.DeleteVendor(vendor);
    }

    public virtual IList<VendorModel.VendorNote> PrepareVendorNote(Vendor vendor)
    {
        var vendorNoteModels = new List<VendorModel.VendorNote>();
        foreach (var vendorNote in vendor.VendorNotes
                     .OrderByDescending(vn => vn.CreatedOnUtc))
            vendorNoteModels.Add(new VendorModel.VendorNote {
                Id = vendorNote.Id,
                VendorId = vendor.Id,
                Note = vendorNote.Note,
                CreatedOn = dateTimeService.ConvertToUserTime(vendorNote.CreatedOnUtc, DateTimeKind.Utc)
            });
        return vendorNoteModels;
    }

    public virtual async Task<bool> InsertVendorNote(string vendorId, string message)
    {
        var vendor = await vendorService.GetVendorById(vendorId);
        if (vendor == null)
            return false;

        var vendorNote = new VendorNote {
            Note = message,
            CreatedOnUtc = DateTime.UtcNow
        };
        vendor.VendorNotes.Add(vendorNote);
        await vendorService.UpdateVendor(vendor);

        return true;
    }

    public virtual async Task DeleteVendorNote(string id, string vendorId)
    {
        var vendor = await vendorService.GetVendorById(vendorId);
        if (vendor == null)
            throw new ArgumentException("No vendor found with the specified id");

        var vendorNote = vendor.VendorNotes.FirstOrDefault(vn => vn.Id == id);
        if (vendorNote == null)
            throw new ArgumentException("No vendor note found with the specified id");
        await vendorService.DeleteVendorNote(vendorNote, vendorId);
    }

    public virtual async Task<(IEnumerable<VendorReviewModel> vendorReviewModels, int totalCount)>
        PrepareVendorReviewModel(VendorReviewListModel model, int pageIndex, int pageSize)
    {
        DateTime? createdOnFromValue = model.CreatedOnFrom == null
            ? null
            : dateTimeService.ConvertToUtcTime(model.CreatedOnFrom.Value, dateTimeService.CurrentTimeZone);

        DateTime? createdToFromValue = model.CreatedOnTo == null
            ? null
            : dateTimeService.ConvertToUtcTime(model.CreatedOnTo.Value, dateTimeService.CurrentTimeZone).AddDays(1);

        var vendorReviews = await vendorService.GetAllVendorReviews("", null,
            createdOnFromValue, createdToFromValue, model.SearchText, model.SearchVendorId, pageIndex - 1, pageSize);
        var items = new List<VendorReviewModel>();
        foreach (var x in vendorReviews)
        {
            var m = new VendorReviewModel();
            await PrepareVendorReviewModel(m, x, false, true);
            items.Add(m);
        }

        return (items, vendorReviews.TotalCount);
    }

    public virtual async Task<VendorReview> UpdateVendorReviewModel(VendorReview vendorReview, VendorReviewModel model)
    {
        //the validator requires both
        ArgumentException.ThrowIfNullOrEmpty(model.Title);
        ArgumentException.ThrowIfNullOrEmpty(model.ReviewText);

        vendorReview.Title = model.Title;
        vendorReview.ReviewText = model.ReviewText;
        vendorReview.IsApproved = model.IsApproved;

        await vendorService.UpdateVendorReview(vendorReview);

        var vendor = await vendorService.GetVendorById(vendorReview.VendorId);
        //update vendor totals
        if (vendor != null) await vendorService.UpdateVendorReviewTotals(vendor);
        return vendorReview;
    }

    public virtual async Task DeleteVendorReview(VendorReview vendorReview)
    {
        await vendorService.DeleteVendorReview(vendorReview);
        var vendor = await vendorService.GetVendorById(vendorReview.VendorId);
        //update vendor totals
        if (vendor != null) await vendorService.UpdateVendorReviewTotals(vendor);
    }

    public virtual async Task ApproveVendorReviews(IEnumerable<string> selectedIds, IAdminDataScope<VendorReview> scope)
    {
        foreach (var id in selectedIds)
        {
            var idReview = id.Split(':').First();
            var vendorReview = await vendorService.GetVendorReviewById(idReview);
            if (vendorReview == null || !await scope.HasAccess(vendorReview)) continue;

            var vendor = await vendorService.GetVendorById(vendorReview.VendorId);
            var previousIsApproved = vendorReview.IsApproved;
            vendorReview.IsApproved = true;
            await vendorService.UpdateVendorReview(vendorReview);
            if (vendor != null) await vendorService.UpdateVendorReviewTotals(vendor);

            //raise event (only if it wasn't approved before)
            if (!previousIsApproved)
                await mediator.Publish(new VendorReviewApprovedEvent(vendorReview));
        }
    }

    public virtual async Task DisapproveVendorReviews(IEnumerable<string> selectedIds, IAdminDataScope<VendorReview> scope)
    {
        foreach (var id in selectedIds)
        {
            var idReview = id.Split(':').First();
            var vendorReview = await vendorService.GetVendorReviewById(idReview);
            if (vendorReview == null || !await scope.HasAccess(vendorReview)) continue;

            var vendor = await vendorService.GetVendorById(vendorReview.VendorId);
            vendorReview.IsApproved = false;
            await vendorService.UpdateVendorReview(vendorReview);
            if (vendor != null) await vendorService.UpdateVendorReviewTotals(vendor);
        }
    }
}