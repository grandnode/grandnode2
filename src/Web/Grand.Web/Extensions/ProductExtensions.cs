using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Media;
using Grand.SharedKernel;
using Grand.Web.Models.Catalog;

namespace Grand.Web.Extensions;

public static class ProductExtensions
{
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