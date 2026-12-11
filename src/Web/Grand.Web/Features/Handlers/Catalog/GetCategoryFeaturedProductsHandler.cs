using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Categories;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Queries.Catalog;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Media;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Configuration;
using Grand.Web.Events.Cache;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Catalog;
using Grand.Web.Features.Models.Products;
using Grand.Web.Models.Catalog;
using Grand.Web.Models.Media;
using Grand.Mediator;
using Grand.Web.Common.Localization;

namespace Grand.Web.Features.Handlers.Catalog;

public class GetCategoryFeaturedProductsHandler : IRequestHandler<GetCategoryFeaturedProducts, IList<CategoryModel>>
{
    private readonly ICacheBase _cacheBase;
    private readonly CatalogSettings _catalogSettings;
    private readonly ICategoryService _categoryService;
    private readonly MediaSettings _mediaSettings;
    private readonly IMediator _mediator;
    private readonly IPictureService _pictureService;
    private readonly IProductService _productService;
    private readonly IRequestTranslationService _translationService;
    private readonly AccessControlConfig _accessControlConfig;

    public GetCategoryFeaturedProductsHandler(
        ICategoryService categoryService,
        IProductService productService,
        ICacheBase cacheBase,
        IPictureService pictureService,
        IRequestTranslationService translationService,
        IMediator mediator,
        MediaSettings mediaSettings,
        CatalogSettings catalogSettings,
        AccessControlConfig accessControlConfig)
    {
        _categoryService = categoryService;
        _productService = productService;
        _cacheBase = cacheBase;
        _pictureService = pictureService;
        _translationService = translationService;
        _mediator = mediator;
        _mediaSettings = mediaSettings;
        _catalogSettings = catalogSettings;
        _accessControlConfig = accessControlConfig;
    }

    public async Task<IList<CategoryModel>> Handle(GetCategoryFeaturedProducts request,
        CancellationToken cancellationToken)
    {
        var categoriesCacheKey = string.Format(CacheKeyConst.CATEGORY_FEATURED_PRODUCTS_HOMEPAGE_KEY,
            _accessControlConfig.GetCustomerGroupsCacheKey(request.Customer), request.Store.Id,
            request.Language.Id);

        var model = await _cacheBase.GetAsync(categoriesCacheKey, async () =>
        {
            var catlistmodel = new List<CategoryModel>();
            foreach (var x in await _categoryService.GetAllCategoriesFeaturedProductsOnHomePage(
                access: CatalogAccess.For(request.Customer, request.Store.Id)))
            {
                var catModel = x.ToModel(request.Language);
                //prepare picture model
                var picture = !string.IsNullOrEmpty(x.PictureId)
                    ? await _pictureService.GetPictureById(x.PictureId)
                    : null;
                catModel.PictureModel = new PictureModel {
                    Id = x.PictureId,
                    FullSizeImageUrl = await _pictureService.GetPictureUrl(x.PictureId),
                    ImageUrl =
                        await _pictureService.GetPictureUrl(x.PictureId, _mediaSettings.CategoryThumbPictureSize),
                    Style = picture?.Style,
                    ExtraField = picture?.ExtraField,
                    //"title" attribute
                    Title =
                        picture != null &&
                        !string.IsNullOrEmpty(picture.GetTranslation(z => z.TitleAttribute, request.Language.Id))
                            ? picture.GetTranslation(z => z.TitleAttribute, request.Language.Id)
                            : string.Format(_translationService.GetResource("Media.Category.ImageLinkTitleFormat"),
                                x.Name),
                    //"alt" attribute
                    AlternateText =
                        picture != null &&
                        !string.IsNullOrEmpty(picture.GetTranslation(z => z.AltAttribute, request.Language.Id))
                            ? picture.GetTranslation(z => z.AltAttribute, request.Language.Id)
                            : string.Format(_translationService.GetResource("Media.Category.ImageAlternateTextFormat"),
                                x.Name)
                };

                catlistmodel.Add(catModel);
            }

            return catlistmodel;
        });


        //the cached models are shared by every request, so each request fills copies of them with
        //the products priced for its customer
        var categories = new List<CategoryModel>();
        foreach (var item in model)
        {
            var category = new CategoryModel {
                Id = item.Id,
                ParentCategoryId = item.ParentCategoryId,
                Name = item.Name,
                Description = item.Description,
                BottomDescription = item.BottomDescription,
                MetaKeywords = item.MetaKeywords,
                MetaDescription = item.MetaDescription,
                MetaTitle = item.MetaTitle,
                SeName = item.SeName,
                Flag = item.Flag,
                FlagStyle = item.FlagStyle,
                Icon = item.Icon,
                UserFields = item.UserFields,
                PictureModel = item.PictureModel
            };
            //a category without an id has nothing to search by
            if (item.Id != null)
                category.FeaturedProducts = await GetFeaturedProducts(item.Id, request, cancellationToken);

            categories.Add(category);
        }

        return categories;
    }

    private async Task<IList<ProductOverviewModel>> GetFeaturedProducts(string categoryId,
        GetCategoryFeaturedProducts request, CancellationToken cancellationToken)
    {
        var cacheKey = string.Format(CacheKeyConst.CATEGORY_FEATURED_PRODUCT_IDS_KEY, categoryId,
            _accessControlConfig.GetCustomerGroupsCacheKey(request.Customer), request.Store.Id);

        var productIds = await _cacheBase.GetAsync(cacheKey, async () =>
            (await _mediator.Send(new GetSearchProductsQuery {
                PageSize = _catalogSettings.LimitOfFeaturedProducts,
                CategoryIds = new List<string> { categoryId },
                Customer = request.Customer,
                StoreId = request.Store.Id,
                VisibleIndividuallyOnly = true,
                FeaturedProducts = true
            }, cancellationToken)).products.Select(x => x.Id).ToList());

        if (productIds.Count == 0)
            return new List<ProductOverviewModel>();

        var products = await _productService.GetProductsByIds(productIds.ToArray(),
            CatalogAccess.For(request.Customer, request.Store.Id));
        if (!products.Any())
            return new List<ProductOverviewModel>();

        return (await _mediator.Send(new GetProductOverview {
            PrepareSpecificationAttributes = _catalogSettings.ShowSpecAttributeOnCatalogPages,
            Products = products
        }, cancellationToken)).ToList();
    }
}