using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Grand.Business.Core.Interfaces.Catalog.Brands;
using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Catalog.Directory;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Seo;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Media;
using Grand.Domain.Discounts;
using Grand.Domain.Seo;
using Grand.Domain.Shipping;
using Grand.Domain.Stores;
using Grand.Domain.Tax;
using Grand.Domain.Vendors;
using Grand.Infrastructure;
using Grand.Business.Core.Interfaces.Catalog.Inventory;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Infrastructure.Mapper;
using Grand.Mapping;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Mapper;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Services;
using Grand.Web.Common.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Assert = Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace Grand.Web.Admin.Tests.Services;

[TestClass]
public class ProductViewModelServiceTests
{
    private const string StaffStoreId = "staffStoreId";

    private Mock<IDiscountService> _discountServiceMock;
    private Mock<IEnumTranslationService> _enumTranslationServiceMock;
    private Mock<IMeasureService> _measureServiceMock;
    private Mock<IProductService> _productServiceMock;
    private ProductViewModelService _productViewModelService;
    private Mock<IAdminDataScope<Product>> _scopeMock;
    private Mock<IStoreService> _storeServiceMock;
    private Mock<ITaxCategoryService> _taxCategoryServiceMock;
    private Mock<IRequestTranslationService> _translationServiceMock;
    private Mock<IWarehouseService> _warehouseServiceMock;
    private Mock<IStockMovementService> _stockMovementServiceMock;
    private Mock<ISettingService> _settingServiceMock;

