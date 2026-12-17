using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Media;
using Grand.Domain.Permissions;
using Grand.Infrastructure;
using Grand.SharedKernel;
using Grand.Web.Models.Catalog;

namespace Grand.Web.Extensions;

public static class ProductExtensions
{
    /// <summary>
    ///     Whether the current customer may see the product on the storefront: its page, quick view, reservation calendar
    ///     and the public endpoints that take the product's id. Each such endpoint calls this itself, so a new one has to
    ///     as well. A catalog manager may preview a product that is unpublished or outside its availability window.
    ///     Callers answer a product that fails this the way they answer a missing one.
    /// </summary>
    public static async Task<bool> CanViewOnStorefront(this Product product, IContextAccessor contextAccessor,
        IAclService aclService, IPermissionService permissionService, CatalogSettings catalogSettings)
    {
        var customer = contextAccessor.WorkContext.CurrentCustomer;

        //published?
        if (!product.Published && !catalogSettings.AllowViewUnpublishedProductPage &&
            !await permissionService.Authorize(StandardPermission.ManageProducts, customer))
            return false;

        //ACL (access control list) and store access
        if (!aclService.Authorize(product, customer) ||
            !aclService.Authorize(product, contextAccessor.StoreContext.CurrentStore.Id))
            return false;

        //availability dates
        return product.IsAvailable() || product.ProductTypeId == ProductType.Auction ||
               await permissionService.Authorize(StandardPermission.ManageProducts, customer);
    }
    /// <summary>
    ///     The product safety section of a product page: the manufacturer (named after the brand, published
    ///     or not - a brand kept off the storefront still makes the product - unless the brand gives another
    ///     name), the responsible person in the EU and the product's safety information. Null when none of
    ///     them is filled in, so nothing is rendered.
    /// </summary>
    /// <param name="product">Product</param>
    /// <param name="brand">The product's brand, already loaded; null when it has none</param>
    /// <param name="languageId">Language the brand name and the safety information are shown in</param>
    public static ProductDetailsModel.ProductSafetyModel? ToProductSafetyModel(this Product product, Brand? brand,
        string languageId)
    {
        ArgumentNullException.ThrowIfNull(product);

        var safetyInformation = product.GetTranslation(x => x.SafetyInformation, languageId);
        var manufacturer = brand?.Manufacturer;
        var responsiblePerson = brand?.ResponsiblePerson;
        if (!IsFilledIn(manufacturer) && !IsFilledIn(responsiblePerson) &&
            string.IsNullOrWhiteSpace(safetyInformation))
            return null;

        return new ProductDetailsModel.ProductSafetyModel {
            Manufacturer = brand == null
                ? null
                : new ProductDetailsModel.SafetyContactModel {
                    Name = string.IsNullOrWhiteSpace(manufacturer?.Name)
                        ? brand.GetTranslation(x => x.Name, languageId)
                        : manufacturer.Name,
                    PostalAddress = manufacturer?.PostalAddress,
                    ElectronicAddress = manufacturer?.ElectronicAddress
                },
            ResponsiblePerson = IsFilledIn(responsiblePerson)
                ? new ProductDetailsModel.SafetyContactModel {
                    Name = responsiblePerson!.Name,
                    PostalAddress = responsiblePerson.PostalAddress,
                    ElectronicAddress = responsiblePerson.ElectronicAddress
                }
                : null,
            SafetyInformation = safetyInformation
        };
    }

    private static bool IsFilledIn(SafetyContact? contact)
    {
        return contact != null && (!string.IsNullOrWhiteSpace(contact.Name) ||
                                   !string.IsNullOrWhiteSpace(contact.PostalAddress) ||
                                   !string.IsNullOrWhiteSpace(contact.ElectronicAddress));
    }

    /// <summary>
    ///     The schema.org ItemAvailability URL of an availability, for microdata and JSON-LD
    /// </summary>
    public static string? ToSchemaOrgUrl(this ProductAvailability? availability)
    {
        return availability.HasValue ? "https://schema.org/" + availability.Value : null;
    }

