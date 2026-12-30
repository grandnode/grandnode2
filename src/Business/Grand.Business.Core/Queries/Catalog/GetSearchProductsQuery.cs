using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Mediator;

namespace Grand.Business.Core.Queries.Catalog;

public class GetSearchProductsQuery : IRequest<(IPagedList<Product> products, IList<string>
    filterableSpecificationAttributeOptionIds)>
{
    public required Customer? Customer { get; set; }

    /// <summary>
    ///     Customer groups the ACL filter uses instead of the groups of <see cref="Customer" />;
    ///     lets callers without a customer (e.g. scheduled tasks) search as a given audience
    /// </summary>
    public IList<string>? CustomerGroupIds { get; set; }

    public bool LoadFilterableSpecificationAttributeOptionIds { get; set; } = false;
    public int PageIndex { get; set; } = 0;
    public int PageSize { get; set; } = int.MaxValue;
    public IList<string>? CategoryIds { get; set; }
    public string BrandId { get; set; } = "";
    public string CollectionId { get; set; } = "";
    public string StoreId { get; set; } = "";
    public string VendorId { get; set; } = "";
    public string WarehouseId { get; set; } = "";
    public ProductType? ProductType { get; set; }
    public bool VisibleIndividuallyOnly { get; set; }
    public bool MarkedAsNewOnly { get; set; }
    public bool? ShowOnHomePage { get; set; }
    public bool? FeaturedProducts { get; set; }
    public double? PriceMin { get; set; }
    public double? PriceMax { get; set; }
    public double? Rating { get; set; }
    public string ProductTag { get; set; } = "";
    public string? Keywords { get; set; }
    public bool SearchDescriptions { get; set; }
    public bool SearchSku { get; set; } = true;
    public bool SearchProductTags { get; set; }
    public string LanguageId { get; set; } = "";
    public IList<string>? FilteredSpecs { get; set; }
    public IList<string>? SpecificationOptions { get; set; }
    public ProductSortingEnum OrderBy { get; set; } = ProductSortingEnum.Position;
    public bool ShowHidden { get; set; }
    public bool? OverridePublished { get; set; }

    /// <summary>
    ///     Reads the total and the filterable specification option ids from a short-lived cache shared by every
    ///     request with the same filters, so they may lag behind writes for a few minutes. For storefront listing pages;
    ///     ignored with <see cref="ShowHidden" />
    /// </summary>
    public bool CacheListingSummary { get; set; }

    /// <summary>
    ///     Reads the page without counting the matches, for callers that never use the total, such as the search
    ///     autocomplete. <see cref="IPagedList{T}.TotalCount" /> then covers only the pages up to this one
    /// </summary>
    public bool SkipTotalCount { get; set; }

    /// <summary>
    ///     Remembers for a short time which products matched, so that the same search does not look through every
    ///     product again; implies <see cref="SkipTotalCount" /> and is ignored with <see cref="ShowHidden" />. Only
    ///     the ids are kept: each request reads the products again, with its own visibility filters applied
    /// </summary>
    public bool CacheProductIds { get; set; }
}