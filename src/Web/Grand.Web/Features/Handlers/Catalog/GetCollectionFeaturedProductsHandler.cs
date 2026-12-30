using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Collections;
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

public class
    GetCollectionFeaturedProductsHandler : IRequestHandler<GetCollectionFeaturedProducts, IList<CollectionModel>>
{
    private readonly ICacheBase _cacheBase;
    private readonly CatalogSettings _catalogSettings;
    private readonly ICollectionService _collectionService;
    private readonly MediaSettings _mediaSettings;
    private readonly IMediator _mediator;
    private readonly IPictureService _pictureService;
    private readonly IProductService _productService;
    private readonly IRequestTranslationService _translationService;
    private readonly AccessControlConfig _accessControlConfig;

    public GetCollectionFeaturedProductsHandler(
        IMediator mediator,
        ICollectionService collectionService,
        IProductService productService,
        ICacheBase cacheBase,
        IPictureService pictureService,
        IRequestTranslationService translationService,
        MediaSettings mediaSettings,
        CatalogSettings catalogSettings,
        AccessControlConfig accessControlConfig)
    {
        _mediator = mediator;
        _collectionService = collectionService;
        _productService = productService;
        _cacheBase = cacheBase;
        _pictureService = pictureService;
        _translationService = translationService;
        _mediaSettings = mediaSettings;
        _catalogSettings = catalogSettings;
        _accessControlConfig = accessControlConfig;
    }

    public async Task<IList<CollectionModel>> Handle(GetCollectionFeaturedProducts request,
        CancellationToken cancellationToken)
    {
        var collectionCacheKey = string.Format(CacheKeyConst.COLLECTION_FEATURED_PRODUCT_HOMEPAGE_KEY,
            _accessControlConfig.GetCustomerGroupsCacheKey(request.Customer), request.Store.Id,
            request.Language.Id);

        var model = await _cacheBase.GetAsync(collectionCacheKey, async () =>
        {
            var collectionList = new List<CollectionModel>();
            var collectionmodel = await _collectionService.GetAllCollectionFeaturedProductsOnHomePage(
                access: CatalogAccess.For(request.Customer, request.Store.Id));
            foreach (var x in collectionmodel)
            {
                var colModel = x.ToModel(request.Language);
                //prepare picture model
                var picture = !string.IsNullOrEmpty(x.PictureId)
                    ? await _pictureService.GetPictureById(x.PictureId)
                    : null;
                colModel.PictureModel = new PictureModel {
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
                            : string.Format(_translationService.GetResource("Media.Collection.ImageLinkTitleFormat"),
                                colModel.Name),
                    //"alt" attribute
                    AlternateText =
                        picture != null &&
                        !string.IsNullOrEmpty(picture.GetTranslation(z => z.AltAttribute, request.Language.Id))
                            ? picture.GetTranslation(z => z.AltAttribute, request.Language.Id)
                            : string.Format(
                                _translationService.GetResource("Media.Collection.ImageAlternateTextFormat"),
                                colModel.Name)
                };

                collectionList.Add(colModel);
            }

            return collectionList;
        });

        //the cached models are shared by every request, so each request fills copies of them with
        //the products priced for its customer
        var collections = new List<CollectionModel>();
        foreach (var item in model)
        {
            var collection = new CollectionModel {
                Id = item.Id,
                Name = item.Name,
                Description = item.Description,
                BottomDescription = item.BottomDescription,
                MetaKeywords = item.MetaKeywords,
                MetaDescription = item.MetaDescription,
                MetaTitle = item.MetaTitle,
                SeName = item.SeName,
                Icon = item.Icon,
                UserFields = item.UserFields,
                PictureModel = item.PictureModel
            };
            //a collection without an id has nothing to search by
            if (item.Id != null)
                collection.FeaturedProducts = await GetFeaturedProducts(item.Id, request, cancellationToken);

            collections.Add(collection);
        }

        return collections;
    }

    private async Task<IList<ProductOverviewModel>> GetFeaturedProducts(string collectionId,
        GetCollectionFeaturedProducts request, CancellationToken cancellationToken)
    {
        var cacheKey = string.Format(CacheKeyConst.COLLECTION_FEATURED_PRODUCT_IDS_KEY, collectionId,
            _accessControlConfig.GetCustomerGroupsCacheKey(request.Customer), request.Store.Id);

        var productIds = await _cacheBase.GetAsync(cacheKey, async () =>
            (await _mediator.Send(new GetSearchProductsQuery {
                PageSize = _catalogSettings.LimitOfFeaturedProducts,
                CollectionId = collectionId,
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
            Products = products
        }, cancellationToken)).ToList();
    }
}