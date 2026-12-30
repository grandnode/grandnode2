namespace Grand.Infrastructure.Caching.Constants;

public static partial class CacheKey
{
    /// <summary>
    ///     Key pattern to clear cache
    /// </summary>
    public static string PRODUCTS_PATTERN_KEY => "Grand.product.";

    /// <summary>
    ///     Key for caching
    /// </summary>
    /// <remarks>
    ///     {0} : product ID
    /// </remarks>
    public static string PRODUCTS_BY_ID_KEY => "Grand.product.id-{0}";

    /// <summary>
    ///     Key for caching the identifiers of a grouped product's associated products, ordered by display order
    /// </summary>
    /// <remarks>
    ///     {0} : parent grouped product ID
    /// </remarks>
    public static string PRODUCTS_ASSOCIATED_KEY => "Grand.product.associated-{0}";

    /// <summary>
    ///     Key pattern to clear cache
    /// </summary>
    public static string PRODUCTS_ASSOCIATED_PATTERN_KEY => "Grand.product.associated";

    /// <summary>
    ///     Key for caching the total count and the filterable specification option ids of a storefront product listing
    /// </summary>
    /// <remarks>
    ///     {0} : hash of every listing filter - categories, brand, collection, store, customer groups, specifications,
    ///     price, rating, keywords, flags
    /// </remarks>
    public static string PRODUCTS_LISTING_SUMMARY_KEY => "Grand.product.listing-{0}";

    /// <summary>
    ///     Key for caching the ids of the products a search matched, cleared together with the listings
    /// </summary>
    /// <remarks>
    ///     {0} : hash of every search filter - categories, store, customer groups, keywords in lower case, flags
    ///     {1} : language ID
    ///     {2} : sort order
    ///     {3} : page index
    ///     {4} : page size
    /// </remarks>
    public static string PRODUCTS_SEARCH_IDS_KEY => "Grand.product.listing.ids-{0}-{1}-{2}-{3}-{4}";

    /// <summary>
    ///     Key pattern to clear cache
    /// </summary>
    public static string PRODUCTS_LISTING_PATTERN_KEY => "Grand.product.listing";

    /// <summary>
    ///     Key for caching
    /// </summary>
    /// <remarks>
    ///     {0} : customer group IDs
    ///     {1} : store ident
    /// </remarks>
    public static string PRODUCTS_CUSTOMER_GROUP => "Grand.product.cr-{0}-{1}";

    /// <summary>
    ///     Key for caching
    /// </summary>
    public static string PRODUCTS_CUSTOMER_GROUP_PATTERN => "Grand.product.cr";

    /// <summary>
    ///     Key for caching
    /// </summary>
    public static string PRODUCTS_HOMEPAGE_PATTERN => "Grand.product.homepage";

    /// <summary>
    ///     Key for caching
    /// </summary>
    /// <remarks>
    ///     {0} : customer ID
    /// </remarks>
    public static string PRODUCTS_CUSTOMER_TAG => "Grand.product.ct-{0}";

    /// <summary>
    ///     Key for caching
    /// </summary>
    public static string PRODUCTS_CUSTOMER_TAG_PATTERN => "Grand.product.ct";

    /// <summary>
    ///     Key for caching
    /// </summary>
    /// <remarks>
    ///     {0} : customer tag Id?
    /// </remarks>
    public static string CUSTOMERTAGPRODUCTS_ROLE_KEY => "Grand.customertagproducts.tag-{0}";

    /// <summary>
    ///     Key pattern to clear cache
    ///     {0} customer id
    /// </summary>
    public static string PRODUCTS_CUSTOMER_PERSONAL_KEY => "Grand.product.personal-{0}";

    /// <summary>
    ///     Key for caching
    /// </summary>
    public static string PRODUCTS_CUSTOMER_PERSONAL_PATTERN => "Grand.product.personal";

    /// <summary>
    ///     Key for cache
    ///     {0} - customer id
    ///     {1} - product id
    /// </summary>
    public static string CUSTOMER_PRODUCT_PRICE_KEY_ID => "Grand.product.price-{0}-{1}";

    /// <summary>
    ///     Key pattern to clear cache
    /// </summary>
    public static string PRODUCTS_SHOWONHOMEPAGE => "Grand.product.showonhomepage";

    /// <summary>
    ///     Compare products cookie name
    /// </summary>
    public static string PRODUCTS_COMPARE_COOKIE_NAME => "Grand.CompareProduct";

    /// <summary>
    ///     Key for caching
    /// </summary>
    /// <remarks>
    ///     {0} : store ID
    /// </remarks>
    public static string PRODUCTTAG_COUNT_KEY => "Grand.producttag.count";

    /// <summary>
    ///     Key for all tags
    /// </summary>
    public static string PRODUCTTAG_ALL_KEY => "Grand.producttag.all";

    /// <summary>
    ///     Key pattern to clear cache
    /// </summary>
    public static string PRODUCTTAG_PATTERN_KEY => "Grand.producttag.";

    /// <summary>
    ///     Key for caching the recent base price changes of a product
    /// </summary>
    /// <remarks>
    ///     {0} : product ID
    /// </remarks>
    public static string PRODUCTPRICEHISTORY_BY_PRODUCT_KEY => "Grand.productpricehistory.product-{0}";
}