    /// <summary>
    ///     The lowest price of the 30 days before a price reduction, taxed and converted as the old price is; null when
    ///     the product has its own price in the currency, as only the history of the base price is kept
    /// </summary>
    /// <param name="product">Product</param>
    /// <param name="lowestBasePrice">The lowest base price, in the primary store currency</param>
    /// <param name="currency">Currency the price is shown in</param>
    /// <param name="includingTax">Whether the price is shown with tax</param>
    /// <param name="customer">Customer</param>
    /// <param name="store">Store</param>
    /// <param name="taxService">Tax service</param>
    /// <param name="currencyService">Currency service</param>
    public static async Task<double?> GetLowestPrice30Days(this Product product, double lowestBasePrice,
        Currency currency, bool includingTax, Customer customer, Domain.Stores.Store store, ITaxService taxService,
        ICurrencyService currencyService)
    {
        if (product.ProductPrices.Any(x => x.CurrencyCode == currency.CurrencyCode))
            return null;

        var (price, _) = await taxService.GetProductPrice(product, lowestBasePrice, includingTax, customer, store);
        return await currencyService.ConvertFromPrimaryStoreCurrency(price, currency);
    }

    /// <summary>
    ///     Get product picture (for shopping cart and order details pages)
    /// </summary>
    /// <param name="product">Product</param>
    /// <param name="attributes">Attributes</param>
    /// <param name="productService">Product service</param>
    /// <param name="pictureService">Picture service</param>
    /// <returns>Picture</returns>
    public static async Task<Picture?> GetProductPicture(this Product product, IList<CustomAttribute> attributes,
        IProductService productService, IPictureService pictureService)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(pictureService);

        Picture? picture = null;

        if (attributes != null && attributes.Any())
        {
            var comb = product.FindProductAttributeCombination(attributes);
            if (comb != null)
                if (!string.IsNullOrEmpty(comb.PictureId))
                {
                    var combPicture = await pictureService.GetPictureById(comb.PictureId);
                    if (combPicture != null) picture = combPicture;
                }

            if (picture == null)
            {
                var attributeValues = product.ParseProductAttributeValues(attributes);
                foreach (var attributeValue in attributeValues)
                {
                    var attributePicture = await pictureService.GetPictureById(attributeValue.PictureId);
                    if (attributePicture == null) continue;
                    picture = attributePicture;
                    break;
                }
            }
        }

        if (picture == null)
        {
            var pp = product.ProductPictures.OrderByDescending(p => p.IsDefault)  
                .ThenBy(p => p.DisplayOrder) 
                .FirstOrDefault();
            if (pp != null)
                picture = await pictureService.GetPictureById(pp.PictureId);
        }

        if (picture != null || product.VisibleIndividually || string.IsNullOrEmpty(product.ParentGroupedProductId))
            return picture;

        var parentProduct = await productService.GetProductById(product.ParentGroupedProductId);
        if (parentProduct == null) return null;
        if (parentProduct.ProductPictures.Any())
            picture = await pictureService.GetPictureById(parentProduct.ProductPictures.FirstOrDefault()!.PictureId);

        return picture;
    }

    /// <summary>
    ///     Resource name of rental product (rental period)
    /// </summary>
    /// <param name="product">Product</param>
    /// <returns>Rental product price with period</returns>
    public static string ResourceReservationProductPeriod(this Product product)
    {
        if (product.ProductTypeId != ProductType.Reservation)
            return string.Empty;

        var result = product.IntervalUnitId switch {
            IntervalUnit.Day => "Products.Price.Reservation.Days",
            IntervalUnit.Hour => "Products.Price.Reservation.Hour",
            IntervalUnit.Minute => "Products.Price.Reservation.Minute",
            _ => throw new GrandException("Not supported reservation period")
        };

        return result;
    }
}