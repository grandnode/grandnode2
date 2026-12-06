using Grand.Business.Catalog.Services.Inventory;
using Grand.Business.Core.Events.Catalog;
using Grand.Business.Core.Interfaces.Catalog.Inventory;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Queries.Catalog;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;
using System.Linq.Expressions;

namespace Grand.Business.Catalog.Services.Products;

/// <summary>
///     Product service
/// </summary>
public class ProductService : IProductService
{
    #region Ctor

    /// <summary>
    ///     Ctor
    /// </summary>
    public ProductService(ICacheBase cacheBase,
        IRepository<Product> productRepository,
        IMediator mediator,
        IAclService aclService,
        IResourceLock resourceLock,
        StockLedger stockLedger,
        IProductUnitService productUnitService,
        IProductPriceHistoryService productPriceHistoryService
    )
    {
        _productUnitService = productUnitService;
        _productPriceHistoryService = productPriceHistoryService;
        _cacheBase = cacheBase;
        _productRepository = productRepository;
        _mediator = mediator;
        _aclService = aclService;
        _resourceLock = resourceLock;
        _stockLedger = stockLedger;
    }

    #endregion

    #region Fields

    private const int MaxProductIdsPerQuery = 500;

    private readonly IRepository<Product> _productRepository;
    private readonly ICacheBase _cacheBase;
    private readonly IAclService _aclService;
    private readonly IMediator _mediator;
    private readonly IResourceLock _resourceLock;
    private readonly StockLedger _stockLedger;
    private readonly IProductUnitService _productUnitService;
    private readonly IProductPriceHistoryService _productPriceHistoryService;

    #endregion

    #region Methods

    #region Products

    /// <summary>
    ///     Gets all products displayed on the home page
    /// </summary>
    /// <returns>Products</returns>
    public virtual async Task<IList<string>> GetAllProductsDisplayedOnHomePage()
    {
        var query = _productRepository.Table.Where(x => x.Published && x.ShowOnHomePage && x.VisibleIndividually)
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name).Select(x => x.Id);

