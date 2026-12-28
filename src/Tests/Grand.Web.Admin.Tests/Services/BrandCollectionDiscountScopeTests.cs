using Grand.Business.Core.Interfaces.Catalog.Brands;
using Grand.Business.Core.Interfaces.Catalog.Collections;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Seo;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Discounts;
using Grand.Infrastructure;
using Grand.Infrastructure.Mapper;
using Grand.Mapping;
using Grand.Web.AdminShared.Mapper;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Services;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Services;

/// <summary>
///     A brand or collection form lists the discounts of the staff member's store, and all of them for an
///     administrator. The save changes only the discounts the form lists.
/// </summary>
[TestClass]
public class BrandCollectionDiscountScopeTests
{
    private const string OwnStore = "store-1";

    private readonly Mock<IDiscountService> _discountServiceMock = new();
    private readonly Mock<IContextAccessor> _contextAccessorMock = new();
    private readonly Customer _customer = new() { Id = "customer-1" };

    public BrandCollectionDiscountScopeTests()
    {
        AutoMapperConfig.Init(new MapperConfiguration(cfg =>
        {
            cfg.AddProfile<BrandProfile>();
            cfg.AddProfile<CollectionProfile>();
            cfg.AddProfile<DiscountProfile>();
        }));

        _contextAccessorMock.Setup(c => c.WorkContext.CurrentCustomer).Returns(_customer);

        //filters by store as DiscountService does
        var discounts = new List<Discount> {
            new() { Id = "global" },
            new() { Id = "own-store", LimitedToStores = true, Stores = [OwnStore] },
            new() { Id = "other-store", LimitedToStores = true, Stores = ["store-2"] }
        };
        _discountServiceMock.Setup(d => d.GetDiscountsQuery(It.IsAny<DiscountType?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((DiscountType? _, string storeId, string _, string _, string _) => discounts
                .Where(x => string.IsNullOrEmpty(storeId) || !x.LimitedToStores || x.Stores.Contains(storeId))
                .ToList());
    }

    private BrandViewModelService BrandService() => new(
        new Mock<IBrandService>().Object, new Mock<IBrandLayoutService>().Object,
        new Mock<IPictureService>().Object, _discountServiceMock.Object, new Mock<IDateTimeService>().Object,
        _contextAccessorMock.Object, new Mock<ISeNameService>().Object, new Mock<IEnumTranslationService>().Object);

    private CollectionViewModelService CollectionService() => new(
        new Mock<ICollectionService>().Object, new Mock<IProductCollectionService>().Object,
        new Mock<ICollectionLayoutService>().Object, new Mock<IProductService>().Object,
        new Mock<IStoreService>().Object, new Mock<IPictureService>().Object,
        new Mock<IRequestTranslationService>().Object, _discountServiceMock.Object,
        new Mock<IVendorService>().Object, _contextAccessorMock.Object, new Mock<ISeNameService>().Object,
        new Mock<IEnumTranslationService>().Object);

    [TestMethod]
    [DataRow(OwnStore, "global,own-store")]
    [DataRow(null, "global,own-store,other-store")]
    public async Task PrepareDiscountModel_ListsTheDiscountsOfTheStaffStore(string? staffStoreId, string expected)
    {
        _customer.StaffStoreId = staffStoreId;
        var brandModel = new BrandModel();
        var collectionModel = new CollectionModel();

        await BrandService().PrepareDiscountModel(brandModel, null, true);
        await CollectionService().PrepareDiscountModel(collectionModel, null, true);

        Assert.AreEqual(expected, string.Join(",", brandModel.AvailableDiscounts.Select(x => x.Id)));
        Assert.AreEqual(expected, string.Join(",", collectionModel.AvailableDiscounts!.Select(x => x.Id)));
    }

    [TestMethod]
    [DataRow(OwnStore, "own-store", "other-store,own-store")]
    [DataRow(OwnStore, "", "other-store")]
    [DataRow(null, "own-store", "own-store")]
    public async Task Update_ChangesOnlyTheDiscountsTheFormLists(string? staffStoreId, string selected,
        string expected)
    {
        _customer.StaffStoreId = staffStoreId;
        var selectedIds = selected.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var brand = new Brand { Id = "b1", Name = "b" };
        var collection = new Collection { Id = "c1", Name = "c" };
        foreach (var id in new[] { "global", "other-store" })
        {
            brand.AppliedDiscounts.Add(id);
            collection.AppliedDiscounts.Add(id);
        }

        await BrandService().UpdateBrandModel(brand,
            new BrandModel { Id = "b1", Name = "b", SelectedDiscountIds = selectedIds });
        await CollectionService().UpdateCollectionModel(collection,
            new CollectionModel { Id = "c1", Name = "c", SelectedDiscountIds = selectedIds });

        Assert.AreEqual(expected, string.Join(",", brand.AppliedDiscounts.Order()));
        Assert.AreEqual(expected, string.Join(",", collection.AppliedDiscounts.Order()));
    }

    [TestMethod]
    [DataRow(OwnStore, "global,own-store")]
    [DataRow(null, "global,other-store,own-store")]
    public async Task Insert_AddsOnlyTheDiscountsTheFormLists(string? staffStoreId, string expected)
    {
        _customer.StaffStoreId = staffStoreId;
        string[] selectedIds = ["global", "own-store", "other-store"];

        var brand = await BrandService().InsertBrandModel(
            new BrandModel { Name = "b", SelectedDiscountIds = selectedIds });
        var collection = await CollectionService().InsertCollectionModel(
            new CollectionModel { Name = "c", SelectedDiscountIds = selectedIds });

        Assert.AreEqual(expected, string.Join(",", brand.AppliedDiscounts.Order()));
        Assert.AreEqual(expected, string.Join(",", collection.AppliedDiscounts.Order()));
    }
}
