using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Seo;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Catalog;
using Grand.Domain.Discounts;
using Grand.Infrastructure.Mapper;
using Grand.Mapping;
using Grand.Web.AdminShared.Mapper;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Services;
using Grand.Web.Common.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Services;

/// <summary>
///     A category form lists the discounts of the panel's store, and all of them in the Admin panel. The save
///     changes only the discounts the form lists.
/// </summary>
[TestClass]
public class CategoryDiscountScopeTests
{
    private const string OwnStore = "store-1";

    private readonly Mock<IDiscountService> _discountServiceMock = new();

    public CategoryDiscountScopeTests()
    {
        AutoMapperConfig.Init(new MapperConfiguration(cfg =>
        {
            cfg.AddProfile<CategoryProfile>();
            cfg.AddProfile<DiscountProfile>();
        }));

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

    private static IEnumTranslationService EnumTranslationService()
    {
        var mock = new Mock<IEnumTranslationService>();
        mock.Setup(x => x.ToSelectList(ProductSortingEnum.Position, true, null))
            .Returns(new SelectList(Array.Empty<string>()));
        return mock.Object;
    }

    private static ICategoryLayoutService CategoryLayoutService()
    {
        var mock = new Mock<ICategoryLayoutService>();
        mock.Setup(x => x.GetAllCategoryLayouts()).ReturnsAsync([]);
        return mock.Object;
    }

    private CategoryViewModelService CategoryService() => new(
        new Mock<ICategoryService>().Object, new Mock<IProductCategoryService>().Object,
        CategoryLayoutService(), _discountServiceMock.Object,
        new Mock<IRequestTranslationService>().Object, new Mock<IStoreService>().Object,
        new Mock<IPictureService>().Object, new Mock<IProductService>().Object,
        new Mock<IVendorService>().Object, new CatalogSettings(), new Mock<ISeNameService>().Object,
        EnumTranslationService());

    [TestMethod]
    [DataRow(OwnStore, "global,own-store")]
    [DataRow(null, "global,own-store,other-store")]
    public async Task PrepareCategoryModel_ListsTheDiscountsOfTheStore(string? storeId, string expected)
    {
        var model = await CategoryService().PrepareCategoryModel(storeId);

        Assert.AreEqual(expected, string.Join(",", model.AvailableDiscounts!.Select(x => x.Id)));
    }

    [TestMethod]
    [DataRow(OwnStore, "own-store", "other-store,own-store")]
    [DataRow(OwnStore, "", "other-store")]
    [DataRow(null, "own-store", "own-store")]
    public async Task Update_ChangesOnlyTheDiscountsTheFormLists(string? storeId, string selected, string expected)
    {
        var category = new Category { Id = "c1", Name = "c" };
        category.AppliedDiscounts.Add("global");
        category.AppliedDiscounts.Add("other-store");

        await CategoryService().UpdateCategoryModel(category, new CategoryModel {
            Id = "c1", Name = "c",
            SelectedDiscountIds = selected.Split(',', StringSplitOptions.RemoveEmptyEntries)
        }, storeId);

        Assert.AreEqual(expected, string.Join(",", category.AppliedDiscounts.Order()));
    }

    [TestMethod]
    [DataRow(OwnStore, "global,own-store")]
    [DataRow(null, "global,other-store,own-store")]
    public async Task Insert_AddsOnlyTheDiscountsTheFormLists(string? storeId, string expected)
    {
        var category = await CategoryService().InsertCategoryModel(new CategoryModel {
            Name = "c", SelectedDiscountIds = ["global", "own-store", "other-store"]
        }, storeId);

        Assert.AreEqual(expected, string.Join(",", category.AppliedDiscounts.Order()));
    }
}
