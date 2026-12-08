using Grand.Business.Core.Dto;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Brands;
using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Catalog.Collections;
using Grand.Business.Core.Interfaces.Catalog.Directory;
using Grand.Business.Core.Interfaces.Catalog.Inventory;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Seo;
using Grand.Business.Core.Interfaces.ExportImport;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Tax;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Mapper;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Catalog.Services.ExportImport;

public class ProductImportDataObject : IImportDataObject<ProductDto>, IRowImport<ProductDto>
{
    /// <summary>Most picture downloads one Import call performs; later pictures get a warning instead</summary>
    public const int MaxPictureDownloadsPerBatch = 20;

    private readonly IBrandService _brandService;
    private readonly ICategoryService _categoryService;
    private readonly ICollectionService _collectionService;
    private readonly IDeliveryDateService _deliveryDateService;
    private readonly IMeasureService _measureService;
    private readonly IPictureService _pictureService;
    private readonly IProductCategoryService _productCategoryService;
    private readonly IProductCollectionService _productCollectionService;
    private readonly IProductLayoutService _productLayoutService;
    private readonly IProductService _productService;
    private readonly ISlugService _slugService;
    private readonly ITaxCategoryService _taxService;
    private readonly IWarehouseService _warehouseService;
    private readonly ISeNameService _seNameService;
    private readonly SecurityConfig _securityConfig;
    private readonly TaxSettings _taxSettings;
    private readonly ImportHtmlGuard _htmlGuard;
    private readonly IStockMovementService _stockMovementService;
    private readonly ISettingService _settingService;
    private readonly ILogger<ProductImportDataObject> _logger;
    private readonly Func<string, CancellationToken, Task<DownloadedImage?>> _downloadImage;

    /// <param name="downloadImage">Test seam; the default downloads through <see cref="DownloadUrl.DownloadImage" /></param>
    public ProductImportDataObject(
        IProductService productService,
        IPictureService pictureService,
        IProductLayoutService productLayoutService,
        IDeliveryDateService deliveryDateService,
        ITaxCategoryService taxService,
        IWarehouseService warehouseService,
        IMeasureService measureService,
        ISlugService slugService,
        ICategoryService categoryService,
        IProductCategoryService productCategoryService,
        IBrandService brandService,
        ICollectionService collectionService,
        IProductCollectionService productCollectionService,
        ISeNameService seNameService,
        SecurityConfig securityConfig,
        TaxSettings taxSettings,
        ImportHtmlGuard htmlGuard,
        IStockMovementService stockMovementService,
        ISettingService settingService,
        ILogger<ProductImportDataObject> logger,
        Func<string, CancellationToken, Task<DownloadedImage?>>? downloadImage = null)
    {
        _productService = productService;
        _pictureService = pictureService;
        _productLayoutService = productLayoutService;
        _deliveryDateService = deliveryDateService;
        _taxService = taxService;
        _warehouseService = warehouseService;
        _measureService = measureService;
        _slugService = slugService;
        _categoryService = categoryService;
        _productCategoryService = productCategoryService;
        _brandService = brandService;
        _collectionService = collectionService;
        _productCollectionService = productCollectionService;
        _seNameService = seNameService;
        _securityConfig = securityConfig;
        _taxSettings = taxSettings;
        _htmlGuard = htmlGuard;
        _stockMovementService = stockMovementService;
        _settingService = settingService;
        _logger = logger;
        //only http(s) URLs to public or explicitly allowed hosts are downloaded - a local path would let the
        //import read any file on the server
        _downloadImage = downloadImage ??
                         ((url, cancellationToken) => DownloadUrl.DownloadImage(url,
                             _securityConfig.PictureImportAllowedPrivateHosts, cancellationToken));
    }

