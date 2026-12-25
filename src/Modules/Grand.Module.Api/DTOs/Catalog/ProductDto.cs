using Grand.Infrastructure.Validators;
using Grand.Module.Api.Models;
using Grand.Domain.Catalog;

namespace Grand.Module.Api.DTOs.Catalog;

public class ProductDto : BaseApiEntityModel
{
    public ProductType ProductTypeId { get; set; }
    public string? ParentGroupedProductId { get; set; }
    public bool VisibleIndividually { get; set; }
    public string? Name { get; set; }
    public string? SeName { get; set; }
    [SanitizeHtml]
    public string? ShortDescription { get; set; }
    [SanitizeHtml]
    public string? FullDescription { get; set; }
    [NoHtml]
    public string? SafetyInformation { get; set; }
    [NoHtml]
    public string? AdminComment { get; set; }
    public string? ProductLayoutId { get; set; }
    public string? BrandId { get; set; }
    public string? VendorId { get; set; }
    public bool ShowOnHomePage { get; set; }
    [NoHtml]
    public string? MetaKeywords { get; set; }
    [NoHtml]
    public string? MetaDescription { get; set; }
    [NoHtml]
    public string? MetaTitle { get; set; }
    public bool AllowCustomerReviews { get; set; }
    public int ApprovedRatingSum { get; set; }
    public int NotApprovedRatingSum { get; set; }
    public int ApprovedTotalReviews { get; set; }
    public int NotApprovedTotalReviews { get; set; }
    public string? ExternalId { get; set; }
    public string? Sku { get; set; }
    public string? Mpn { get; set; }
    public string? Gtin { get; set; }
    public bool IsGiftVoucher { get; set; }
    public GiftVoucherType GiftVoucherTypeId { get; set; }
    public double? OverGiftAmount { get; set; }
    public bool RequireOtherProducts { get; set; }
    public string? RequiredProductIds { get; set; }
    public bool AutoAddRequiredProducts { get; set; }
    public bool IsDownload { get; set; }
    public string? DownloadId { get; set; }
    public bool UnlimitedDownloads { get; set; }
    public DownloadActivationType DownloadActivationTypeId { get; set; }
    public int MaxNumberOfDownloads { get; set; }
    public int? DownloadExpirationDays { get; set; }
    public bool HasSampleDownload { get; set; }
    public string? SampleDownloadId { get; set; }
    public bool HasUserAgreement { get; set; }
    [SanitizeHtml]
    public string? UserAgreementText { get; set; }
    public bool IsRecurring { get; set; }
    public int RecurringCycleLength { get; set; }
    public int RecurringTotalCycles { get; set; }
    public RecurringCyclePeriod RecurringCyclePeriodId { get; set; }
    public bool IncBothDate { get; set; }
    public int Interval { get; set; }
    public IntervalUnit IntervalUnitId { get; set; }
    public int ReservationMinimumDays { get; set; }
    public int ReservationMaximumDays { get; set; }
    public int ReservationLeadTimeHours { get; set; }
    public int ReservationHorizonDays { get; set; }
    public bool IsShipEnabled { get; set; }
    public bool IsFreeShipping { get; set; }
    public bool ShipSeparately { get; set; }
    public double AdditionalShippingCharge { get; set; }
    public string? DeliveryDateId { get; set; }
    public bool IsTaxExempt { get; set; }
    public string? TaxCategoryId { get; set; }
    public bool IsTele { get; set; }
    public bool UseMultipleWarehouses { get; set; }
    public string? WarehouseId { get; set; }
    public int StockQuantity { get; set; }
    public int ReservedQuantity { get; set; }
    public ManageInventoryMethod ManageInventoryMethodId { get; set; }
    public bool StockAvailability { get; set; }
    public bool DisplayStockQuantity { get; set; }
    public int MinStockQuantity { get; set; }
    public bool LowStock { get; set; }
    public LowStockActivity LowStockActivityId { get; set; }
    public int NotifyAdminForQuantityBelow { get; set; }
    public BackorderMode BackorderModeId { get; set; }
    public bool AllowOutOfStockSubscriptions { get; set; }
    public int OrderMinimumQuantity { get; set; }
    public int OrderMaximumQuantity { get; set; }
    public string? AllowedQuantities { get; set; }
    public bool NotReturnable { get; set; }
    public bool DisableBuyButton { get; set; }
    public bool DisableWishlistButton { get; set; }
    public bool AvailableForPreOrder { get; set; }
    public DateTime? PreOrderDateTimeUtc { get; set; }
    public bool CallForPrice { get; set; }
    public double Price { get; set; }
    public double OldPrice { get; set; }
    public double CatalogPrice { get; set; }
    public double ProductCost { get; set; }
    public bool EnteredPrice { get; set; }
    public double MinEnteredPrice { get; set; }
    public double MaxEnteredPrice { get; set; }
    public bool BasepriceEnabled { get; set; }
    public double BasepriceAmount { get; set; }
    public string? BasepriceUnitId { get; set; }
    public double BasepriceBaseAmount { get; set; }
    public string? BasepriceBaseUnitId { get; set; }
    public string? UnitId { get; set; }
    public bool MarkAsNew { get; set; }
    public DateTime? MarkAsNewStartDateTimeUtc { get; set; }
    public DateTime? MarkAsNewEndDateTimeUtc { get; set; }
    public double Weight { get; set; }
    public double Length { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public DateTime? AvailableStartDateTimeUtc { get; set; }
    public DateTime? AvailableEndDateTimeUtc { get; set; }
    public double StartPrice { get; set; }
    public bool AuctionEnded { get; set; }
    public int DisplayOrder { get; set; }
    public int DisplayOrderCategory { get; set; }
    public int DisplayOrderBrand { get; set; }
    public int DisplayOrderCollection { get; set; }
    public bool Published { get; set; }
    public int Sold { get; set; }
    public long Viewed { get; set; }
    public int OnSale { get; set; }
    public string? Flag { get; set; }
    public IList<ProductCategoryDto> ProductCategories { get; set; } = new List<ProductCategoryDto>();
    public IList<ProductCollectionDto> ProductCollections { get; set; } = new List<ProductCollectionDto>();
    public IList<ProductPictureDto> ProductPictures { get; set; } = new List<ProductPictureDto>();

    public IList<ProductSpecificationAttributeDto> ProductSpecificationAttributes { get; set; } =
        new List<ProductSpecificationAttributeDto>();

    public IList<ProductTierPriceDto> TierPrices { get; set; } = new List<ProductTierPriceDto>();

    public IList<ProductWarehouseInventoryDto> ProductWarehouseInventory { get; set; } =
        new List<ProductWarehouseInventoryDto>();

    public IList<ProductAttributeMappingDto> ProductAttributeMappings { get; set; } =
        new List<ProductAttributeMappingDto>();

    public IList<ProductAttributeCombinationDto> ProductAttributeCombinations { get; set; } =
        new List<ProductAttributeCombinationDto>();

    public IList<string> ProductTags { get; set; } = new List<string>();
    public IList<string> AppliedDiscounts { get; set; } = new List<string>();
}