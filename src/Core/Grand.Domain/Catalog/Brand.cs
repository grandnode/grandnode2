using Grand.Domain.Customers;
using Grand.Domain.Discounts;
using Grand.Domain.Audit;
using Grand.Domain.Localization;
using Grand.Domain.Permissions;
using Grand.Domain.Seo;
using Grand.Domain.Stores;

namespace Grand.Domain.Catalog;

/// <summary>
///     Represents a brand
/// </summary>
public class Brand : BaseEntity, ITranslationEntity, ISlugEntity, IGroupLinkEntity, IStoreLinkEntity
{
    private ICollection<string>? _appliedDiscounts;

    /// <summary>
    ///     Gets or sets the name
    /// </summary>
    public string Name { get; set; } = null!;

    /// <summary>
    ///     Gets or sets the description
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    ///     Gets or sets the description
    /// </summary>
    public string? BottomDescription { get; set; }

    /// <summary>
    ///     Gets or sets the postal address of the brand's maker (plain text, one line per address line)
    /// </summary>
    public string? PostalAddress { get; set; }

    /// <summary>
    ///     Gets or sets the electronic address of the brand's maker: an e-mail address or a contact URL
    /// </summary>
    public string? ElectronicAddress { get; set; }

    /// <summary>
    ///     Gets or sets the name of the responsible person in the EU, for a maker established outside the EU
    /// </summary>
    public string? ResponsiblePersonName { get; set; }

    /// <summary>
    ///     Gets or sets the postal address of the responsible person in the EU (plain text)
    /// </summary>
    public string? ResponsiblePersonPostalAddress { get; set; }

    /// <summary>
    ///     Gets or sets the electronic address of the responsible person in the EU: an e-mail address or a contact URL
    /// </summary>
    public string? ResponsiblePersonElectronicAddress { get; set; }

    /// <summary>
    ///     Gets or sets a value of used brand layout identifier
    /// </summary>
    [AuditReference(typeof(BrandLayout))]
    public string? BrandLayoutId { get; set; }

    /// <summary>
    ///     Gets or sets the meta keywords
    /// </summary>
    public string? MetaKeywords { get; set; }

    /// <summary>
    ///     Gets or sets the meta description
    /// </summary>
    public string? MetaDescription { get; set; }

    /// <summary>
    ///     Gets or sets the meta title
    /// </summary>
    public string? MetaTitle { get; set; }

    /// <summary>
    ///     Gets or sets the picture identifier
    /// </summary>
    public string? PictureId { get; set; }

    /// <summary>
    ///     Gets or sets the page size
    /// </summary>
    public int PageSize { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether customers can select the page size
    /// </summary>
    public bool AllowCustomersToSelectPageSize { get; set; }

    /// <summary>
    ///     Gets or sets the available customer selectable page size options
    /// </summary>
    public string? PageSizeOptions { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether to show the collection on home page
    /// </summary>
    public bool ShowOnHomePage { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether to include this collection in the menu
    /// </summary>
    public bool IncludeInMenu { get; set; }

    /// <summary>
    ///     Gets or sets the Icon
    /// </summary>
    public string? Icon { get; set; }

    /// <summary>
    ///     Gets or sets the Default sort
    /// </summary>
    public int DefaultSort { get; set; } = -1;

    /// <summary>
    ///     Gets or sets the ExternalId
    /// </summary>
    public string? ExternalId { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the entity is published
    /// </summary>
    public bool Published { get; set; }

    /// <summary>
    ///     Gets or sets the display order
    /// </summary>
    public int DisplayOrder { get; set; }

    /// <summary>
    ///     Gets or sets the collection of applied discounts
    /// </summary>
    [AuditReference(typeof(Discount))]
    public virtual ICollection<string> AppliedDiscounts {
        get => _appliedDiscounts ??= new List<string>();
        protected set => _appliedDiscounts = value;
    }

    /// <summary>
    ///     Gets or sets a value indicating whether the entity is subject to ACL
    /// </summary>
    public bool LimitedToGroups { get; set; }

    [AuditReference(typeof(CustomerGroup))]
    public IList<string> CustomerGroups { get; set; } = new List<string>();

    /// <summary>
    ///     Gets or sets the sename
    /// </summary>
    public string? SeName { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the entity is limited/restricted to certain stores
    /// </summary>
    public bool LimitedToStores { get; set; }

    [AuditReference(typeof(Store))]
    public IList<string> Stores { get; set; } = new List<string>();

    /// <summary>
    ///     Gets or sets the collection of locales
    /// </summary>
    public IList<TranslationEntity> Locales { get; set; } = new List<TranslationEntity>();
}