    public ProductViewModelServiceTests()
    {
        var mapperConfig = new MapperConfiguration(cfg => { cfg.AddProfile<ProductProfile>(); });
        AutoMapperConfig.Init(mapperConfig);

        _discountServiceMock = new Mock<IDiscountService>();
        _enumTranslationServiceMock = new Mock<IEnumTranslationService>();
        _measureServiceMock = new Mock<IMeasureService>();
        _productServiceMock = new Mock<IProductService>();
        _storeServiceMock = new Mock<IStoreService>();
        _taxCategoryServiceMock = new Mock<ITaxCategoryService>();
        _translationServiceMock = new Mock<IRequestTranslationService>();
        _warehouseServiceMock = new Mock<IWarehouseService>();

        _translationServiceMock.Setup(t => t.GetResource(It.IsAny<string>())).Returns("resource");
        _stockMovementServiceMock = new Mock<IStockMovementService>();
        _settingServiceMock = new Mock<ISettingService>();
        StockChangesOnlyThroughDocuments(false);

        var workContextMock = new Mock<IWorkContext>();
        workContextMock.Setup(w => w.CurrentCustomer)
            .Returns(new Customer { Id = "staff", StaffStoreId = StaffStoreId });
        var contextAccessorMock = new Mock<IContextAccessor>();
        contextAccessorMock.Setup(c => c.WorkContext).Returns(workContextMock.Object);

        var currencyServiceMock = new Mock<ICurrencyService>();
        currencyServiceMock.Setup(c => c.GetCurrencyById(It.IsAny<string>())).ReturnsAsync((Currency?)null);
        currencyServiceMock.Setup(c => c.GetAllCurrencies(It.IsAny<bool>(), It.IsAny<string>())).ReturnsAsync(new List<Currency>());
        _measureServiceMock.Setup(m => m.GetMeasureWeightById(It.IsAny<string>())).ReturnsAsync((MeasureWeight?)null);
        _measureServiceMock.Setup(m => m.GetMeasureDimensionById(It.IsAny<string>()))
            .ReturnsAsync((MeasureDimension?)null);
        _measureServiceMock.Setup(m => m.GetAllMeasureWeights()).ReturnsAsync(new List<MeasureWeight>());
        _measureServiceMock.Setup(m => m.GetAllMeasureUnits()).ReturnsAsync(new List<MeasureUnit>());

        var productLayoutServiceMock = new Mock<IProductLayoutService>();
        productLayoutServiceMock.Setup(p => p.GetAllProductLayouts()).ReturnsAsync(new List<ProductLayout>());

        var deliveryDateServiceMock = new Mock<IDeliveryDateService>();
        deliveryDateServiceMock
            .Setup(d => d.GetAllDeliveryDates(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<DeliveryDate>());

        _warehouseServiceMock
            .Setup(w => w.GetAllWarehouses(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<Warehouse>());

        _taxCategoryServiceMock.Setup(t => t.GetAllTaxCategories(It.IsAny<string>()))
            .ReturnsAsync(new List<TaxCategory>());

        _discountServiceMock.Setup(d => d.GetDiscountsQuery(It.IsAny<DiscountType?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new List<Discount>());

        _storeServiceMock.Setup(s => s.GetAllStores()).ReturnsAsync(new List<Store>());

        _enumTranslationServiceMock
            .Setup(e => e.ToSelectList(It.IsAny<ProductType>(), It.IsAny<bool>(), It.IsAny<int[]>()))
            .Returns(new SelectList(Enumerable.Empty<SelectListItem>()));

        // Default: Admin's Global scope - no default store/vendor, homepage option and store dropdown both show.
        _scopeMock = new Mock<IAdminDataScope<Product>>();
        _scopeMock.Setup(s => s.DefaultStoreId).Returns((string?)null);
        _scopeMock.Setup(s => s.ResourceKeyPrefix).Returns("Admin");
        _scopeMock.Setup(s => s.ShowStoreSelector).Returns(true);
        _scopeMock.Setup(s => s.DefaultVendorId).Returns((string?)null);
        _scopeMock.Setup(s => s.CanFeatureOnHomepage).Returns(true);

        _productViewModelService = new ProductViewModelService(
            _productServiceMock.Object,
            new Mock<IPictureService>().Object,
            new Mock<IProductAttributeService> { DefaultValue = DefaultValue.Mock }.Object,
            _productTagServiceMock.Object,
            currencyServiceMock.Object,
            _measureServiceMock.Object,
            new Mock<IDateTimeService>().Object,
            new Mock<IBrandService>().Object,
            new Mock<ICategoryService>().Object,
            _translationServiceMock.Object,
            productLayoutServiceMock.Object,
            contextAccessorMock.Object,
            _warehouseServiceMock.Object,
            deliveryDateServiceMock.Object,
            _taxCategoryServiceMock.Object,
            _discountServiceMock.Object,
            new Mock<ICustomerService>().Object,
            _storeServiceMock.Object,
            _downloadServiceMock.Object,
            new Mock<IStockQuantityService>().Object,
            new CurrencySettings(),
            new MeasureSettings(),
            new TaxSettings(),
            new SeoSettings(),
            new Mock<ISeNameService>().Object,
            _enumTranslationServiceMock.Object,
            _scopeMock.Object,
            _stockMovementServiceMock.Object,
            _settingServiceMock.Object,
            _productUnitServiceMock.Object,
            _locationServiceMock.Object,
            _productReservationServiceMock.Object);
        _locationServiceMock.Setup(x => x.GetLocationsByIds(It.IsAny<IList<string>>()))
            .ReturnsAsync(new List<WarehouseLocation>());
    }

    private readonly Mock<IProductUnitService> _productUnitServiceMock = new();
    private readonly Mock<IDownloadService> _downloadServiceMock = new();
    private readonly Mock<IProductTagService> _productTagServiceMock = new();
    private readonly Mock<IWarehouseLocationService> _locationServiceMock = new();
    private readonly Mock<IProductReservationService> _productReservationServiceMock = new();

    [TestMethod]
    public async Task PrepareProductModel_StoreScope_UnitsOfOwnWarehousesOnly()
    {
        //a product the store shares with another store
        _scopeMock.Setup(s => s.DefaultStoreId).Returns("store1");
        _warehouseServiceMock
            .Setup(w => w.GetAllWarehouses(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<Warehouse>(new List<Warehouse> {
                new() { Id = "w1", StoreId = "store1", Name = "Own" },
                new() { Id = "w2", StoreId = "store2", Name = "Other" }
            }, 0, 10));
        _warehouseServiceMock.Setup(w => w.GetWarehouseById("w1"))
            .ReturnsAsync(new Warehouse { Id = "w1", StoreId = "store1", Name = "Own" });
        var product = new Product {
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock, UseMultipleWarehouses = true,
            InventoryTrackingModeId = InventoryTrackingMode.SerialNumber
        };
        _productUnitServiceMock.Setup(x => x.Buckets(product)).ReturnsAsync(new List<UnitBucketView> {
            new("", [], "w1", 1, 0), new("", [], "w2", 1, 0)
        });
        _productUnitServiceMock.Setup(x => x.SearchSerialNumbers(It.Is<UnitSearch>(s => s.StoreId == "store1"),
                It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<ProductSerialNumber>(new List<ProductSerialNumber> {
                new() { Id = "sn1", Number = "A1", WarehouseId = "w1", CombinationId = "" }
            }, 0, 10));

        var model = new ProductModel();
        await _productViewModelService.PrepareProductModel(model, product, false, true);

        var bucket = model.UnitBuckets.Single();
        Assert.AreEqual("Own", bucket.Warehouse);
        CollectionAssert.AreEqual(new[] { "A1" }, bucket.Units.Select(x => x.Number).ToArray());
    }

    [TestMethod]
    public async Task TrackingChangeRefused_UnitsAssigned_MessageWithQuantity()
    {
        var product = new Product {
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock,
            InventoryTrackingModeId = InventoryTrackingMode.SerialNumber
        };
        var model = new ProductModel {
            Id = product.Id, ManageInventoryMethodId = (int)ManageInventoryMethod.ManageStock,
            InventoryTrackingModeId = InventoryTrackingMode.None
        };
        _productUnitServiceMock.Setup(x => x.TrackingChangeRefused(product, It.Is<Product>(p =>
                p.InventoryTrackingModeId == InventoryTrackingMode.None)))
            .ReturnsAsync(UnitErrors.UnitsAssigned);
        _productUnitServiceMock.Setup(x => x.AssignedQuantity(product.Id, null)).ReturnsAsync(4);
        _translationServiceMock.Setup(x => x.GetResource(UnitErrors.UnitsAssigned)).Returns("assigned: {0}");

        Assert.AreEqual("assigned: 4", await _productViewModelService.TrackingChangeRefused(product, model));
    }

    [TestMethod]
    public async Task TrackingChangeRefused_Allowed_Null()
    {
        var product = new Product { ManageInventoryMethodId = ManageInventoryMethod.ManageStock };
        var model = new ProductModel { ManageInventoryMethodId = (int)ManageInventoryMethod.ManageStock };

        Assert.IsNull(await _productViewModelService.TrackingChangeRefused(product, model));
    }

    [TestMethod]
    public async Task IntervalUnitChangeRefused_SlotsOfTheOtherKind_Message()
    {
        var product = new Product { IntervalUnitId = IntervalUnit.Day };
        var model = new ProductModel { IntervalUnitId = (int)IntervalUnit.Hour };
        _scopeMock.Setup(s => s.ResourceKeyPrefix).Returns("Admin");
        _productReservationServiceMock.Setup(x => x.IntervalUnitChangeRefused(product, IntervalUnit.Hour))
            .ReturnsAsync(true);
        _translationServiceMock.Setup(x => x.GetResource("Admin.Catalog.Products.Calendar.CannotChangeInterval"))
            .Returns("cannot change");

        Assert.AreEqual("cannot change", await _productViewModelService.IntervalUnitChangeRefused(product, model));
    }

    [TestMethod]
    public async Task IntervalUnitChangeRefused_Allowed_Null()
    {
        var product = new Product { IntervalUnitId = IntervalUnit.Day };
        var model = new ProductModel { IntervalUnitId = (int)IntervalUnit.Day };

        Assert.IsNull(await _productViewModelService.IntervalUnitChangeRefused(product, model));
    }

    private void StockChangesOnlyThroughDocuments(bool value) =>
        _settingServiceMock.Setup(x => x.LoadSetting<InventorySettings>(It.IsAny<string>()))
            .ReturnsAsync(new InventorySettings { StockChangesOnlyThroughDocuments = value });

    private static (Product, ProductModel) SingleWarehouseProduct(int stored, int posted, int original)
    {
        var product = new Product
            { Name = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = stored };
        var model = new ProductModel {
            Id = product.Id, Name = "p", ManageInventoryMethodId = (int)ManageInventoryMethod.ManageStock,
            StockQuantity = posted, OriginalStockQuantity = original
        };
        return (product, model);
    }

    private Download StoredDownload(string id, string referenceId)
    {
        var download = new Download { Id = id, DownloadType = DownloadType.Product, ReferenceId = referenceId };
        _downloadServiceMock.Setup(d => d.GetDownloadById(id, false)).ReturnsAsync(download);
        return download;
    }

    [TestMethod]
    public async Task UpdateProductModel_ForeignDownloadIds_KeepsTheStoredOnesAndDeletesNothing()
    {
        var (product, model) = SingleWarehouseProduct(5, 5, 5);
        product.DownloadId = "own";
        product.SampleDownloadId = "ownSample";
        StoredDownload("own", product.Id);
        StoredDownload("ownSample", product.Id);
        StoredDownload("foreign", "otherProduct");
        StoredDownload("foreignSample", "otherProduct");
        model.DownloadId = "foreign";
        model.SampleDownloadId = "foreignSample";

        await _productViewModelService.UpdateProductModel(product, model);

        Assert.AreEqual("own", product.DownloadId);
        Assert.AreEqual("ownSample", product.SampleDownloadId);
        _downloadServiceMock.Verify(d => d.DeleteDownload(It.IsAny<Download>()), Times.Never);
    }

    [TestMethod]
    public async Task UpdateProductModel_ClearedDownloads_DeletesTheProductsOwn()
    {
        var (product, model) = SingleWarehouseProduct(5, 5, 5);
        product.DownloadId = "own";
        product.SampleDownloadId = "ownSample";
        var own = StoredDownload("own", product.Id);
        var ownSample = StoredDownload("ownSample", product.Id);
        model.DownloadId = "";
        model.SampleDownloadId = "";

        await _productViewModelService.UpdateProductModel(product, model);

        _downloadServiceMock.Verify(d => d.DeleteDownload(own), Times.Once);
        _downloadServiceMock.Verify(d => d.DeleteDownload(ownSample), Times.Once);
    }

    [TestMethod]
    public async Task UpdateProductModel_ClearedDownloadOfAnotherRecord_IsNotDeleted()
    {
        var (product, model) = SingleWarehouseProduct(5, 5, 5);
        product.DownloadId = "foreign";
        product.SampleDownloadId = "foreignSample";
        StoredDownload("foreign", "otherProduct");
        StoredDownload("foreignSample", "otherProduct");
        model.DownloadId = "";
        model.SampleDownloadId = "";

        await _productViewModelService.UpdateProductModel(product, model);

        _downloadServiceMock.Verify(d => d.DeleteDownload(It.IsAny<Download>()), Times.Never);
    }

    [TestMethod]
    public async Task UpdateProductModel_ReplacedWithOwnUpload_TakesItAndDeletesTheOldOne()
    {
        var (product, model) = SingleWarehouseProduct(5, 5, 5);
        product.DownloadId = "old";
        var old = StoredDownload("old", product.Id);
        StoredDownload("new", product.Id);
        model.DownloadId = "new";

        await _productViewModelService.UpdateProductModel(product, model);

        Assert.AreEqual("new", product.DownloadId);
        _downloadServiceMock.Verify(d => d.DeleteDownload(old), Times.Once);
    }

    [TestMethod]
    public async Task InsertProductModel_PostedDownloadIds_AreNotTaken()
    {
        var model = new ProductModel { Name = "p", DownloadId = "foreign", SampleDownloadId = "foreignSample" };

        var product = await _productViewModelService.InsertProductModel(model);

        Assert.IsTrue(string.IsNullOrEmpty(product.DownloadId));
        Assert.IsTrue(string.IsNullOrEmpty(product.SampleDownloadId));
    }

    private static ProductModel ModelWithEveryRestrictedField() => new() {
        Name = "p", Published = true, VendorId = "otherVendor", CustomerGroups = ["group"], Stores = ["store2"],
        ShowOnHomePage = true, BestSeller = true, DisplayOrder = -1000, SelectedDiscountIds = ["d1"],
        IsDownload = true, UnlimitedDownloads = true, MaxNumberOfDownloads = 5, DownloadExpirationDays = 3,
        DownloadActivationTypeId = 1, HasSampleDownload = true, HasUserAgreement = true, UserAgreementText = "text",
        UserFields = [new UserField { Key = "key", Value = "value" }], ProductTags = "tag"
    };

    private void SkuDiscountExists() =>
        _discountServiceMock.Setup(d => d.GetDiscountsQuery(It.IsAny<DiscountType?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new List<Discount> { new() { Id = "d1" } });

    [TestMethod]
    public async Task InsertProductModel_VendorScope_FieldsNotShownGetNewProductValues()
    {
        _scopeMock.Setup(s => s.DefaultVendorId).Returns("vendor1");
        SkuDiscountExists();

        var product = await _productViewModelService.InsertProductModel(ModelWithEveryRestrictedField());

        Assert.AreEqual("vendor1", product.VendorId);
        Assert.IsTrue(product.Published);
        Assert.IsFalse(product.ShowOnHomePage);
        Assert.IsFalse(product.BestSeller);
        Assert.AreEqual(0, product.DisplayOrder);
        Assert.AreEqual(0, product.AppliedDiscounts.Count);
        Assert.AreEqual(0, product.Stores.Count);
        Assert.IsFalse(product.LimitedToStores);
        Assert.AreEqual(0, product.CustomerGroups.Count);
        Assert.IsFalse(product.LimitedToGroups);
        Assert.IsFalse(product.IsDownload);
        Assert.IsFalse(product.UnlimitedDownloads);
        Assert.AreEqual(0, product.MaxNumberOfDownloads);
        Assert.IsNull(product.DownloadExpirationDays);
        Assert.AreEqual(default, product.DownloadActivationTypeId);
        Assert.IsFalse(product.HasSampleDownload);
        Assert.IsFalse(product.HasUserAgreement);
        Assert.IsNull(product.UserAgreementText);
        Assert.AreEqual(0, product.UserFields.Count);
        _productTagServiceMock.Verify(x => x.InsertProductTag(It.IsAny<ProductTag>()), Times.Never);
        _productTagServiceMock.Verify(x => x.AttachProductTag(It.IsAny<ProductTag>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task InsertProductModel_StoreScope_KeepsTheStoreAndIgnoresVendorAndGroups()
    {
        _scopeMock.Setup(s => s.DefaultStoreId).Returns("store1");
        SkuDiscountExists();

        var product = await _productViewModelService.InsertProductModel(ModelWithEveryRestrictedField());

        CollectionAssert.AreEqual(new[] { "store1" }, product.Stores.ToArray());
        Assert.IsTrue(product.LimitedToStores);
        Assert.IsTrue(string.IsNullOrEmpty(product.VendorId));
        Assert.AreEqual(0, product.CustomerGroups.Count);
        //the store form shows these
        Assert.IsTrue(product.ShowOnHomePage);
        Assert.AreEqual(-1000, product.DisplayOrder);
        CollectionAssert.AreEqual(new[] { "d1" }, product.AppliedDiscounts.ToArray());
    }

    [TestMethod]
    public async Task InsertProductModel_GlobalScope_TakesEveryField()
    {
        SkuDiscountExists();

        var product = await _productViewModelService.InsertProductModel(ModelWithEveryRestrictedField());

        Assert.AreEqual("otherVendor", product.VendorId);
        Assert.IsTrue(product.ShowOnHomePage);
        Assert.IsTrue(product.BestSeller);
        Assert.AreEqual(-1000, product.DisplayOrder);
        CollectionAssert.AreEqual(new[] { "d1" }, product.AppliedDiscounts.ToArray());
        CollectionAssert.AreEqual(new[] { "store2" }, product.Stores.ToArray());
        CollectionAssert.AreEqual(new[] { "group" }, product.CustomerGroups.ToArray());
        _productTagServiceMock.Verify(x => x.InsertProductTag(It.IsAny<ProductTag>()), Times.Once);
    }

    [TestMethod]
    public async Task DeleteProduct_DeletesOnlyTheFilesTheProductOwns()
    {
        var product = new Product { DownloadId = "own", SampleDownloadId = "foreign" };
        var own = StoredDownload("own", product.Id);
        StoredDownload("foreign", "otherProduct");

        await _productViewModelService.DeleteProduct(product);

        _downloadServiceMock.Verify(d => d.DeleteDownload(own), Times.Once);
        _downloadServiceMock.Verify(d => d.DeleteDownload(It.IsAny<Download>()), Times.Once);
    }

    [TestMethod]
    public async Task UpdateProductModel_SavesTheInterval()
    {
        var (product, model) = SingleWarehouseProduct(5, 5, 5);
        model.Interval = 2;
        model.IntervalUnitId = (int)IntervalUnit.Hour;

        await _productViewModelService.UpdateProductModel(product, model);

        _productServiceMock.Verify(x => x.UpdateProductField(product, It.IsAny<Expression<Func<Product, int>>>(), 2),
            Times.Once);
        _productServiceMock.Verify(x => x.UpdateProductField(product,
            It.IsAny<Expression<Func<Product, IntervalUnit>>>(), IntervalUnit.Hour), Times.Once);
    }

    [TestMethod]
    public async Task UpdateProductModel_StockChanged_AppliesSetToManualEdit()
    {
        var (product, model) = SingleWarehouseProduct(5, 9, 5);

        await _productViewModelService.UpdateProductModel(product, model);

        _stockMovementServiceMock.Verify(x => x.Apply(product.Id, It.Is<IReadOnlyList<StockChange>>(c =>
            c.Count == 1 && c[0].SetTo && c[0].Quantity == 9 &&
            c[0].MovementType == InventoryMovementType.ManualEdit && c[0].ReservedQuantity == null &&
            c[0].Source.CustomerId == "staff")), Times.Once);
    }

    [TestMethod]
    public async Task UpdateProductModel_StockUntouchedWhileOrderShipped_KeepsOrderChange()
    {
        //the form showed 7; an order took two units before it was saved
        var (product, model) = SingleWarehouseProduct(5, 7, 7);

        await _productViewModelService.UpdateProductModel(product, model);

        _stockMovementServiceMock.Verify(x => x.Apply(It.IsAny<string>(), It.IsAny<IReadOnlyList<StockChange>>()),
            Times.Never);
    }

    [TestMethod]
    public async Task UpdateProductModel_OnlyReservedChanged_KeepsStockAndSetsReserved()
    {
        var (product, model) = SingleWarehouseProduct(5, 7, 7);
        model.ReservedQuantity = 2;

        await _productViewModelService.UpdateProductModel(product, model);

        _stockMovementServiceMock.Verify(x => x.Apply(product.Id, It.Is<IReadOnlyList<StockChange>>(c =>
            c.Count == 1 && !c[0].SetTo && c[0].Quantity == 0 && c[0].ReservedQuantity == 2)), Times.Once);
    }

    [TestMethod]
    public async Task StockChangeRefused_SettingOn_StockChanged_ReturnsError()
    {
        StockChangesOnlyThroughDocuments(true);
        var (_, model) = SingleWarehouseProduct(5, 9, 5);

        Assert.IsNotNull(await _productViewModelService.StockChangeRefused(model));
    }

    [TestMethod]
    public async Task StockChangeRefused_SettingOn_StockUntouched_Allowed()
    {
        StockChangesOnlyThroughDocuments(true);
        var (_, model) = SingleWarehouseProduct(5, 7, 7);

        Assert.IsNull(await _productViewModelService.StockChangeRefused(model));
    }

    [TestMethod]
    public async Task StockChangeRefused_SettingOn_StockedWarehouseUnticked_ReturnsError()
    {
        StockChangesOnlyThroughDocuments(true);
        var (_, model) = SingleWarehouseProduct(0, 0, 0);
        model.ProductWarehouseInventoryModels.Add(new ProductModel.ProductWarehouseInventoryModel
            { WarehouseId = "w1", WarehouseUsed = false, StockQuantity = 4, OriginalStockQuantity = 4 });

        Assert.IsNotNull(await _productViewModelService.StockChangeRefused(model));
    }

    [TestMethod]
    public async Task StockChangeRefused_TrackedProduct_SettingOff_ChangedStock_ReturnsMessage()
    {
        StockChangesOnlyThroughDocuments(false);
        var (_, model) = SingleWarehouseProduct(5, 9, 5);
        model.InventoryTrackingModeId = InventoryTrackingMode.SerialNumber;

        Assert.IsNotNull(await _productViewModelService.StockChangeRefused(model));
    }

    [TestMethod]
    public async Task StockChangeRefused_StoredTrackedSwitchedOff_ChangedStock_ReturnsMessage()
    {
        StockChangesOnlyThroughDocuments(false);
        var (product, model) = SingleWarehouseProduct(5, 9, 5);
        product.InventoryTrackingModeId = InventoryTrackingMode.Batch;
        _productServiceMock.Setup(x => x.GetProductById(model.Id, It.IsAny<bool>())).ReturnsAsync(product);

        Assert.IsNotNull(await _productViewModelService.StockChangeRefused(model));
    }

    [TestMethod]
    public async Task StockChangeRefused_NewTrackedProductWithStock_ReturnsMessage()
    {
        StockChangesOnlyThroughDocuments(false);
        var model = new ProductModel {
            Name = "p", ManageInventoryMethodId = (int)ManageInventoryMethod.ManageStock, StockQuantity = 3,
            InventoryTrackingModeId = InventoryTrackingMode.Batch
        };

        Assert.IsNotNull(await _productViewModelService.StockChangeRefused(model));
    }

    [TestMethod]
    public async Task UpdateBulkEdit_TrackedProduct_StockIgnored()
    {
        StockChangesOnlyThroughDocuments(false);
        var product = new Product {
            Name = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 5,
            InventoryTrackingModeId = InventoryTrackingMode.SerialNumber
        };
        _productServiceMock.Setup(x => x.GetProductById(product.Id, true)).ReturnsAsync(product);

        await _productViewModelService.UpdateBulkEdit([
            new BulkEditProductModel {
                Id = product.Id, Name = "p", StockQuantity = 9,
                ManageInventoryMethodId = (int)ManageInventoryMethod.ManageStock
            }
        ]);

        _stockMovementServiceMock.Verify(x => x.Apply(It.IsAny<string>(), It.IsAny<IReadOnlyList<StockChange>>()),
            Times.Never);
    }

    [TestMethod]
    public async Task StockChangeRefused_SettingOff_Allowed()
    {
        var (_, model) = SingleWarehouseProduct(5, 9, 5);

        Assert.IsNull(await _productViewModelService.StockChangeRefused(model));
    }

    private void ExternalWarehouse(string id)
    {
        _warehouseServiceMock
            .Setup(w => w.GetAllWarehouses(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<Warehouse>([new Warehouse { Id = id, ExternallyManaged = true }], 0, 10));
        _translationServiceMock.Setup(t => t.GetResource("Admin.Catalog.Products.StockChangesThroughExternalSystem"))
            .Returns("external");
    }

    [TestMethod]
    public async Task StockChangeRefused_ProductInExternalWarehouse_ChangedStock_ReturnsExternalMessage()
    {
        StockChangesOnlyThroughDocuments(false);
        ExternalWarehouse("x");
        var (product, model) = SingleWarehouseProduct(5, 9, 5);
        product.WarehouseId = model.WarehouseId = "x";
        _productServiceMock.Setup(x => x.GetProductById(model.Id, It.IsAny<bool>())).ReturnsAsync(product);

        Assert.AreEqual("external", await _productViewModelService.StockChangeRefused(model));
    }

    [TestMethod]
    public async Task StockChangeRefused_ProductInExternalWarehouse_UnchangedStock_Null()
    {
        StockChangesOnlyThroughDocuments(false);
        ExternalWarehouse("x");
        var (product, model) = SingleWarehouseProduct(5, 5, 5);
        product.WarehouseId = model.WarehouseId = "x";
        _productServiceMock.Setup(x => x.GetProductById(model.Id, It.IsAny<bool>())).ReturnsAsync(product);

        Assert.IsNull(await _productViewModelService.StockChangeRefused(model));
    }

    [TestMethod]
    public async Task StockChangeRefused_FormMovesProductIntoExternalWarehouse_ChangedStock_ReturnsExternalMessage()
    {
        StockChangesOnlyThroughDocuments(false);
        ExternalWarehouse("x");
        var (product, model) = SingleWarehouseProduct(5, 9, 5);
        product.WarehouseId = "own";
        model.WarehouseId = "x";
        _productServiceMock.Setup(x => x.GetProductById(model.Id, It.IsAny<bool>())).ReturnsAsync(product);

        Assert.AreEqual("external", await _productViewModelService.StockChangeRefused(model));
    }

    [TestMethod]
    public async Task StockChangeRefused_FormTicksExternalWarehouseRow_ReturnsExternalMessage()
    {
        StockChangesOnlyThroughDocuments(false);
        ExternalWarehouse("x");
        var (product, model) = SingleWarehouseProduct(0, 0, 0);
        product.UseMultipleWarehouses = model.UseMultipleWarehouses = true;
        model.ProductWarehouseInventoryModels.Add(new ProductModel.ProductWarehouseInventoryModel
            { WarehouseId = "x", WarehouseUsed = true, StockQuantity = 4, OriginalStockQuantity = 0 });
        _productServiceMock.Setup(x => x.GetProductById(model.Id, It.IsAny<bool>())).ReturnsAsync(product);

        Assert.AreEqual("external", await _productViewModelService.StockChangeRefused(model));
    }

    [TestMethod]
    public async Task PrepareProductModel_ProductInExternalWarehouse_FieldsLocked()
    {
        StockChangesOnlyThroughDocuments(false);
        ExternalWarehouse("x");
        var product = new Product
            { Name = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, WarehouseId = "x" };
        var model = new ProductModel();

        await _productViewModelService.PrepareProductModel(model, product, false, false);

        Assert.IsTrue(model.StockChangesOnlyThroughDocuments);
    }

    [TestMethod]
    public async Task PrepareProductModel_ReservationProduct_CalendarListsFromTheStoresToday()
    {
        StockChangesOnlyThroughDocuments(false);
        //far east of UTC, so the store's today is the date of its own clock
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Pacific/Kiritimati");
        var product = new Product { Name = "p", ProductTypeId = ProductType.Reservation };
        _productReservationServiceMock.Setup(x => x.GetTimeZone(product)).ReturnsAsync(zone);
        var model = new ProductModel();

        await _productViewModelService.PrepareProductModel(model, product, false, false);

        Assert.AreEqual(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone).Date, model.ReservationList.SearchFrom);
    }

    [TestMethod]
    public async Task PrepareProductModel_OtherProduct_NoCalendarFilter()
    {
        StockChangesOnlyThroughDocuments(false);
        var model = new ProductModel();

        await _productViewModelService.PrepareProductModel(model, new Product { Name = "p" }, false, false);

        Assert.IsNull(model.ReservationList.SearchFrom);
        _productReservationServiceMock.Verify(x => x.GetTimeZone(It.IsAny<Product>()), Times.Never);
    }

    [TestMethod]
    public async Task UpdateBulkEdit_ProductInExternalWarehouse_StockIgnored()
    {
        StockChangesOnlyThroughDocuments(false);
        ExternalWarehouse("x");
        var product = new Product {
            Name = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 5,
            WarehouseId = "x"
        };
        _productServiceMock.Setup(x => x.GetProductById(product.Id, true)).ReturnsAsync(product);

        await _productViewModelService.UpdateBulkEdit([
            new BulkEditProductModel {
                Id = product.Id, Name = "p", StockQuantity = 9,
                ManageInventoryMethodId = (int)ManageInventoryMethod.ManageStock
            }
        ]);

        _stockMovementServiceMock.Verify(x => x.Apply(It.IsAny<string>(), It.IsAny<IReadOnlyList<StockChange>>()),
            Times.Never);
    }

    [TestMethod]
    public async Task SaveProductWarehouseInventory_RowChanged_AppliesSetToForThatWarehouse()
    {
        var product = new Product {
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock, UseMultipleWarehouses = true,
            ProductWarehouseInventory = { new ProductWarehouseInventory { WarehouseId = "w1", StockQuantity = 3 } }
        };
        _warehouseServiceMock
            .Setup(w => w.GetAllWarehouses(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<Warehouse>(new List<Warehouse> { new() { Id = "w1" } }, 0, 10));

        await _productViewModelService.SaveProductWarehouseInventory(product, [
            new ProductModel.ProductWarehouseInventoryModel
                { WarehouseId = "w1", WarehouseUsed = true, StockQuantity = 8, OriginalStockQuantity = 3 }
        ]);

        _stockMovementServiceMock.Verify(x => x.Apply(product.Id, It.Is<IReadOnlyList<StockChange>>(c =>
            c.Count == 1 && c[0].WarehouseId == "w1" && c[0].SetTo && c[0].Quantity == 8)), Times.Once);
        _productServiceMock.Verify(x => x.UpdateProductWarehouseInventory(It.IsAny<ProductWarehouseInventory>(),
            It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task InsertProductModel_JournalsInitialStock()
    {
        var journaled = false;
        _stockMovementServiceMock.Setup(x => x.JournalNewProduct(It.IsAny<Product>(),
                InventoryMovementType.ManualEdit, It.IsAny<StockSource>()))
            .Callback(() => journaled = true);
        _productServiceMock.Setup(x => x.InsertProduct(It.IsAny<Product>()))
            .Callback(() => Assert.IsTrue(journaled, "the stock is journaled before the product is inserted"));

        await _productViewModelService.InsertProductModel(new ProductModel
            { Name = "p", ManageInventoryMethodId = (int)ManageInventoryMethod.ManageStock, StockQuantity = 4 });

        _stockMovementServiceMock.Verify(x => x.JournalNewProduct(It.Is<Product>(p => p.StockQuantity == 4),
            InventoryMovementType.ManualEdit, It.IsAny<StockSource>()), Times.Once);
    }

    [TestMethod]
    public async Task PrepareProductModel_UseStaffStoreIdForTaxCategories()
    {
        _taxCategoryServiceMock.Setup(t => t.GetAllTaxCategories(StaffStoreId))
            .ReturnsAsync(new List<TaxCategory> { new() { Id = "taxId", Name = "Standard" } });

        var model = new ProductModel();
        await _productViewModelService.PrepareProductModel(model, null, false, false);

        _taxCategoryServiceMock.Verify(t => t.GetAllTaxCategories(StaffStoreId), Times.Once);
        Assert.IsTrue(model.AvailableTaxCategories.Any(x => x.Value == "taxId"));
    }

    [TestMethod]
    public async Task PrepareProductModel_UseStaffStoreIdForDiscounts()
    {
        var model = new ProductModel();
        await _productViewModelService.PrepareProductModel(model, null, false, false);

        _discountServiceMock.Verify(d => d.GetDiscountsQuery(DiscountType.AssignedToSkus, StaffStoreId,
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task PrepareProductModel_UseModelStoreIdForWarehouses()
    {
        _warehouseServiceMock
            .Setup(w => w.GetAllWarehouses("modelStoreId", It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<Warehouse> { new() { Id = "warehouseId", Name = "Main" } });

        var model = new ProductModel { StoreId = "modelStoreId" };
        await _productViewModelService.PrepareProductModel(model, null, false, false);

        _warehouseServiceMock.Verify(w => w.GetAllWarehouses("modelStoreId", It.IsAny<int>(), It.IsAny<int>()),
            Times.Once);
        Assert.IsTrue(model.AvailableWarehouses.Any(x => x.Value == "warehouseId"));
    }

    [TestMethod]
    public async Task PrepareProductListModel_UseStoreIdForWarehouses()
    {
        _scopeMock.Setup(s => s.DefaultStoreId).Returns(StaffStoreId);
        _warehouseServiceMock
            .Setup(w => w.GetAllWarehouses(StaffStoreId, It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<Warehouse> { new() { Id = "warehouseId", Name = "Main" } });

        var model = await _productViewModelService.PrepareProductListModel();

        _warehouseServiceMock.Verify(w => w.GetAllWarehouses(StaffStoreId, It.IsAny<int>(), It.IsAny<int>()),
            Times.Once);
        Assert.IsTrue(model.AvailableWarehouses.Any(x => x.Value == "warehouseId"));
    }

    [TestMethod]
    public async Task PrepareProductListModel_FilterStoresByStoreId()
    {
        _scopeMock.Setup(s => s.DefaultStoreId).Returns("store1");
        _storeServiceMock.Setup(s => s.GetAllStores()).ReturnsAsync(new List<Store> {
            new() { Id = "store1", Shortcut = "Store 1" },
            new() { Id = "store2", Shortcut = "Store 2" }
        });

        var model = await _productViewModelService.PrepareProductListModel();

        Assert.IsTrue(model.AvailableStores.Any(x => x.Value == "store1"));
        Assert.IsFalse(model.AvailableStores.Any(x => x.Value == "store2"));
    }

    [TestMethod]
    public async Task PrepareProductListModel_GlobalScope_IncludesHomepageOptionAndStoreDropdown()
    {
        // Default Setup() scope: Admin's Global scope (DefaultStoreId null, ShowStoreSelector true).
        _storeServiceMock.Setup(s => s.GetAllStores()).ReturnsAsync(new List<Store> {
            new() { Id = "store1", Shortcut = "Store 1" }
        });

        var model = await _productViewModelService.PrepareProductListModel();

        Assert.IsTrue(model.AvailablePublishedOptions.Any(x => x.Value == "3"),
            "Admin should offer the 'Show on homepage' option.");
        Assert.IsTrue(model.AvailableStores.Any(x => x.Value == "store1"),
            "Admin should offer a store dropdown.");
    }

    [TestMethod]
    public async Task PrepareProductListModel_VendorScope_HidesHomepageOptionAndStoreDropdown()
    {
        _scopeMock.Setup(s => s.DefaultStoreId).Returns((string?)null);
        _scopeMock.Setup(s => s.ResourceKeyPrefix).Returns("Vendor");
        _scopeMock.Setup(s => s.ShowStoreSelector).Returns(false);
        _scopeMock.Setup(s => s.CanFeatureOnHomepage).Returns(false);
        _storeServiceMock.Setup(s => s.GetAllStores()).ReturnsAsync(new List<Store> {
            new() { Id = "store1", Shortcut = "Store 1" }
        });

        var model = await _productViewModelService.PrepareProductListModel();

        Assert.IsFalse(model.AvailablePublishedOptions.Any(x => x.Value == "3"),
            "Vendor can't feature products on the homepage.");
        Assert.IsFalse(model.AvailableStores.Any(),
            "Vendor doesn't pick stores - no dropdown should be populated at all.");
    }

    private void SetupSearchProducts()
    {
        _productServiceMock.Setup(p => p.SearchProducts(
                It.IsAny<CatalogAccess>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<IList<string>>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<ProductType?>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool?>(), It.IsAny<bool?>(),
                It.IsAny<double?>(), It.IsAny<double?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(),
                It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<IList<string>>(), It.IsAny<IList<string>>(),
                It.IsAny<ProductSortingEnum>(), It.IsAny<bool?>()))
            .ReturnsAsync((new PagedList<Product>(), new List<string>()));
    }

    private void VerifySearchProductsCalledWithVendorId(string expectedVendorId)
    {
        _productServiceMock.Verify(p => p.SearchProducts(
            It.IsAny<CatalogAccess>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<IList<string>>(),
            It.IsAny<string>(), It.IsAny<string>(), expectedVendorId, It.IsAny<string>(),
            It.IsAny<ProductType?>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool?>(), It.IsAny<bool?>(),
            It.IsAny<double?>(), It.IsAny<double?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(),
            It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<IList<string>>(), It.IsAny<IList<string>>(),
            It.IsAny<ProductSortingEnum>(), It.IsAny<bool?>()), Times.Once);
    }

    [TestMethod]
    public async Task PrepareBulkEditProductModel_VendorScope_ForcesVendorFilter()
    {
        _scopeMock.Setup(s => s.DefaultVendorId).Returns("vendor1");
        SetupSearchProducts();

        await _productViewModelService.PrepareBulkEditProductModel(new BulkEditListModel(), 1, 10);

        VerifySearchProductsCalledWithVendorId("vendor1");
    }

    [TestMethod]
    public async Task PrepareBulkEditProductModel_GlobalScope_DoesNotFilterByVendor()
    {
        // Default Setup() scope: Admin's Global scope (DefaultVendorId null).
        SetupSearchProducts();

        await _productViewModelService.PrepareBulkEditProductModel(new BulkEditListModel(), 1, 10);

        VerifySearchProductsCalledWithVendorId("");
    }

    [TestMethod]
    public async Task InsertBulkEdit_StoreScope_CreatesSimpleProductInTheStore()
    {
        _scopeMock.Setup(s => s.DefaultStoreId).Returns("store1");
        Product? inserted = null;
        _productServiceMock.Setup(p => p.InsertProduct(It.IsAny<Product>()))
            .Callback<Product>(p =>
            {
                p.Id = "new1";
                inserted = p;
            })
            .Returns(Task.CompletedTask);

        await _productViewModelService.InsertBulkEdit([
            new BulkEditProductModel { Id = "", Name = " Quick one ", Sku = "Q1", Price = 9.5, Published = true },
            new BulkEditProductModel { Id = "", Name = "  " }
        ]);

        _productServiceMock.Verify(p => p.InsertProduct(It.IsAny<Product>()), Times.Once);
        Assert.IsNotNull(inserted);
        Assert.AreEqual("Quick one", inserted.Name);
        Assert.AreEqual("Q1", inserted.Sku);
        Assert.AreEqual(9.5, inserted.Price);
        Assert.AreEqual(ProductType.SimpleProduct, inserted.ProductTypeId);
        Assert.IsTrue(inserted.VisibleIndividually);
        CollectionAssert.AreEqual(new[] { "store1" }, inserted.Stores.ToArray());
    }

    [TestMethod]
    public async Task PrepareProductsModel_VendorScope_OverridesModelVendorId()
    {
        _scopeMock.Setup(s => s.DefaultVendorId).Returns("vendor1");
        SetupSearchProducts();

        var model = new ProductListModel { SearchVendorId = "vendor2" };
        await _productViewModelService.PrepareProductsModel(model, 1, 10);

        VerifySearchProductsCalledWithVendorId("vendor1");
    }

    [TestMethod]
    public async Task PrepareProductsModel_GlobalScope_UsesModelVendorId()
    {
        // Default Setup() scope: Admin's Global scope (DefaultVendorId null).
        SetupSearchProducts();

        var model = new ProductListModel { SearchVendorId = "vendor2" };
        await _productViewModelService.PrepareProductsModel(model, 1, 10);

        VerifySearchProductsCalledWithVendorId("vendor2");
    }

    [TestMethod]
    public async Task PrepareProducts_VendorScope_OverridesModelVendorId()
    {
        _scopeMock.Setup(s => s.DefaultVendorId).Returns("vendor1");
        SetupSearchProducts();

        var model = new ProductListModel { SearchVendorId = "vendor2" };
        await _productViewModelService.PrepareProducts(model);

        VerifySearchProductsCalledWithVendorId("vendor1");
    }

    [TestMethod]
    public async Task InsertProductModel_VendorScope_ForcesVendorId()
    {
        _scopeMock.Setup(s => s.DefaultVendorId).Returns("vendor1");
        var model = new ProductModel { Name = "Test product" };

        var product = await _productViewModelService.InsertProductModel(model);

        Assert.AreEqual("vendor1", product.VendorId,
            "Vendor's original InsertProductModel always set product.VendorId = CurrentVendor.Id - without " +
            "this, a vendor-created product would map whatever (usually blank) VendorId the model carries " +
            "and end up orphaned, inaccessible to the vendor who just created it.");
    }

    [TestMethod]
    public async Task InsertProductModel_GlobalScope_DoesNotForceVendorId()
    {
        // Default Setup() scope: Admin's Global scope (DefaultVendorId null).
        var model = new ProductModel { Name = "Test product", VendorId = "vendor2" };

        var product = await _productViewModelService.InsertProductModel(model);

        Assert.AreEqual("vendor2", product.VendorId,
            "Admin/Store should keep whatever vendor ownership the create form assigns.");
    }

    [TestMethod]
    public async Task UpdateProductModel_VendorScope_ForcesVendorId_PreventsCrossVendorReassignment()
    {
        _scopeMock.Setup(s => s.DefaultVendorId).Returns("vendor1");
        var product = new Product { Id = "p1", VendorId = "vendor1" };
        var model = new ProductModel { Id = "p1", VendorId = "vendor-attacker-supplied" };

        var result = await _productViewModelService.UpdateProductModel(product, model);

        Assert.AreEqual("vendor1", result.VendorId,
            "AdminShared's shared ProductProfile does not ignore ProductModel.VendorId -> Product.VendorId " +
            "(Admin's edit form legitimately reassigns vendor ownership); without re-forcing it after mapping, " +
            "a vendor could reassign their own product to a different vendor id via a tampered VendorId field.");
    }

    [TestMethod]
    public async Task UpdateProductModel_GlobalScope_UsesModelVendorId()
    {
        // Default Setup() scope: Admin's Global scope (DefaultVendorId null).
        var product = new Product { Id = "p1", VendorId = "vendor1" };
        var model = new ProductModel { Id = "p1", VendorId = "vendor2" };

        var result = await _productViewModelService.UpdateProductModel(product, model);

        Assert.AreEqual("vendor2", result.VendorId,
            "Admin should keep being able to reassign a product's vendor ownership via the edit form.");
    }

    /// <summary>
    ///     A saved product with every field filled in: the discount, the tag and the customer group are all "stored"
    /// </summary>
    private Product StoredProduct()
    {
        var product = new Product { Id = "p1" };
        foreach (var property in typeof(Product).GetProperties()
                     .Where(x => x.Name != nameof(Product.Id) && x.SetMethod is { IsPublic: true }))
        {
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (type == typeof(string)) property.SetValue(product, "stored");
            else if (type == typeof(bool)) property.SetValue(product, true);
            else if (type == typeof(DateTime)) property.SetValue(product, new DateTime(2026, 1, 1));
            else if (type.IsEnum) property.SetValue(product, Enum.GetValues(type).GetValue(1));
            else if (type.IsPrimitive) property.SetValue(product, Convert.ChangeType(7, type));
            else if (type == typeof(IList<string>)) property.SetValue(product, new List<string> { "stored" });
        }

        product.AppliedDiscounts.Add("stored");
        product.ProductTags.Add("stored");
        product.UserFields.Add(new UserField { Key = "stored", Value = "stored", StoreId = "" });

        _discountServiceMock.Setup(d => d.GetDiscountsQuery(It.IsAny<DiscountType?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new List<Discount> { new() { Id = "stored" }, new() { Id = "posted" } });
        _productTagServiceMock.Setup(t => t.GetProductTagByName(It.IsAny<string>()))
            .ReturnsAsync((string name) => new ProductTag { Name = name });
        _productTagServiceMock.Setup(t => t.DetachProductTag(It.IsAny<ProductTag>(), product.Id))
            .Callback((ProductTag tag, string _) => product.ProductTags.Remove(tag.Name))
            .Returns(Task.CompletedTask);
        _productTagServiceMock.Setup(t => t.AttachProductTag(It.IsAny<ProductTag>(), product.Id))
            .Callback((ProductTag tag, string _) => product.ProductTags.Add(tag.Name))
            .Returns(Task.CompletedTask);
        return product;
    }

    private static ProductModel PostedModel() => new() {
        Id = "p1", Name = "posted", VendorId = "posted", CustomerGroups = ["posted"], Stores = ["posted"],
        ShowOnHomePage = false, BestSeller = false, DisplayOrder = 1, ProductTags = "posted",
        SelectedDiscountIds = ["posted"], IsDownload = false, DownloadId = "posted", SampleDownloadId = "posted",
        MaxNumberOfDownloads = 1, UserAgreementText = "posted"
    };

    private void PanelScope(string panel)
    {
        if (panel == "Vendor") _scopeMock.Setup(s => s.DefaultVendorId).Returns("stored");
        if (panel == "Store") _scopeMock.Setup(s => s.DefaultStoreId).Returns("stored");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task UpdateProductModel_VendorPanel_KeepsTheFieldsTheFormDoesNotShow(bool posted)
    {
        PanelScope("Vendor");
        var product = StoredProduct();

        await _productViewModelService.UpdateProductModel(product, posted ? PostedModel() : new ProductModel());

        Assert.AreEqual("stored", product.Stores.Single());
        Assert.IsTrue(product.LimitedToStores);
        Assert.AreEqual("stored", product.CustomerGroups.Single());
        Assert.IsTrue(product.LimitedToGroups);
        Assert.AreEqual("stored", product.VendorId);
        Assert.IsTrue(product.ShowOnHomePage);
        Assert.IsTrue(product.BestSeller);
        Assert.AreEqual(7, product.DisplayOrder);
        Assert.AreEqual("stored", product.ProductTags.Single());
        Assert.AreEqual("stored", product.AppliedDiscounts.Single());
        Assert.IsTrue(product.IsDownload);
        Assert.AreEqual("stored", product.DownloadId);
        Assert.AreEqual("stored", product.SampleDownloadId);
        Assert.AreEqual(7, product.MaxNumberOfDownloads);
        Assert.AreEqual("stored", product.UserAgreementText);
        Assert.AreEqual("stored", product.UserFields.Single().Key);
    }

    [TestMethod]
    [DataRow("Admin", null)]
    [DataRow("Vendor", null)]
    [DataRow("Store", "stored")]
    public async Task SaveProductWarehouseInventory_ProductOfOneStore_ReadsTheWarehousesTheFormLists(string panel,
        string? storeId)
    {
        PanelScope(panel);
        var product = new Product {
            Id = "p1", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, UseMultipleWarehouses = true,
            LimitedToStores = true, Stores = ["stored"]
        };

        await _productViewModelService.SaveProductWarehouseInventory(product, []);

        _warehouseServiceMock.Verify(w => w.GetAllWarehouses(storeId, It.IsAny<int>(), It.IsAny<int>()), Times.Once);
        _warehouseServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task UpdateProductModel_StorePanel_KeepsTheFieldsTheFormDoesNotShow(bool posted)
    {
        PanelScope("Store");
        var product = StoredProduct();

        await _productViewModelService.UpdateProductModel(product, posted ? PostedModel() : new ProductModel());

        Assert.AreEqual("stored", product.VendorId);
        Assert.AreEqual("stored", product.CustomerGroups.Single());
        Assert.IsTrue(product.LimitedToGroups);
        Assert.AreEqual("stored", product.Stores.Single());
        Assert.IsTrue(product.LimitedToStores);
    }

    [TestMethod]
    [DataRow("Admin")]
    [DataRow("Store")]
    [DataRow("Vendor")]
    public async Task UpdateProductModel_FieldsTheFormShows_AreChangedAndCleared(string panel)
    {
        PanelScope(panel);
        var product = StoredProduct();

        await _productViewModelService.UpdateProductModel(product,
            new ProductModel { Id = "p1", Name = "posted", Price = 3 });

        Assert.AreEqual("posted", product.Name);
        Assert.AreEqual(3, product.Price);
        Assert.IsNull(product.ShortDescription);
        Assert.IsNull(product.Sku);
        Assert.IsNull(product.BrandId);
        Assert.IsNull(product.AvailableEndDateTimeUtc);
        Assert.IsFalse(product.Published);
    }

    [TestMethod]
    [DataRow("Admin")]
    [DataRow("Store")]
    public async Task UpdateProductModel_FieldsTheVendorFormDoesNotShow_AreClearedInTheOtherPanels(string panel)
    {
        PanelScope(panel);
        var product = StoredProduct();

        await _productViewModelService.UpdateProductModel(product, new ProductModel());

        Assert.IsFalse(product.ShowOnHomePage);
        Assert.IsFalse(product.BestSeller);
        Assert.AreEqual(0, product.DisplayOrder);
        Assert.IsEmpty(product.ProductTags);
        Assert.IsEmpty(product.AppliedDiscounts);
        Assert.IsFalse(product.IsDownload);
        Assert.IsNull(product.DownloadId);
    }

    [TestMethod]
    public async Task UpdateProductModel_AdminPanel_SavesEveryPostedField()
    {
        var product = StoredProduct();

        await _productViewModelService.UpdateProductModel(product,
            new ProductModel { VendorId = "posted", CustomerGroups = ["posted"], Stores = null });

        Assert.AreEqual("posted", product.VendorId);
        Assert.AreEqual("posted", product.CustomerGroups.Single());
        Assert.IsTrue(product.LimitedToGroups);
        Assert.IsFalse(product.LimitedToStores);
    }

    /// <summary>
    ///     Reads the panel's own views: a field added to the model and not to the form of a panel fails here until
    ///     UpdateProductModel keeps it. An empty post stands for the form that leaves the field out.
    /// </summary>
    [TestMethod]
    [DataRow("Admin")]
    [DataRow("Store")]
    [DataRow("Vendor")]
    public async Task UpdateProductModel_EmptyPost_ChangesOnlyFieldsFoundInThePanelsViews(string panel)
    {
        PanelScope(panel);
        var shown = FieldsInProductForm(panel);
        Assert.Contains(nameof(ProductModel.StockQuantity), shown);
        var product = StoredProduct();
        var before = Values(product);

        await _productViewModelService.UpdateProductModel(product, new ProductModel());

        var after = Values(product);
        var lost = before.Keys.Where(x => before[x] != after[x] && !shown.Contains(ModelField(x))).ToList();
        Assert.IsEmpty(lost, $"Not in the {panel} form, yet changed by its save: {string.Join(", ", lost)}");
    }

    private static Dictionary<string, string> Values(Product product) => typeof(Product).GetProperties()
        .ToDictionary(x => x.Name, x => System.Text.Json.JsonSerializer.Serialize(x.GetValue(product)));

    private static string ModelField(string productField) => productField switch {
        nameof(Product.LimitedToStores) => nameof(ProductModel.Stores),
        nameof(Product.LimitedToGroups) => nameof(ProductModel.CustomerGroups),
        nameof(Product.AppliedDiscounts) => nameof(ProductModel.SelectedDiscountIds),
        _ => productField.EndsWith("Utc") ? productField[..^3] : productField
    };

    private static HashSet<string> FieldsInProductForm(string panel)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "GrandNode.slnx"))) root = root.Parent;
        Assert.IsNotNull(root);
        var web = Path.Combine(root.FullName, "src", "Web");
        string[] folders = [
            Path.Combine(web, $"Grand.Web.{panel}", "Areas", panel, "Views", "Product"),
            Path.Combine(web, "Grand.Web.AdminShared", "Views", "AdminShared", "Product")
        ];

        var fields = new HashSet<string>();
        var read = new HashSet<string>();
        var views = new Queue<string>(["Edit"]);
        while (views.TryDequeue(out var view))
        {
            //the panel's own view goes before the shared one
            var path = folders.Select(x => Path.Combine(x, view + ".cshtml")).FirstOrDefault(File.Exists);
            if (path == null || !read.Add(path)) continue;
            var markup = Regex.Replace(File.ReadAllText(path), @"@\*.*?\*@", "", RegexOptions.Singleline);
            foreach (System.Text.RegularExpressions.Match match in Regex.Matches(markup, @"asp-for=""@?(?:Model\.)?(\w+)|<input[^>]* name=""(\w+)"""))
                fields.Add(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value);
            foreach (System.Text.RegularExpressions.Match match in Regex.Matches(markup, @"<partial name=""([^""]+)"""))
                views.Enqueue(match.Groups[1].Value);
        }

        //the user fields tab renders a partial of every entity, outside the product folders
        if (read.Any(x => x.EndsWith("Tab.UserFields.cshtml") && new FileInfo(x).Length > 0))
            fields.Add(nameof(ProductModel.UserFields));
        return fields;
    }
}