    public async Task Execute(IEnumerable<ProductDto> data, CancellationToken cancellationToken = default)
    {
        var result = await Import(data.ToList(), false, ImportMode.Panel, cancellationToken);
        ImportRows.LogRejected(_logger, "product", result);
        //what was saved stays saved; the panel must not report a cancelled import as done
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Row API: an unknown Id is rejected, a row without Id is matched by Sku</summary>
    public Task<ImportBatchResult> Import(IReadOnlyList<ProductDto> rows, bool dryRun,
        CancellationToken cancellationToken = default)
    {
        return Import(rows, dryRun, ImportMode.Row, cancellationToken);
    }

    private sealed class PictureBudget
    {
        public int Downloads;
    }

    /// <summary>The brand, categories and collections of the row that exist, read once per row</summary>
    private sealed record References(bool BrandMissing, List<string> CategoryIds, List<string> CollectionIds);

    /// <summary>
    ///     Row: unknown Id rejected, Sku matching only when no Id is given. Panel (XLSX): by Id, then by Sku; an unknown Id
    ///     creates the product with that Id.
    /// </summary>
    private async Task<ImportBatchResult> Import(IReadOnlyList<ProductDto> rows, bool dryRun, ImportMode mode,
        CancellationToken cancellationToken = default)
    {
        //the cap protects the row API; the panel's spreadsheet import downloads every picture
        var budget = mode == ImportMode.Row ? new PictureBudget() : null;
        //read once: every row below is checked against the same set of externally managed warehouses
        var externallyManagedWarehouseIds = await _warehouseService.ExternallyManagedWarehouseIds();
        return await ImportRows.RunBatch(rows, dryRun, r => r.Id, Key,
            (row, dto) => ImportRow(row, dto, dryRun, mode, budget, externallyManagedWarehouseIds, cancellationToken),
            mode == ImportMode.Row, _logger, cancellationToken);
    }

    private async Task<ImportRowResult> ImportRow(int row, ProductDto dto, bool dryRun, ImportMode mode,
        PictureBudget? budget, ICollection<string> externallyManagedWarehouseIds,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var key = Key(dto);

        Product? existing = null;
        if (!string.IsNullOrEmpty(dto.Id))
            existing = await _productService.GetProductById(dto.Id);
        if (existing == null && (string.IsNullOrEmpty(dto.Id) || mode == ImportMode.Panel))
            existing = await _productService.GetProductBySku(dto.Sku);

        if (!string.IsNullOrEmpty(dto.Id) && existing == null && mode == ImportMode.Row)
            errors.Add($"Id '{dto.Id}' was not found.");
        else if (dto.Name == "")
            errors.Add("Name cannot be empty.");
        else if (string.IsNullOrEmpty(dto.Name ?? existing?.Name))
            errors.Add("Name is required.");

        errors.AddRange(_htmlGuard.RichTextErrors((nameof(dto.ShortDescription), dto.ShortDescription),
            (nameof(dto.FullDescription), dto.FullDescription)));
        errors.AddRange(_htmlGuard.PlainTextErrors((nameof(dto.Name), dto.Name), (nameof(dto.SeName), dto.SeName),
            (nameof(dto.MetaKeywords), dto.MetaKeywords), (nameof(dto.MetaDescription), dto.MetaDescription),
            (nameof(dto.MetaTitle), dto.MetaTitle), (nameof(dto.Sku), dto.Sku),
            (nameof(dto.SafetyInformation), dto.SafetyInformation)));

        //Sku is what a row without Id is matched on, so the row API keeps it unique
        if (mode == ImportMode.Row && existing != null && !string.IsNullOrEmpty(dto.Sku) &&
            await _productService.GetProductBySku(dto.Sku) is { } skuOwner && skuOwner.Id != existing.Id)
            errors.Add($"Sku '{dto.Sku}' is already used by product '{skuOwner.Name}'.");

        //with stock changed only through documents an import never sets it
        if ((dto.StockQuantity.HasValue || dto.ReservedQuantity.HasValue) &&
            (await _settingService.LoadSetting<InventorySettings>()).StockChangesOnlyThroughDocuments)
        {
            dto.StockQuantity = null;
            dto.ReservedQuantity = null;
            warnings.Add("Stock columns are ignored: stock changes only through inventory documents.");
        }
        else if ((dto.StockQuantity.HasValue || dto.ReservedQuantity.HasValue) && existing != null &&
                 InventoryTracking.Tracked(existing))
        {
            dto.StockQuantity = null;
            dto.ReservedQuantity = null;
            warnings.Add($"Stock columns are ignored: {InventoryTracking.StockDocumentsOnlyMessage}.");
        }
        //as stored, or as the row makes it: a row moving a product kept in one warehouse into such a warehouse
        else if ((dto.StockQuantity.HasValue || dto.ReservedQuantity.HasValue) &&
                 ((existing != null && InventoryTracking.ExternallyManaged(existing, externallyManagedWarehouseIds)) ||
                  (!(dto.UseMultipleWarehouses ?? existing?.UseMultipleWarehouses ?? false) &&
                   !string.IsNullOrEmpty(dto.WarehouseId) &&
                   externallyManagedWarehouseIds.Contains(dto.WarehouseId))))
        {
            dto.StockQuantity = null;
            dto.ReservedQuantity = null;
            warnings.Add("Stock columns are ignored: the stock of this product is managed by an external system.");
        }

        var references = await ResolveReferences(dto, warnings);
        //the Sku is what a later call matches on; without one the row cannot be found again
        if (mode == ImportMode.Row && existing == null && string.IsNullOrEmpty(dto.Sku))
            warnings.Add("Row has no Sku; sending it again creates a duplicate.");

        if (errors.Count > 0)
            return new ImportRowResult(row, ImportRowStatus.Rejected, existing?.Id ?? "", key, errors, warnings);

        if (dryRun)
            return new ImportRowResult(row, existing == null ? ImportRowStatus.Created : ImportRowStatus.Updated,
                existing?.Id ?? dto.Id ?? "", key, errors, warnings);

        //a product found by Sku keeps its own id (Panel: the old code mapped the foreign Id over the found product)
        if (existing != null) dto.Id = existing.Id;
        //the stock the product holds before the row is mapped onto it: the row changes it by the difference
        var storedStock = existing?.StockQuantity;
        var storedReserved = existing?.ReservedQuantity;
        var product = existing;
        var isNew = product == null;
        if (product == null)
        {
            product = dto.MapTo<ProductDto, Product>();
            if (mode == ImportMode.Row) ApplyCreateDefaults(dto, product);
        }
        else
        {
            dto.MapTo(product);
        }

        if (!ValidProduct(product))
        {
            errors.Add("Name is required.");
            return new ImportRowResult(row, ImportRowStatus.Rejected, "", key, errors, warnings);
        }

        //downloaded before anything is written, so a cancelled download leaves the row untouched
        var images = await DownloadProductPictures(dto, budget, warnings, cancellationToken);

        var source = new StockSource("Import", Reference: key);
        if (isNew)
        {
            //the stock the product starts with goes into the journal before the product exists
            await _stockMovementService.JournalNewProduct(product, InventoryMovementType.Import, source);
            await _productService.InsertProduct(product);
        }
        else
        {
            await _productService.UpdateProduct(product);
        }

        await UpdateProductData(dto, product, isNew, references, images);

        if (!isNew)
            await ImportStock(dto, product, storedStock, storedReserved, source, warnings);
        return new ImportRowResult(row, isNew ? ImportRowStatus.Created : ImportRowStatus.Updated, product.Id, key,
            errors, warnings);
    }

    /// <summary>
    ///     Row create: the defaults the admin panel puts on a new product, for every field the row leaves out - without
    ///     them a product cannot be bought (maximum quantity 0) nor found (not visible individually). Published is not
    ///     defaulted: a row-created product stays unpublished unless the row says otherwise.
    /// </summary>
    private void ApplyCreateDefaults(ProductDto dto, Product product)
    {
        if (!dto.VisibleIndividually.HasValue) product.VisibleIndividually = true;
        if (!dto.OrderMinimumQuantity.HasValue) product.OrderMinimumQuantity = 1;
        if (!dto.OrderMaximumQuantity.HasValue) product.OrderMaximumQuantity = 10000;
        if (!dto.NotifyAdminForQuantityBelow.HasValue) product.NotifyAdminForQuantityBelow = 1;
        if (!dto.IsShipEnabled.HasValue) product.IsShipEnabled = true;
        if (!dto.AllowCustomerReviews.HasValue) product.AllowCustomerReviews = true;
        if (!dto.MaxEnteredPrice.HasValue) product.MaxEnteredPrice = 1000;
        if (!dto.UnlimitedDownloads.HasValue) product.UnlimitedDownloads = true;
        if (!dto.MaxNumberOfDownloads.HasValue) product.MaxNumberOfDownloads = 10;
        if (!dto.RecurringCycleLength.HasValue) product.RecurringCycleLength = 100;
        if (!dto.RecurringTotalCycles.HasValue) product.RecurringTotalCycles = 10;
        if (dto.TaxCategoryId == null) product.TaxCategoryId = _taxSettings.DefaultTaxCategoryId;
    }

    /// <summary>
    ///     A stock column of an existing product: set to through the stock journal, for a product kept in one place
    /// </summary>
    private async Task ImportStock(ProductDto dto, Product product, int? storedStock, int? storedReserved,
        StockSource source, List<string> warnings)
    {
        var stockChanged = dto.StockQuantity.HasValue && dto.StockQuantity != storedStock;
        var reservedChanged = dto.ReservedQuantity.HasValue && dto.ReservedQuantity != storedReserved;
        if (!stockChanged && !reservedChanged)
            return;

        //a product that tracks no stock keeps the column as a plain value, written with the product
        if (product.ManageInventoryMethodId is not (ManageInventoryMethod.ManageStock
            or ManageInventoryMethod.ManageStockByAttributes))
            return;

        if (product.ManageInventoryMethodId != ManageInventoryMethod.ManageStock || product.UseMultipleWarehouses)
        {
            warnings.Add("Stock columns are ignored: the product keeps stock by attributes or per warehouse.");
            return;
        }

        await _stockMovementService.Apply(product.Id, [
            new StockChange([], "", stockChanged ? dto.StockQuantity!.Value : 0, stockChanged,
                InventoryMovementType.Import, source) { ReservedQuantity = reservedChanged ? dto.ReservedQuantity : null }
        ]);
    }

    private static string Key(ProductDto dto)
    {
        return !string.IsNullOrEmpty(dto.Name) ? dto.Name : !string.IsNullOrEmpty(dto.Sku) ? dto.Sku : dto.Id ?? "";
    }

    /// <summary>Ids that do not exist are skipped (categories, collections) or cleared (brand); say so</summary>
    private async Task<References> ResolveReferences(ProductDto dto, List<string> warnings)
    {
        var brandMissing = !string.IsNullOrEmpty(dto.BrandId) && await _brandService.GetBrandById(dto.BrandId) == null;
        if (brandMissing)
            warnings.Add($"BrandId '{dto.BrandId}' was not found and was cleared.");

        var categoryIds = new List<string>();
        foreach (var id in SplitIds(dto.CategoryIds))
            if (await _categoryService.GetCategoryById(id) == null)
                warnings.Add($"Category id '{id}' was not found and was skipped.");
            else
                categoryIds.Add(id);

        var collectionIds = new List<string>();
        foreach (var id in SplitIds(dto.CollectionIds))
            if (await _collectionService.GetCollectionById(id) == null)
                warnings.Add($"Collection id '{id}' was not found and was skipped.");
            else
                collectionIds.Add(id);

        return new References(brandMissing, categoryIds, collectionIds);
    }

    private static IEnumerable<string> SplitIds(string? ids)
    {
        return string.IsNullOrEmpty(ids)
            ? []
            : ids.Split([';'], StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim());
    }

    private async Task UpdateProductData(ProductDto productDto, Product product, bool isNew,
        References references, List<DownloadedImage> images)
    {
        await UpdateProductDataLayout(product);
        await UpdateProductDataDeliveryDate(product);
        await UpdateProductDataTaxCategory(product);
        await UpdateProductDataWarehouse(product);
        await UpdateProductDataUnit(product);
        await UpdateProductDataBrand(productDto, product, references);

        //search engine name
        var seName = product.SeName ?? product.Name;
        seName = await _seNameService.ValidateSeName(product, seName, product.Name, true);
        await _slugService.SaveSlug(product, seName, "");
        product.SeName = seName;
        //UpdateProduct also works out LowStock
        await _productService.UpdateProduct(product);

        await PrepareProductCategories(product, references.CategoryIds);
        await PrepareProductCollections(product, references.CollectionIds);

        //pictures
        await PrepareProductPictures(product, isNew, images);
    }

    private async Task UpdateProductDataLayout(Product product)
    {
        if (string.IsNullOrEmpty(product.ProductLayoutId))
        {
            product.ProductLayoutId = (await _productLayoutService.GetAllProductLayouts()).FirstOrDefault()?.Id;
        }
        else
        {
            var layout = await _productLayoutService.GetProductLayoutById(product.ProductLayoutId);
            if (layout == null)
                product.ProductLayoutId = (await _productLayoutService.GetAllProductLayouts()).FirstOrDefault()?.Id;
        }
    }

    private async Task UpdateProductDataDeliveryDate(Product product)
    {
        if (string.IsNullOrEmpty(product.DeliveryDateId)) return;
        var deliveryDate = await _deliveryDateService.GetDeliveryDateById(product.DeliveryDateId);
        if (deliveryDate == null)
            product.DeliveryDateId = "";
    }

    private async Task UpdateProductDataTaxCategory(Product product)
    {
        if (string.IsNullOrEmpty(product.TaxCategoryId)) return;
        var taxCategory = await _taxService.GetTaxCategoryById(product.TaxCategoryId);
        if (taxCategory == null)
            product.TaxCategoryId = "";
    }

    private async Task UpdateProductDataWarehouse(Product product)
    {
        if (string.IsNullOrEmpty(product.WarehouseId)) return;
        var warehouse = await _warehouseService.GetWarehouseById(product.WarehouseId);
        if (warehouse == null)
            product.WarehouseId = "";
    }

    private async Task UpdateProductDataUnit(Product product)
    {
        if (string.IsNullOrEmpty(product.UnitId)) return;
        var unit = await _measureService.GetMeasureUnitById(product.UnitId);
        if (unit == null)
            product.UnitId = "";
    }

    private async Task UpdateProductDataBrand(ProductDto productDto, Product product, References references)
    {
        if (string.IsNullOrEmpty(product.BrandId)) return;
        //the row's own brand was looked up already; only a stored one it did not replace is read here
        var missing = product.BrandId == productDto.BrandId
            ? references.BrandMissing
            : await _brandService.GetBrandById(product.BrandId) == null;
        if (missing)
            product.BrandId = "";
    }

    /// <param name="categoryIds">Ids already known to exist</param>
    private async Task PrepareProductCategories(Product product, List<string> categoryIds)
    {
        foreach (var id in categoryIds)
        {
            if (product.ProductCategories.FirstOrDefault(x => x.CategoryId == id) != null) continue;
            var productCategory = new ProductCategory {
                CategoryId = id,
                IsFeaturedProduct = false,
                DisplayOrder = 1
            };
            await _productCategoryService.InsertProductCategory(productCategory, product.Id);
        }
    }

    /// <param name="collectionIds">Ids already known to exist</param>
    private async Task PrepareProductCollections(Product product, List<string> collectionIds)
    {
        foreach (var id in collectionIds)
        {
            if (product.ProductCollections.FirstOrDefault(x => x.CollectionId == id) != null) continue;
            var productCollection = new ProductCollection {
                CollectionId = id,
                IsFeaturedProduct = false,
                DisplayOrder = 1
            };
            await _productCollectionService.InsertProductCollection(productCollection, product.Id);
        }
    }

    private async Task<List<DownloadedImage>> DownloadProductPictures(ProductDto productDto, PictureBudget? budget,
        List<string> warnings, CancellationToken cancellationToken)
    {
        //PictureUrls, when sent, replaces Picture1..3
        IEnumerable<string?> urls = productDto.PictureUrls is { Count: > 0 }
            ? (IEnumerable<string?>)productDto.PictureUrls
            : new string?[] { productDto.Picture1, productDto.Picture2, productDto.Picture3 };

        var images = new List<DownloadedImage>();
        foreach (var pictureUrl in urls)
        {
            if (string.IsNullOrEmpty(pictureUrl))
                continue;

            if (budget is { Downloads: >= MaxPictureDownloadsPerBatch })
            {
                warnings.Add($"Picture '{pictureUrl}' was not downloaded: picture limit for one batch reached.");
                continue;
            }

            if (budget != null) budget.Downloads++;
            var image = await _downloadImage(pictureUrl, cancellationToken);
            if (image == null)
                warnings.Add($"Picture '{pictureUrl}' could not be downloaded.");
            else
                images.Add(image);
        }

        return images;
    }

    private async Task PrepareProductPictures(Product product, bool isNew, List<DownloadedImage> images)
    {
        foreach (var image in images)
        {
            //the same content as one of the product's pictures
            if (!isNew && await AnyStored(product.ProductPictures, image))
                continue;

            var picture = await _pictureService.InsertPicture(image.Binary, image.MimeType,
                _pictureService.GetPictureSeName(product.Name), "", "", false,
                Reference.Product, product.Id);
            var productPicture = new ProductPicture {
                PictureId = picture.Id,
                DisplayOrder = 1
            };
            await _productService.InsertProductPicture(productPicture, product.Id);
        }
    }

    private async Task<bool> AnyStored(IEnumerable<ProductPicture> productPictures, DownloadedImage image)
    {
        foreach (var productPicture in productPictures)
            if (await ImportPictures.IsStored(_pictureService, productPicture.PictureId, image))
                return true;
        return false;
    }

    private static bool ValidProduct(Product product)
    {
        return !string.IsNullOrEmpty(product.Name);
    }
}