        return await _productRepository.ToListAsync(query);
    }

    /// <summary>
    ///     Gets all products displayed on the best seller
    /// </summary>
    /// <returns>Products</returns>
    public virtual async Task<IList<string>> GetAllProductsDisplayedOnBestSeller()
    {
        var query = _productRepository.Table.Where(x => x.Published && x.BestSeller && x.VisibleIndividually)
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name)
            .Select(x => x.Id);

        var products = await _productRepository.ToListAsync(query);

        return products;
    }

    /// <summary>
    ///     Gets product
    /// </summary>
    /// <param name="productId">Product identifier</param>
    /// <param name="fromDb">get data from db (not from cache)</param>
    /// <returns>Product</returns>
    public virtual async Task<Product?> GetProductById(string? productId, bool fromDb = false)
    {
        if (string.IsNullOrEmpty(productId))
            return null;

        if (fromDb)
            return await _productRepository.GetByIdAsync(productId);

        var key = string.Format(CacheKey.PRODUCTS_BY_ID_KEY, productId);
        return await _cacheBase.GetAsync(key, () => _productRepository.GetByIdAsync(productId));
    }

    /// <summary>
    ///     Gets product for order
    /// </summary>
    /// <param name="productId">Product identifier</param>
    /// <returns>Product</returns>
    public virtual async Task<Product?> GetProductByIdIncludeArch(string? productId)
    {
        if (string.IsNullOrEmpty(productId))
            return null;
        var product = await GetProductById(productId) ??
                      await _mediator.Send(new GetProductArchByIdQuery { Id = productId });
        return product;
    }

    /// <summary>
    ///     Get products by identifiers
    /// </summary>
    /// <param name="productIds">Product identifiers</param>
    /// <param name="access">Whose view of the products to return, and the store whose limitations apply</param>
    /// <returns>Products</returns>
    public virtual async Task<IList<Product>> GetProductsByIds(string[] productIds, CatalogAccess access)
    {
        ArgumentNullException.ThrowIfNull(access);

        if (productIds == null || productIds.Length == 0)
            return new List<Product>();

        //cached products are taken as they are; only the misses are read from the database, with one
        //query per batch, so a cold cache costs one round trip instead of one per identifier
        var resolved = new Dictionary<string, Product?>();
        var missing = new List<string>();
        foreach (var id in productIds)
        {
            if (string.IsNullOrEmpty(id) || resolved.ContainsKey(id))
                continue;

            if (_cacheBase.TryGet(string.Format(CacheKey.PRODUCTS_BY_ID_KEY, id), out Product? cached))
                resolved[id] = cached;
            else
            {
                resolved[id] = null;
                missing.Add(id);
            }
        }

        foreach (var batch in missing.Chunk(MaxProductIdsPerQuery))
        {
            var query = _productRepository.Table.Where(x => batch.Contains(x.Id));
            var loaded = (await _productRepository.ToListAsync(query)).ToDictionary(x => x.Id);
            //an entry stored meanwhile by another request wins over the copy just read
            foreach (var id in batch)
                resolved[id] = await _cacheBase.GetAsync(string.Format(CacheKey.PRODUCTS_BY_ID_KEY, id),
                    () => Task.FromResult(loaded.GetValueOrDefault(id)));
        }

        var products = new List<Product>();
        foreach (var id in productIds)
        {
            if (string.IsNullOrEmpty(id))
                continue;

            var product = resolved[id];
            if (product != null &&
                (access.ShowHidden || (_aclService.Authorize(product, access.Customer) && product.IsAvailable())) &&
                _aclService.Authorize(product, access.StoreId))
                products.Add(product);
        }

        return products;
    }

    /// <summary>
    ///     Gets products by discount
    /// </summary>
    /// <param name="discountId">Product identifiers</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <returns>Products</returns>
    public virtual async Task<IPagedList<Product>> GetProductsByDiscount(string discountId, int pageIndex = 0,
        int pageSize = int.MaxValue)
    {
        var query = from c in _productRepository.Table
                    where c.AppliedDiscounts.Any(x => x == discountId)
                    select c;

        return await _productRepository.PagedAsync(query, pageIndex, pageSize);
    }


    /// <summary>
    ///     Inserts a product
    /// </summary>
    /// <param name="product">Product</param>
    public virtual async Task InsertProduct(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);

        //insert
        await _productRepository.InsertAsync(product);

        //event notification
        await _mediator.EntityInserted(product);
    }

    /// <summary>
    ///     Updates the product
    /// </summary>
    /// <param name="product">Product</param>
    public virtual async Task UpdateProduct(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);

        var oldProduct = await _productRepository.GetByIdAsync(product.Id) ??
                         throw new ArgumentException("The product to update does not exist", nameof(product));
        //the batches and serial numbers assigned stay where they are: nothing else may break them
        if (await _productUnitService.TrackingChangeRefused(oldProduct, product) is { } refused)
            throw new InvalidOperationException(refused);
        //update
        var update = UpdateBuilder<Product>.Create()
            .Set(x => x.AdditionalShippingCharge, product.AdditionalShippingCharge)
            .Set(x => x.AppliedDiscounts, product.AppliedDiscounts)
            .Set(x => x.AdminComment, product.AdminComment)
            .Set(x => x.AllowOutOfStockSubscriptions, product.AllowOutOfStockSubscriptions)
            .Set(x => x.AllowCustomerReviews, product.AllowCustomerReviews)
            .Set(x => x.AllowedQuantities, product.AllowedQuantities)
            .Set(x => x.ApprovedRatingSum, product.ApprovedRatingSum)
            .Set(x => x.ApprovedTotalReviews, product.ApprovedTotalReviews)
            .Set(x => x.AutoAddRequiredProducts, product.AutoAddRequiredProducts)
            .Set(x => x.AvailableEndDateTimeUtc, product.AvailableEndDateTimeUtc)
            .Set(x => x.AvailableForPreOrder, product.AvailableForPreOrder)
            .Set(x => x.AvailableStartDateTimeUtc, product.AvailableStartDateTimeUtc)
            .Set(x => x.BackorderModeId, product.BackorderModeId)
            .Set(x => x.BasepriceAmount, product.BasepriceAmount)
            .Set(x => x.BasepriceBaseAmount, product.BasepriceBaseAmount)
            .Set(x => x.BasepriceBaseUnitId, product.BasepriceBaseUnitId)
            .Set(x => x.BasepriceEnabled, product.BasepriceEnabled)
            .Set(x => x.BasepriceUnitId, product.BasepriceUnitId)
            .Set(x => x.CallForPrice, product.CallForPrice)
            .Set(x => x.CatalogPrice, product.CatalogPrice)
            .Set(x => x.EnteredPrice, product.EnteredPrice)
            .Set(x => x.CustomerGroups, product.CustomerGroups)
            .Set(x => x.DeliveryDateId, product.DeliveryDateId)
            .Set(x => x.DisableBuyButton, product.DisableBuyButton)
            .Set(x => x.DisableWishlistButton, product.DisableWishlistButton)
            .Set(x => x.DisplayOrder, product.DisplayOrder)
            .Set(x => x.DisplayOrderCategory, product.DisplayOrderCategory)
            .Set(x => x.DisplayOrderBrand, product.DisplayOrderBrand)
            .Set(x => x.DisplayOrderCollection, product.DisplayOrderCollection)
            .Set(x => x.StockAvailability, product.StockAvailability)
            .Set(x => x.DisplayStockQuantity, product.DisplayStockQuantity)
            .Set(x => x.DownloadActivationTypeId, product.DownloadActivationTypeId)
            .Set(x => x.DownloadExpirationDays, product.DownloadExpirationDays)
            .Set(x => x.DownloadId, product.DownloadId)
            .Set(x => x.Flag, product.Flag)
            .Set(x => x.FullDescription, product.FullDescription)
            .Set(x => x.GiftVoucherTypeId, product.GiftVoucherTypeId)
            .Set(x => x.Gtin, product.Gtin)
            .Set(x => x.HasSampleDownload, product.HasSampleDownload)
            .Set(x => x.HasUserAgreement, product.HasUserAgreement)
            .Set(x => x.Height, product.Height)
            .Set(x => x.IncBothDate, product.IncBothDate)
            .Set(x => x.IsDownload, product.IsDownload)
            .Set(x => x.IsFreeShipping, product.IsFreeShipping)
            .Set(x => x.IsGiftVoucher, product.IsGiftVoucher)
            .Set(x => x.IsRecurring, product.IsRecurring)
            .Set(x => x.IsShipEnabled, product.IsShipEnabled)
            .Set(x => x.IsTaxExempt, product.IsTaxExempt)
            .Set(x => x.IsTele, product.IsTele)
            .Set(x => x.Length, product.Length)
            .Set(x => x.LimitedToStores, product.LimitedToStores)
            .Set(x => x.Locales, product.Locales)
            .Set(x => x.LowStockActivityId, product.LowStockActivityId)
            .Set(x => x.ManageInventoryMethodId, product.ManageInventoryMethodId)
            .Set(x => x.Mpn, product.Mpn)
            .Set(x => x.MarkAsNew, product.MarkAsNew)
            .Set(x => x.MarkAsNewStartDateTimeUtc, product.MarkAsNewStartDateTimeUtc)
            .Set(x => x.MarkAsNewEndDateTimeUtc, product.MarkAsNewEndDateTimeUtc)
            .Set(x => x.MaxEnteredPrice, product.MaxEnteredPrice)
            .Set(x => x.MaxNumberOfDownloads, product.MaxNumberOfDownloads)
            .Set(x => x.MetaDescription, product.MetaDescription)
            .Set(x => x.MetaKeywords, product.MetaKeywords)
            .Set(x => x.MetaTitle, product.MetaTitle)
            .Set(x => x.MinEnteredPrice, product.MinEnteredPrice)
            .Set(x => x.MinStockQuantity, product.MinStockQuantity)
            //stock changes only through the stock ledger: the stored stock decides, never the passed product's
            .Set(x => x.LowStock,
                (product.MinStockQuantity > 0 &&
                 product.MinStockQuantity >= oldProduct.StockQuantity - oldProduct.ReservedQuantity) ||
                oldProduct.StockQuantity - oldProduct.ReservedQuantity <= 0)
            .Set(x => x.Name, product.Name)
            .Set(x => x.NotApprovedRatingSum, product.NotApprovedRatingSum)
            .Set(x => x.NotApprovedTotalReviews, product.NotApprovedTotalReviews)
            .Set(x => x.NotifyAdminForQuantityBelow, product.NotifyAdminForQuantityBelow)
            .Set(x => x.NotReturnable, product.NotReturnable)
            .Set(x => x.OnSale, product.OnSale)
            .Set(x => x.OldPrice, product.OldPrice)
            .Set(x => x.OrderMaximumQuantity, product.OrderMaximumQuantity)
            .Set(x => x.OrderMinimumQuantity, product.OrderMinimumQuantity)
            .Set(x => x.OverGiftAmount, product.OverGiftAmount)
            .Set(x => x.ParentGroupedProductId, product.ParentGroupedProductId)
            .Set(x => x.PreOrderDateTimeUtc, product.PreOrderDateTimeUtc)
            .Set(x => x.Price, product.Price)
            .Set(x => x.ProductCost, product.ProductCost)
            .Set(x => x.ProductLayoutId, product.ProductLayoutId)
            .Set(x => x.ProductTypeId, product.ProductTypeId)
            .Set(x => x.Published, product.Published)
            .Set(x => x.RecurringCycleLength, product.RecurringCycleLength)
            .Set(x => x.RecurringCyclePeriodId, product.RecurringCyclePeriodId)
            .Set(x => x.RecurringTotalCycles, product.RecurringTotalCycles)
            .Set(x => x.RequiredProductIds, product.RequiredProductIds)
            .Set(x => x.RequireOtherProducts, product.RequireOtherProducts)
            .Set(x => x.ReservationHorizonDays, product.ReservationHorizonDays)
            .Set(x => x.ReservationLeadTimeHours, product.ReservationLeadTimeHours)
            .Set(x => x.ReservationMaximumDays, product.ReservationMaximumDays)
            .Set(x => x.ReservationMinimumDays, product.ReservationMinimumDays)
            .Set(x => x.SampleDownloadId, product.SampleDownloadId)
            .Set(x => x.SeName, product.SeName)
            .Set(x => x.ShipSeparately, product.ShipSeparately)
            .Set(x => x.ShortDescription, product.ShortDescription)
            .Set(x => x.ShowOnHomePage, product.ShowOnHomePage)
            .Set(x => x.BestSeller, product.BestSeller)
            .Set(x => x.Sku, product.Sku)
            .Set(x => x.StartPrice, product.StartPrice)
            .Set(x => x.Stores, product.Stores)
            .Set(x => x.LimitedToGroups, product.LimitedToGroups)
            .Set(x => x.TaxCategoryId, product.TaxCategoryId)
            .Set(x => x.UnitId, product.UnitId)
            .Set(x => x.UnlimitedDownloads, product.UnlimitedDownloads)
            .Set(x => x.UseMultipleWarehouses, product.UseMultipleWarehouses)
            .Set(x => x.UserAgreementText, product.UserAgreementText)
            .Set(x => x.BrandId, product.BrandId)
            .Set(x => x.VendorId, product.VendorId)
            .Set(x => x.VisibleIndividually, product.VisibleIndividually)
            .Set(x => x.WarehouseId, product.WarehouseId)
            .Set(x => x.Weight, product.Weight)
            .Set(x => x.Width, product.Width)
            .Set(x => x.UserFields, product.UserFields)
            .Set(x => x.InventoryTrackingModeId, product.InventoryTrackingModeId)
            .Set(x => x.WarrantyMonths, product.WarrantyMonths)
            .Set(x => x.ExpiryWarningDays, product.ExpiryWarningDays)
            .Set(x => x.Ticks, DateTime.UtcNow.Ticks);

        //a product that tracks no stock keeps its counters as plain values, written with the product; one that
        //tracked them gets them only once its buckets are closed with the stock the ledger holds
        var plainCounters = !TracksStock(product.ManageInventoryMethodId);
        if (plainCounters && !TracksStock(oldProduct.ManageInventoryMethodId))
            update.Set(x => x.StockQuantity, product.StockQuantity)
                .Set(x => x.ReservedQuantity, product.ReservedQuantity);

        await _productRepository.UpdateOneAsync(x => x.Id == product.Id, update);

        //the stored price is the one that applied until now
        if (!oldProduct.Price.Equals(product.Price))
            await _productPriceHistoryService.InsertPriceChange(product.Id, oldProduct.Price, product.Price);

        //another inventory method, warehouse mode or warehouse puts the stock in other buckets: their history starts
        //again
        var reopened = oldProduct.ManageInventoryMethodId != product.ManageInventoryMethodId ||
                       oldProduct.UseMultipleWarehouses != product.UseMultipleWarehouses ||
                       (!product.UseMultipleWarehouses &&
                        (oldProduct.WarehouseId ?? "") != (product.WarehouseId ?? ""));
        //tracking switched on: the stock each bucket holds becomes stock without units
        var trackingStarted = !InventoryTracking.Tracked(oldProduct) && InventoryTracking.Tracked(product);
        if (reopened || trackingStarted)
            await using (await _resourceLock.Acquire([ProductStockLock.Key(product.Id)]))
            {
                if (reopened && await _productRepository.GetByIdAsync(product.Id) is { } storedProduct)
                    await _stockLedger.Reopen(storedProduct, oldProduct.ManageInventoryMethodId,
                        oldProduct.UseMultipleWarehouses, oldProduct.WarehouseId, "");

                if (reopened && plainCounters && TracksStock(oldProduct.ManageInventoryMethodId))
                    await _productRepository.UpdateOneAsync(x => x.Id == product.Id, UpdateBuilder<Product>.Create()
                        .Set(x => x.StockQuantity, product.StockQuantity)
                        .Set(x => x.ReservedQuantity, product.ReservedQuantity));

                if (trackingStarted && await _productRepository.GetByIdAsync(product.Id) is { } trackedProduct)
                    await _stockLedger.StartTracking(trackedProduct, "");
            }

        if (!oldProduct.AdditionalShippingCharge.Equals(product.AdditionalShippingCharge) ||
            oldProduct.IsFreeShipping != product.IsFreeShipping ||
            oldProduct.IsGiftVoucher != product.IsGiftVoucher ||
            oldProduct.IsShipEnabled != product.IsShipEnabled ||
            oldProduct.IsTaxExempt != product.IsTaxExempt ||
            oldProduct.IsRecurring != product.IsRecurring
           )
            await _mediator.Publish(new UpdateProductOnCartEvent(product));

        switch (oldProduct.Published)
        {
            //raise event 
            case false when product.Published:
                await _mediator.Publish(new ProductPublishEvent(product));
                break;
            case true when !product.Published:
                await _mediator.Publish(new ProductUnPublishEvent(product));
                break;
        }

        await _mediator.Publish(new ProductChangedEvent(product.Id, listsChanged: true));

        //event notification
        await _mediator.EntityUpdated(product);
    }

    private static bool TracksStock(ManageInventoryMethod method)
    {
        return method is ManageInventoryMethod.ManageStock or ManageInventoryMethod.ManageStockByAttributes;
    }

    public virtual async Task UpdateProductField<T>(Product product,
        Expression<Func<Product, T>> expression, T value)
    {
        ArgumentNullException.ThrowIfNull(product);

        //a change of the base price is recorded against the stored one: the passed product may already carry the new
        var previousPrice = expression.Body is MemberExpression
                            {
                                Member.Name: nameof(Product.Price), Expression: ParameterExpression
                            } && value is double
            ? (await _productRepository.GetByIdAsync(product.Id))?.Price
            : null;

        //update field
        await _productRepository.UpdateField(product.Id, expression, value);

        if (previousPrice.HasValue && value is double price)
            await _productPriceHistoryService.InsertPriceChange(product.Id, previousPrice.Value, price);

        await _mediator.Publish(new ProductChangedEvent(product.Id, listsChanged: true));

        //event notification
        await _mediator.EntityUpdated(product);
    }

    /// <summary>
    ///     Increases the value of a number field  - this method do not clear cache related with product
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="product"></param>
    /// <param name="expression"></param>
    /// <param name="value"></param>
    /// <returns></returns>
    /// <exception cref="ArgumentNullException"></exception>
    public virtual async Task IncrementProductField<T>(Product product,
        Expression<Func<Product, T>> expression, T value)
    {
        ArgumentNullException.ThrowIfNull(product);

        //inc field
        await _productRepository.IncField(product.Id, expression, value);
    }

    /// <summary>
    ///     Delete a product
    /// </summary>
    /// <param name="product">Product</param>
    public virtual async Task DeleteProduct(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);

        //deleted product
        await _productRepository.DeleteAsync(product);

        //event notification
        await _mediator.EntityDeleted(product);
    }

    public virtual async Task UnPublishProduct(Product product)
    {
        var update = UpdateBuilder<Product>.Create()
            .Set(x => x.Published, false)
            .Set(x => x.UpdatedOnUtc, DateTime.UtcNow);

        await _productRepository.UpdateOneAsync(x => x.Id == product.Id, update);

        await _mediator.Publish(new ProductChangedEvent(product.Id, listsChanged: true));

        //event
        await _mediator.Publish(new ProductUnPublishEvent(product));

        //event notification
        await _mediator.EntityUpdated(product);
    }

    /// <summary>
    ///     Get (visible) product number in certain category
    /// </summary>
    /// <param name="customer">Customer</param>
    /// <param name="categoryIds">Category identifiers</param>
    /// <param name="storeId">Store identifier; "" to load all records</param>
    /// <param name="ignoreAcl">Ignore acl</param>
    /// <param name="ignoreStore">Ignore store</param>
    /// <returns>Product number</returns>
    public virtual int GetCategoryProductNumber(Customer customer, IList<string>? categoryIds = null,
        string storeId = "", bool ignoreAcl = true, bool ignoreStore = true)
    {
        //validate "categoryIds" parameter
        if (categoryIds != null && categoryIds.Contains(""))
            categoryIds.Remove("");

        var query = from p in _productRepository.Table
                    select p;

        query = query.Where(p => p.Published && p.VisibleIndividually);

        ////category filtering
        if (categoryIds != null && categoryIds.Any())
            query = query.Where(p => p.ProductCategories.Any(x => categoryIds.Contains(x.CategoryId)));

        if (!ignoreAcl)
        {
            //ACL (access control list)
            var allowedCustomerGroupsIds = customer.GetCustomerGroupIds();
            query = from p in query
                    where !p.LimitedToGroups || allowedCustomerGroupsIds.Any(x => p.CustomerGroups.Contains(x))
                    select p;
        }

        if (!string.IsNullOrEmpty(storeId) && !ignoreStore)
            //Limited to stores rules
            query = from p in query
                    where !p.LimitedToStores || p.Stores.Contains(storeId)
                    select p;

        return Convert.ToInt32(query.Count());
    }

    /// <summary>
    ///     Search products
    /// </summary>
    /// <param name="access">Whose view of the products to search, and the store whose limitations apply</param>
    /// <param name="loadFilterableSpecificationAttributeOptionIds">
    ///     A value indicating whether we should load the specification
    ///     attribute option identifiers applied to loaded products (all pages)
    /// </param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <param name="categoryIds">Category identifiers</param>
    /// <param name="brandId">Brand ident</param>
    /// <param name="collectionId">Collection identifier; "" to load all records</param>
    /// <param name="vendorId">Vendor identifier; "" to load all records</param>
    /// <param name="warehouseId">Warehouse identifier; "" to load all records</param>
    /// <param name="productType">Product type; "" to load all records</param>
    /// <param name="visibleIndividuallyOnly">
    ///     A values indicating whether to load only products marked as "visible
    ///     individually"; "false" to load all records; "true" to load "visible individually" only
    /// </param>
    /// <param name="showOnHomePage">Show on home page</param>
    /// <param name="featuredProducts">
    ///     A value indicating whether loaded products are marked as featured (relates only to
    ///     categories and collections). 0 to load featured products only, 1 to load not featured products only, null to load
    ///     all products
    /// </param>
    /// <param name="priceMin">Minimum price; null to load all records</param>
    /// <param name="priceMax">Maximum price; null to load all records</param>
    /// <param name="productTag">Product tag name; "" to load all records</param>
    /// <param name="keywords">Keywords</param>
    /// <param name="searchDescriptions">A value indicating whether to search by a specified "keyword" in product descriptions</param>
    /// <param name="searchSku">A value indicating whether to search by a specified "keyword" in product SKU</param>
    /// <param name="searchProductTags">A value indicating whether to search by a specified "keyword" in product tags</param>
    /// <param name="languageId">Language identifier (search for text searching)</param>
    /// <param name="filteredSpecs">Filtered product specification identifiers</param>
    /// <param name="specificationOptions">Specification options identifiers</param>
    /// <param name="orderBy">Order by</param>
    /// <param name="overridePublished">
    ///     null - process "Published" property according to "access"
    ///     true - load only "Published" products
    ///     false - load only "Unpublished" products
    /// </param>
    /// <param name="markedAsNewOnly">Marked as new</param>
    /// <returns>Products</returns>
    public virtual async Task<(IPagedList<Product> products, IList<string> filterableSpecificationAttributeOptionIds)>
        SearchProducts(
            CatalogAccess access,
            bool loadFilterableSpecificationAttributeOptionIds = false,
            int pageIndex = 0,
            int pageSize = int.MaxValue,
            IList<string>? categoryIds = null,
            string? brandId = "",
            string? collectionId = "",
                        string? vendorId = "",
            string? warehouseId = "",
            ProductType? productType = null,
            bool visibleIndividuallyOnly = false,
            bool markedAsNewOnly = false,
            bool? showOnHomePage = null,
            bool? featuredProducts = null,
            double? priceMin = null,
            double? priceMax = null,
            string? productTag = "",
            string? keywords = null,
            bool searchDescriptions = false,
            bool searchSku = true,
            bool searchProductTags = false,
            string languageId = "",
            IList<string>? filteredSpecs = null,
            IList<string>? specificationOptions = null,
            ProductSortingEnum orderBy = ProductSortingEnum.Position,
                        bool? overridePublished = null)
    {
        ArgumentNullException.ThrowIfNull(access);

        var model = await _mediator.Send(new GetSearchProductsQuery {
            Customer = access.Customer,
            LoadFilterableSpecificationAttributeOptionIds = loadFilterableSpecificationAttributeOptionIds,
            PageIndex = pageIndex,
            PageSize = pageSize,
            CategoryIds = categoryIds,
            BrandId = brandId ?? "",
            CollectionId = collectionId ?? "",
            StoreId = access.StoreId,
            VendorId = vendorId ?? "",
            WarehouseId = warehouseId ?? "",
            ProductType = productType,
            VisibleIndividuallyOnly = visibleIndividuallyOnly,
            MarkedAsNewOnly = markedAsNewOnly,
            ShowOnHomePage = showOnHomePage,
            FeaturedProducts = featuredProducts,
            PriceMin = priceMin,
            PriceMax = priceMax,
            ProductTag = productTag ?? "",
            Keywords = keywords,
            SearchDescriptions = searchDescriptions,
            SearchSku = searchSku,
            SearchProductTags = searchProductTags,
            LanguageId = languageId,
            FilteredSpecs = filteredSpecs,
            SpecificationOptions = specificationOptions,
            OrderBy = orderBy,
            ShowHidden = access.ShowHidden,
            OverridePublished = overridePublished
        });

        return model;
    }

    /// <summary>
    ///     Gets products by product attribute
    /// </summary>
    /// <param name="productAttributeId">Product attribute identifier</param>
    /// <param name="storeId">Store ident</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <returns>Products</returns>
    public virtual async Task<IPagedList<Product>> GetProductsByProductAttributeId(string productAttributeId, string storeId = "",
        int pageIndex = 0, int pageSize = int.MaxValue)
    {
        var query = from p in _productRepository.Table
                    select p;
        query = query.Where(x => x.ProductAttributeMappings.Any(y => y.ProductAttributeId == productAttributeId));

        if (!string.IsNullOrEmpty(storeId))
            query = query.Where(x => x.LimitedToStores || x.Stores.Contains(storeId));

        query = query.OrderBy(x => x.Name);

        return await _productRepository.PagedAsync(query, pageIndex, pageSize);
    }

    /// <summary>
    ///     Gets associated products
    /// </summary>
    /// <param name="parentGroupedProductId">Parent product identifier (used with grouped products)</param>
    /// <param name="access">Whose view of the products to return, and the store whose limitations apply</param>
    /// <param name="vendorId">Vendor identifier; "" to load all records</param>
    /// <returns>Products</returns>
    public virtual async Task<IList<Product>> GetAssociatedProducts(string parentGroupedProductId, CatalogAccess access,
        string vendorId = "")
    {
        ArgumentNullException.ThrowIfNull(access);

        var query = from p in _productRepository.Table
                    select p;

        query = query.Where(p => p.ParentGroupedProductId == parentGroupedProductId);

        if (!access.ShowHidden) query = query.Where(p => p.Published);
        if (!access.ShowHidden)
        {
            var nowUtc = DateTime.UtcNow;
            //available dates
            query = query.Where(p =>
                (p.AvailableStartDateTimeUtc == null || p.AvailableStartDateTimeUtc < nowUtc) &&
                (p.AvailableEndDateTimeUtc == null || p.AvailableEndDateTimeUtc > nowUtc));
        }

        //vendor filtering
        if (!string.IsNullOrEmpty(vendorId)) query = query.Where(p => p.VendorId == vendorId);

        var products = query.OrderBy(x => x.DisplayOrder).ToList();

        //ACL mapping
        if (!access.ShowHidden)
            products = products.Where(x => _aclService.Authorize(x, access.Customer)).ToList();
        //Store acl
        products = products.Where(x => _aclService.Authorize(x, access.StoreId)).ToList();

        return await Task.FromResult(products);
    }

    /// <summary>
    ///     Gets a product by SKU
    /// </summary>
    /// <param name="sku">SKU</param>
    /// <returns>Product</returns>
    public virtual async Task<Product?> GetProductBySku(string? sku)
    {
        if (string.IsNullOrEmpty(sku))
            return null;

        sku = sku.Trim();
        return await _productRepository.GetOneAsync(x => x.Sku == sku);
    }

    public virtual async Task UpdateAssociatedProduct(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);

        var update = UpdateBuilder<Product>.Create()
            .Set(x => x.DisplayOrder, product.DisplayOrder)
            .Set(x => x.ParentGroupedProductId, product.ParentGroupedProductId);

        await _productRepository.UpdateManyAsync(x => x.Id == product.Id, update);

        await _mediator.Publish(new ProductChangedEvent(product.Id));

        //event notification
        await _mediator.EntityUpdated(product);
    }

    #endregion

    #region Related products

    /// <summary>
    ///     Insert a related product
    /// </summary>
    /// <param name="relatedProduct">Related product</param>
    /// <param name="productId">Product ident</param>
    public virtual async Task InsertRelatedProduct(RelatedProduct relatedProduct, string productId)
    {
        ArgumentNullException.ThrowIfNull(relatedProduct);

        await _productRepository.AddToCollectionField(productId, x => x.RelatedProducts, relatedProduct);

        await _mediator.Publish(new ProductChangedEvent(productId));

        //event notification
        await _mediator.EntityInserted(relatedProduct);
    }

    /// <summary>
    ///     Deletes a related product
    /// </summary>
    /// <param name="relatedProduct">Related product</param>
    /// <param name="productId">Product ident</param>
    public virtual async Task DeleteRelatedProduct(RelatedProduct relatedProduct, string productId)
    {
        ArgumentNullException.ThrowIfNull(relatedProduct);

        await _productRepository.RemoveCollectionFieldItem(productId, x => x.RelatedProducts, z => z.Id == relatedProduct.Id);

        await _mediator.Publish(new ProductChangedEvent(productId));

        //event notification
        await _mediator.EntityDeleted(relatedProduct);
    }

    /// <summary>
    ///     Updates a related product
    /// </summary>
    /// <param name="relatedProduct">Related product</param>
    /// <param name="productId">Product ident</param>
    public virtual async Task UpdateRelatedProduct(RelatedProduct relatedProduct, string productId)
    {
        ArgumentNullException.ThrowIfNull(relatedProduct);

        await _productRepository.UpdateCollectionFieldItem(productId, x => x.RelatedProducts, z => z.Id == relatedProduct.Id, relatedProduct);

        await _mediator.Publish(new ProductChangedEvent(productId));

        //event notification
        await _mediator.EntityUpdated(relatedProduct);
    }

    #endregion

    #region Similar products

    public virtual async Task InsertSimilarProduct(SimilarProduct similarProduct)
    {
        ArgumentNullException.ThrowIfNull(similarProduct);

        ArgumentException.ThrowIfNullOrEmpty(similarProduct.ProductId1);
        await _productRepository.AddToCollectionField(similarProduct.ProductId1, x => x.SimilarProducts, similarProduct);

        await _mediator.Publish(new ProductChangedEvent(similarProduct.ProductId1));

        //event notification
        await _mediator.EntityInserted(similarProduct);
    }

    /// <summary>
    ///     Updates a similar product
    /// </summary>
    /// <param name="similarProduct">Similar product</param>
    public virtual async Task UpdateSimilarProduct(SimilarProduct similarProduct)
    {
        ArgumentNullException.ThrowIfNull(similarProduct);

        ArgumentException.ThrowIfNullOrEmpty(similarProduct.ProductId1);
        await _productRepository.UpdateCollectionFieldItem(similarProduct.ProductId1, x => x.SimilarProducts, z => z.Id == similarProduct.Id, similarProduct);

        await _mediator.Publish(new ProductChangedEvent(similarProduct.ProductId1));

        //event notification
        await _mediator.EntityUpdated(similarProduct);
    }

    /// <summary>
    ///     Deletes a similar product
    /// </summary>
    /// <param name="similarProduct">Similar product</param>
    public virtual async Task DeleteSimilarProduct(SimilarProduct similarProduct)
    {
        ArgumentNullException.ThrowIfNull(similarProduct);

        ArgumentException.ThrowIfNullOrEmpty(similarProduct.ProductId1);
        await _productRepository.RemoveCollectionFieldItem(similarProduct.ProductId1, x => x.SimilarProducts, z => z.Id == similarProduct.Id);

        await _mediator.Publish(new ProductChangedEvent(similarProduct.ProductId1));

        //event notification
        await _mediator.EntityDeleted(similarProduct);
    }

    #endregion

    #region Bundle product

    /// <summary>
    ///     Inserts a bundle product
    /// </summary>
    /// <param name="bundleProduct">Bundle product</param>
    /// <param name="productBundleId">Product bundle ident</param>
    public virtual async Task InsertBundleProduct(BundleProduct bundleProduct, string productBundleId)
    {
        ArgumentNullException.ThrowIfNull(bundleProduct);

        await _productRepository.AddToCollectionField(productBundleId, x => x.BundleProducts, bundleProduct);

        await _mediator.Publish(new ProductChangedEvent(productBundleId));

        //event notification
        await _mediator.EntityInserted(bundleProduct);
    }

    /// <summary>
    ///     Updates a bundle product
    /// </summary>
    /// <param name="bundleProduct">Bundle product</param>
    /// <param name="productBundleId">Product bundle ident</param>
    public virtual async Task UpdateBundleProduct(BundleProduct bundleProduct, string productBundleId)
    {
        ArgumentNullException.ThrowIfNull(bundleProduct);

        await _productRepository.UpdateCollectionFieldItem(productBundleId, x => x.BundleProducts, z => z.Id == bundleProduct.Id, bundleProduct);

        await _mediator.Publish(new ProductChangedEvent(productBundleId));

        //event notification
        await _mediator.EntityUpdated(bundleProduct);
    }

    /// <summary>
    ///     Deletes a bundle product
    /// </summary>
    /// <param name="bundleProduct">Bundle product</param>
    /// <param name="productBundleId">Product bundle ident</param>
    public virtual async Task DeleteBundleProduct(BundleProduct bundleProduct, string productBundleId)
    {
        ArgumentNullException.ThrowIfNull(bundleProduct);

        await _productRepository.RemoveCollectionFieldItem(productBundleId, x => x.BundleProducts, z => z.Id == bundleProduct.Id);

        await _mediator.Publish(new ProductChangedEvent(productBundleId));

        //event notification
        await _mediator.EntityDeleted(bundleProduct);
    }

    #endregion

    #region Cross-sell products

    /// <summary>
    ///     Inserts a cross-sell product
    /// </summary>
    /// <param name="crossSellProduct">Cross-sell product</param>
    public virtual async Task InsertCrossSellProduct(CrossSellProduct crossSellProduct)
    {
        ArgumentNullException.ThrowIfNull(crossSellProduct);

        ArgumentException.ThrowIfNullOrEmpty(crossSellProduct.ProductId1);
        await _productRepository.AddToCollectionField(crossSellProduct.ProductId1, x => x.CrossSellProduct,
            crossSellProduct.ProductId2);

        await _mediator.Publish(new ProductChangedEvent(crossSellProduct.ProductId1));

        //event notification
        await _mediator.EntityInserted(crossSellProduct);
    }

    /// <summary>
    ///     Deletes a cross-sell product
    /// </summary>
    /// <param name="crossSellProduct">Cross-sell identifier</param>
    public virtual async Task DeleteCrossSellProduct(CrossSellProduct crossSellProduct)
    {
        ArgumentNullException.ThrowIfNull(crossSellProduct);

        ArgumentException.ThrowIfNullOrEmpty(crossSellProduct.ProductId1);
        await _productRepository.RemoveCollectionFieldItem(crossSellProduct.ProductId1, x => x.CrossSellProduct, y => y == crossSellProduct.ProductId2);

        await _mediator.Publish(new ProductChangedEvent(crossSellProduct.ProductId1));

        //event notification
        await _mediator.EntityDeleted(crossSellProduct);
    }

    /// <summary>
    ///     Gets a cross-sells
    /// </summary>
    /// <param name="cart">Shopping cart</param>
    /// <param name="numberOfProducts">Number of products to return</param>
    /// <param name="customer">Customer whose groups limit the result</param>
    /// <param name="storeId">Store whose limitations apply</param>
    /// <returns>Cross-sells</returns>
    public virtual async Task<IList<Product>> GetCrossSellProductsByShoppingCart(IList<ShoppingCartItem> cart,
        int numberOfProducts, Customer customer, string storeId)
    {
        //without a customer the ACL check rejects every record, so fail instead of returning nothing
        ArgumentNullException.ThrowIfNull(customer);

        var result = new List<Product>();

        if (numberOfProducts == 0)
            return result;

        if (cart == null || !cart.Any())
            return result;

        var cartProductIds = new List<string>();
        foreach (var sci in cart)
            if (!cartProductIds.Contains(sci.ProductId))
                cartProductIds.Add(sci.ProductId);

        foreach (var sci in cart)
        {
            var product = await GetProductById(sci.ProductId);
            if (product is not { Published: true })
                continue;

            var crossSells = product.CrossSellProduct;
            foreach (var crossSell in crossSells)
            {
                //validate that this product is not added to result yet
                if (result.FirstOrDefault(p => p.Id == crossSell) != null ||
                    cartProductIds.Contains(crossSell)) continue;
                var productToAdd = await GetProductById(crossSell);
                //validate product
                if (productToAdd is not { Published: true }
                    || !_aclService.Authorize(productToAdd, customer) ||
                    !_aclService.Authorize(productToAdd, storeId)
                    || !productToAdd.IsAvailable())
                    continue;

                //add a product to result
                result.Add(productToAdd);
                if (result.Count >= numberOfProducts)
                    return result;
            }
        }

        return result;
    }

    #endregion

    #region Recommmended products

    /// <summary>
    ///     Inserts a recommended product
    /// </summary>
    /// <param name="productId">Product ident</param>
    /// <param name="recommendedProductId">Recommended product</param>
    public virtual async Task InsertRecommendedProduct(string productId, string recommendedProductId)
    {
        ArgumentNullException.ThrowIfNull(productId);
        ArgumentNullException.ThrowIfNull(recommendedProductId);

        await _productRepository.AddToCollectionField(productId, x => x.RecommendedProduct, recommendedProductId);

        await _mediator.Publish(new ProductChangedEvent(productId));
    }

    /// <summary>
    ///     Deletes a recommended product
    /// </summary>
    /// <param name="productId">Product ident</param>
    /// <param name="recommendedProductId">Recommended identifier</param>
    public virtual async Task DeleteRecommendedProduct(string productId, string recommendedProductId)
    {
        ArgumentNullException.ThrowIfNull(productId);
        ArgumentNullException.ThrowIfNull(recommendedProductId);

        await _productRepository.RemoveCollectionFieldItem(productId, x => x.RecommendedProduct, y => y == recommendedProductId);

        await _mediator.Publish(new ProductChangedEvent(productId));
    }

    #endregion

    #region Tier prices

    /// <summary>
    ///     Inserts a tier price
    /// </summary>
    /// <param name="tierPrice">Tier price</param>
    /// <param name="productId">Product ident</param>
    public virtual async Task InsertTierPrice(TierPrice tierPrice, string productId)
    {
        ArgumentNullException.ThrowIfNull(tierPrice);

        await _productRepository.AddToCollectionField(productId, x => x.TierPrices, tierPrice);

        await _mediator.Publish(new ProductChangedEvent(productId));

        //event notification
        await _mediator.EntityInserted(tierPrice);
    }

    /// <summary>
    ///     Updates the tier price
    /// </summary>
    /// <param name="tierPrice">Tier price</param>
    /// <param name="productId">Product ident</param>
    public virtual async Task UpdateTierPrice(TierPrice tierPrice, string productId)
    {
        ArgumentNullException.ThrowIfNull(tierPrice);

        await _productRepository.UpdateCollectionFieldItem(productId, x => x.TierPrices, z => z.Id == tierPrice.Id, tierPrice);

        await _mediator.Publish(new ProductChangedEvent(productId));

        //event notification
        await _mediator.EntityUpdated(tierPrice);
    }

    /// <summary>
    ///     Deletes a tier price
    /// </summary>
    /// <param name="tierPrice">Tier price</param>
    /// <param name="productId">Product ident</param>
    public virtual async Task DeleteTierPrice(TierPrice tierPrice, string productId)
    {
        ArgumentNullException.ThrowIfNull(tierPrice);

        await _productRepository.RemoveCollectionFieldItem(productId, x => x.TierPrices, x => x.Id == tierPrice.Id);

        await _mediator.Publish(new ProductChangedEvent(productId));

        //event notification
        await _mediator.EntityDeleted(tierPrice);
    }

    #endregion

    #region Product prices

    /// <summary>
    ///     Inserts a product price
    /// </summary>
    /// <param name="productPrice">Product price</param>
    public virtual async Task InsertProductPrice(ProductPrice productPrice)
    {
        ArgumentNullException.ThrowIfNull(productPrice);

        ArgumentException.ThrowIfNullOrEmpty(productPrice.ProductId);
        await _productRepository.AddToCollectionField(productPrice.ProductId, x => x.ProductPrices, productPrice);

        await _mediator.Publish(new ProductChangedEvent(productPrice.ProductId));

        //event notification
        await _mediator.EntityInserted(productPrice);
    }

    /// <summary>
    ///     Updates the product price
    /// </summary>
    /// <param name="productPrice">Tier price</param>
    public virtual async Task UpdateProductPrice(ProductPrice productPrice)
    {
        ArgumentNullException.ThrowIfNull(productPrice);

        ArgumentException.ThrowIfNullOrEmpty(productPrice.ProductId);
        await _productRepository.UpdateCollectionFieldItem(productPrice.ProductId, x => x.ProductPrices, z => z.Id == productPrice.Id, productPrice);

        await _mediator.Publish(new ProductChangedEvent(productPrice.ProductId));

        //event notification
        await _mediator.EntityUpdated(productPrice);
    }

    /// <summary>
    ///     Deletes a product price
    /// </summary>
    /// <param name="productPrice">Product price</param>
    public virtual async Task DeleteProductPrice(ProductPrice productPrice)
    {
        ArgumentNullException.ThrowIfNull(productPrice);

        ArgumentException.ThrowIfNullOrEmpty(productPrice.ProductId);
        await _productRepository.RemoveCollectionFieldItem(productPrice.ProductId, x => x.ProductPrices, x => x.Id == productPrice.Id);

        await _mediator.Publish(new ProductChangedEvent(productPrice.ProductId));

        //event notification
        await _mediator.EntityDeleted(productPrice);
    }

    #endregion

    #region Product pictures

    /// <summary>
    ///     Inserts a product picture
    /// </summary>
    /// <param name="productPicture">Product picture</param>
    /// <param name="productId">Product ident</param>
    public virtual async Task InsertProductPicture(ProductPicture productPicture, string productId)
    {
        ArgumentNullException.ThrowIfNull(productPicture);

        await _productRepository.AddToCollectionField(productId, x => x.ProductPictures, productPicture);

        await _mediator.Publish(new ProductChangedEvent(productId));

        //event notification
        await _mediator.EntityInserted(productPicture);
    }

    /// <summary>
    ///     Updates a product picture
    /// </summary>
    /// <param name="productPicture">Product picture</param>
    /// <param name="productId">Product ident</param>
    public virtual async Task UpdateProductPicture(ProductPicture productPicture, string productId)
    {
        ArgumentNullException.ThrowIfNull(productPicture);

        await _productRepository.UpdateCollectionFieldItem(productId, x => x.ProductPictures, z => z.Id == productPicture.Id, productPicture);

        await _mediator.Publish(new ProductChangedEvent(productId));

        //event notification
        await _mediator.EntityUpdated(productPicture);
    }

    /// <summary>
    ///     Deletes a product picture
    /// </summary>
    /// <param name="productPicture">Product picture</param>
    /// <param name="productId">Product ident</param>
    public virtual async Task DeleteProductPicture(ProductPicture productPicture, string productId)
    {
        ArgumentNullException.ThrowIfNull(productPicture);

        await _productRepository.RemoveCollectionFieldItem(productId, x => x.ProductPictures, x => x.Id == productPicture.Id);

        await _mediator.Publish(new ProductChangedEvent(productId));

        //event notification
        await _mediator.EntityDeleted(productPicture);
    }

    #endregion

    #region Product warehouse inventory

    /// <summary>
    ///     Insert product warehouse inventory
    /// </summary>
    /// <param name="pwi"></param>
    /// <param name="productId"></param>
    /// <returns></returns>
    public virtual async Task InsertProductWarehouseInventory(ProductWarehouseInventory pwi, string productId)
    {
        ArgumentNullException.ThrowIfNull(pwi);

        //a new row starts empty: its stock changes only through the stock ledger
        pwi.StockQuantity = 0;
        pwi.ReservedQuantity = 0;
        await using (await _resourceLock.Acquire([ProductStockLock.Key(productId)]))
            await _productRepository.AddToCollectionField(productId, x => x.ProductWarehouseInventory, pwi);

        await _mediator.Publish(new ProductChangedEvent(productId));

        //event notification
        await _mediator.EntityInserted(pwi);
    }

    /// <summary>
    ///     Update product warehouse inventory
    /// </summary>
    /// <param name="pwi"></param>
    /// <param name="productId"></param>
    /// <returns></returns>
    public virtual async Task UpdateProductWarehouseInventory(ProductWarehouseInventory pwi, string productId)
    {
        ArgumentNullException.ThrowIfNull(pwi);

        await using (await _resourceLock.Acquire([ProductStockLock.Key(productId)]))
        {
            //the stored quantities stay: they change only through the stock ledger
            var storedRow = (await _productRepository.GetByIdAsync(productId))?.ProductWarehouseInventory
                .FirstOrDefault(x => x.Id == pwi.Id);
            if (storedRow != null)
            {
                pwi.StockQuantity = storedRow.StockQuantity;
                pwi.ReservedQuantity = storedRow.ReservedQuantity;
            }

            await _productRepository.UpdateCollectionFieldItem(productId, x => x.ProductWarehouseInventory, z => z.Id == pwi.Id, pwi);
        }

        await _mediator.Publish(new ProductChangedEvent(productId));
        //event notification
        await _mediator.EntityUpdated(pwi);
    }

    /// <summary>
    ///     Deletes a ProductWarehouseInventory
    /// </summary>
    /// <param name="pwi">ProductWarehouseInventory</param>
    /// <param name="productId">Product ident</param>
    public virtual async Task DeleteProductWarehouseInventory(ProductWarehouseInventory pwi, string productId)
    {
        ArgumentNullException.ThrowIfNull(pwi);

        await using (await _resourceLock.Acquire([ProductStockLock.Key(productId)]))
        {
            var product = await _productRepository.GetByIdAsync(productId);
            var row = product?.ProductWarehouseInventory.FirstOrDefault(x => x.Id == pwi.Id);
            if (product == null || row == null)
                return;

            if (product.ManageInventoryMethodId == ManageInventoryMethod.ManageStock && product.UseMultipleWarehouses)
            {
                //the stock the row holds leaves the journal first, so the history keeps adding up
                if (row.StockQuantity != 0)
                    await _stockLedger.Apply(product, [
                        new StockChange([], row.WarehouseId, -row.StockQuantity, false,
                            InventoryMovementType.Adjustment,
                            new StockSource(nameof(Product), productId, Comment: "Warehouse row removed"))
                    ]);

                product.ProductWarehouseInventory.Remove(row);
                await _stockLedger.RecomputeSums(product);
            }
            else
            {
                await _productRepository.RemoveCollectionFieldItem(productId, x => x.ProductWarehouseInventory, x => x.Id == pwi.Id);
            }
        }

        await _mediator.Publish(new ProductChangedEvent(productId));
    }

    #endregion

    #region Discount

    public virtual async Task DeleteDiscount(string discountId, string productId)
    {
        ArgumentNullException.ThrowIfNullOrEmpty(discountId);
        ArgumentNullException.ThrowIfNullOrEmpty(productId);

        await _productRepository.RemoveCollectionFieldItem(productId, x => x.AppliedDiscounts, y => y == discountId);

        await _mediator.Publish(new ProductChangedEvent(productId));
    }

    public virtual async Task InsertDiscount(string discountId, string productId)
    {
        if (string.IsNullOrEmpty(discountId))
            throw new ArgumentNullException(nameof(discountId));

        await _productRepository.AddToCollectionField(productId, x => x.AppliedDiscounts, discountId);
        await _mediator.Publish(new ProductChangedEvent(productId));
    }

    #endregion

    #endregion
}