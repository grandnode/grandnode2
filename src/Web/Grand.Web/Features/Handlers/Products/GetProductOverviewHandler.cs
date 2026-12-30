using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Brands;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Domain.Permissions;
using Grand.Domain.Catalog;
using Grand.Domain.Media;
using Grand.Domain.Orders;
using Grand.Domain.Tax;
using Grand.Infrastructure;
using Grand.Web.Common.Extensions;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Catalog;
using Grand.Web.Features.Models.Products;
using Grand.Web.Models.Catalog;
using Grand.Web.Models.Media;
using Grand.Mediator;

namespace Grand.Web.Features.Handlers.Products;

public class GetProductOverviewHandler : IRequestHandler<GetProductOverview, IEnumerable<ProductOverviewModel>>
{
    private readonly IBrandService _brandService;
    private readonly CatalogSettings _catalogSettings;
    private readonly ICurrencyService _currencyService;
    private readonly IDateTimeService _dateTimeService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LinkGenerator _linkGenerator;
    private readonly MediaSettings _mediaSettings;
    private readonly IMediator _mediator;
    private readonly IPermissionService _permissionService;
    private readonly IPictureService _pictureService;
    private readonly IPriceFormatter _priceFormatter;
    private readonly IPricingService _pricingService;
    private readonly IProductPriceHistoryService _productPriceHistoryService;
    private readonly IProductService _productService;
    private readonly ITaxService _taxService;
    private readonly IContextAccessor _contextAccessor;

    public GetProductOverviewHandler(
        IPermissionService permissionService,
        IContextAccessor contextAccessor,
        IProductService productService,
        IProductPriceHistoryService productPriceHistoryService,
        IBrandService brandService,
        IPricingService priceCalculationService,
        ITaxService taxService,
        ICurrencyService currencyService,
        IPriceFormatter priceFormatter,
        IPictureService pictureService,
        IDateTimeService dateTimeService,
        IMediator mediator,
        LinkGenerator linkGenerator,
        IHttpContextAccessor httpContextAccessor,
        MediaSettings mediaSettings,
        CatalogSettings catalogSettings)
    {
        _httpContextAccessor = httpContextAccessor;
        _permissionService = permissionService;
        _contextAccessor = contextAccessor;
        _productService = productService;
        _productPriceHistoryService = productPriceHistoryService;
        _brandService = brandService;
        _pricingService = priceCalculationService;
        _taxService = taxService;
        _currencyService = currencyService;
        _priceFormatter = priceFormatter;
        _pictureService = pictureService;
        _dateTimeService = dateTimeService;
        _mediator = mediator;
        _linkGenerator = linkGenerator;
        _mediaSettings = mediaSettings;
        _catalogSettings = catalogSettings;
    }

    public async Task<IEnumerable<ProductOverviewModel>> Handle(GetProductOverview request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request.Products);

        var displayPrices =
            await _permissionService.Authorize(StandardPermission.DisplayPrices, _contextAccessor.WorkContext.CurrentCustomer);
        var enableShoppingCart =
            await _permissionService.Authorize(StandardPermission.EnableShoppingCart, _contextAccessor.WorkContext.CurrentCustomer);
        var enableWishlist =
            await _permissionService.Authorize(StandardPermission.EnableWishlist, _contextAccessor.WorkContext.CurrentCustomer);
        var pictureSize = request.ProductThumbPictureSize ?? _mediaSettings.ProductThumbPictureSize;
        var priceIncludesTax = _contextAccessor.WorkContext.TaxDisplayType == TaxDisplayType.IncludingTax;

        //a box shows the lowest price of the last 30 days only next to an old price: one read for the whole list
        var lowestPrices = request.PreparePriceModel && displayPrices
            ? await _productPriceHistoryService.GetLowestPrices(request.Products.Where(x => x.OldPrice > 0),
                reducedByDiscount: false)
            : new Dictionary<string, double>();

        var tasks = new List<Task<ProductOverviewModel>>();

        foreach (var product in request.Products)
            tasks.Add(GetProductOverviewModel(product, request, displayPrices, enableShoppingCart, enableWishlist,
                pictureSize, priceIncludesTax, lowestPrices));

        var result = await Task.WhenAll(tasks);
        return result;
    }


    private async Task<ProductOverviewModel> GetProductOverviewModel(Product product, GetProductOverview request,
        bool displayPrices, bool enableShoppingCart, bool enableWishlist, int pictureSize, bool priceIncludesTax,
        IDictionary<string, double> lowestPrices)
    {
        var model = await PrepareProductOverviewModel(product);
        //price
        if (request.PreparePriceModel)
            model.ProductPrice = await PreparePriceModel(product, request.ForceRedirectionAfterAddingToCart,
                enableShoppingCart, displayPrices, enableWishlist, priceIncludesTax, lowestPrices);

        //picture
        if (request.PreparePictureModel)
        {
            var pictureModels = await PreparePictureModel(product, model.Name, pictureSize);
            model.DefaultPictureModel = pictureModels.FirstOrDefault() ?? new PictureModel();
            if (pictureModels.Count > 1) model.SecondPictureModel = pictureModels[1];
        }

        //specs
        if (request.PrepareSpecificationAttributes && product.ProductSpecificationAttributes.Any())
            model.SpecificationAttributeModels = await _mediator.Send(new GetProductSpecification
                { Language = _contextAccessor.WorkContext.WorkingLanguage, Product = product });

        //attributes
        model.ProductAttributeModels = await PrepareAttributesModel(product);

        //reviews
        model.ReviewOverviewModel = await _mediator.Send(new GetProductReviewOverview
            { Product = product, Language = _contextAccessor.WorkContext.WorkingLanguage, Store = _contextAccessor.StoreContext.CurrentStore });

        //action urls - after the price model, which decides whether adding to the
        //cart redirects
        model.QuickViewUrl = GetPath("QuickView-Product", new RouteValueDictionary { { "productId", product.Id } });
        model.AddToCartUrl = BuildAddToCartUrl(product.Id, ShoppingCartType.ShoppingCart, model.ShowQty,
            model.ProductPrice.ForceRedirectionAfterAddingToCart);
        model.AddToWishlistUrl = BuildAddToCartUrl(product.Id, ShoppingCartType.Wishlist, model.ShowQty, false);

        return model;
    }

    /// <summary>
    ///     The catalog endpoint takes the quantity as part of the URL, except on pages
    ///     that show a quantity box - there the script appends whatever the customer
    ///     entered instead.
    /// </summary>
    private string? BuildAddToCartUrl(string productId, ShoppingCartType cartType, bool showQty,
        bool forceRedirection)
    {
        var values = new RouteValueDictionary {
            { "productId", productId },
            { "shoppingCartTypeId", (int)cartType }
        };
        if (!showQty) values.Add("quantity", 1);
        if (forceRedirection) values.Add("forceredirection", true);

        return GetPath("AddProductCatalog", values);
    }

    /// <summary>
    ///     Generates against the current request so that the {language} segment used by
    ///     SEO-friendly URLs is carried over. Without the HttpContext there are no
    ///     ambient route values and every link would fall back to the default language.
    /// </summary>
    private string? GetPath(string routeName, RouteValueDictionary values)
    {
        var httpContext = _httpContextAccessor.HttpContext;
        return httpContext != null
            ? _linkGenerator.GetPathByRouteValues(httpContext, routeName, values)
            : _linkGenerator.GetPathByRouteValues(routeName, values);
    }

    private async Task<ProductOverviewModel> PrepareProductOverviewModel(Product product)
    {
        var sename = product.GetSeName(_contextAccessor.WorkContext.WorkingLanguage.Id);
        var model = new ProductOverviewModel {
            Id = product.Id,
            Name = product.GetTranslation(x => x.Name, _contextAccessor.WorkContext.WorkingLanguage.Id),
            ShortDescription = product.GetTranslation(x => x.ShortDescription, _contextAccessor.WorkContext.WorkingLanguage.Id),
            FullDescription = product.GetTranslation(x => x.FullDescription, _contextAccessor.WorkContext.WorkingLanguage.Id),
            SeName = sename,
            Url = GetPath("Product", new RouteValueDictionary { { "SeName", sename } }),
            ProductType = product.ProductTypeId,
            Sku = product.Sku,
            Gtin = product.Gtin,
            Flag = product.GetTranslation(x => x.Flag, _contextAccessor.WorkContext.WorkingLanguage.Id),
            Mpn = product.Mpn,
            BrandName = string.IsNullOrEmpty(product.BrandId)
                ? ""
                : (await _brandService.GetBrandById(product.BrandId))?.GetTranslation(x => x.Name,
                    _contextAccessor.WorkContext.WorkingLanguage.Id),
            IsFreeShipping = product.IsFreeShipping,
            LowStock = product.LowStock,
            ShowSku = _catalogSettings.ShowSkuOnCatalogPages,
            TaxDisplayType = _contextAccessor.WorkContext.TaxDisplayType,
            Interval = product.Interval,
            IntervalUnitId = product.IntervalUnitId,
            EndTime = product.AvailableEndDateTimeUtc,
            EndTimeLocalTime = product.AvailableEndDateTimeUtc.HasValue
                ? _dateTimeService.ConvertToUserTime(product.AvailableEndDateTimeUtc.Value, DateTimeKind.Utc)
                : new DateTime?(),
            ShowQty = _catalogSettings.DisplayQuantityOnCatalogPages,
            UserFields = product.UserFields,
            MarkAsNew = product.MarkAsNew &&
                        (!product.MarkAsNewStartDateTimeUtc.HasValue ||
                         product.MarkAsNewStartDateTimeUtc.Value < DateTime.UtcNow) &&
                        (!product.MarkAsNewEndDateTimeUtc.HasValue ||
                         product.MarkAsNewEndDateTimeUtc.Value > DateTime.UtcNow)
        };
        return model;
    }

    private async Task<ProductOverviewModel.ProductPriceModel> PreparePriceModel(Product product,
        bool forceRedirectionAfterAddingToCart, bool enableShoppingCart, bool displayPrices, bool enableWishlist,
        bool priceIncludesTax, IDictionary<string, double> lowestPrices)
    {
        #region Prepare product price

        var priceModel = new ProductOverviewModel.ProductPriceModel {
            ForceRedirectionAfterAddingToCart = forceRedirectionAfterAddingToCart,
            CallForPrice = product.CallForPrice
        };

        switch (product.ProductTypeId)
        {
            case ProductType.GroupedProduct:
            {
                #region Grouped product

                var associatedProducts =
                    await _productService.GetAssociatedProducts(product.Id, _contextAccessor.CatalogAccess());

                //add to cart button (ignore "DisableBuyButton" property for grouped products)
                priceModel.DisableBuyButton = !enableShoppingCart || !displayPrices;

                //add to wishlist button (ignore "DisableWishlistButton" property for grouped products)
                priceModel.DisableWishlistButton = !enableWishlist || !displayPrices;

                //compare products
                priceModel.DisableAddToCompareListButton = !_catalogSettings.CompareProductsEnabled;

                priceModel.PriceIncludesTax = priceIncludesTax;
                //catalog price, not used in views, but it's for front developer
                if (product.CatalogPrice > 0)
                {
                    var catalogPrice =
                        await _currencyService.ConvertFromPrimaryStoreCurrency(product.CatalogPrice,
                            _contextAccessor.WorkContext.WorkingCurrency);
                    priceModel.CatalogPrice = _priceFormatter.FormatPrice(catalogPrice, _contextAccessor.WorkContext.WorkingCurrency);
                }

                if (associatedProducts.Any())
                {
                    //we have at least one associated product
                    //compare products
                    priceModel.DisableAddToCompareListButton = !_catalogSettings.CompareProductsEnabled;
                    if (displayPrices)
                    {
                        //find a minimum possible price
                        double? minPossiblePrice = null;
                        Product? minPriceProduct = null;
                        foreach (var associatedProduct in associatedProducts)
                        {
                            //calculate for the maximum quantity (in case if we have tier prices)
                            var tmpPrice = (await _pricingService.GetFinalPrice(associatedProduct,
                                _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore, _contextAccessor.WorkContext.WorkingCurrency,
                                0, true,
                                int.MaxValue)).finalPrice;
                            if (minPossiblePrice.HasValue && !(tmpPrice < minPossiblePrice.Value)) continue;
                            minPriceProduct = associatedProduct;
                            minPossiblePrice = tmpPrice;
                        }

                        //both are set together
                        if (minPriceProduct is { EnteredPrice: false } && minPossiblePrice is { } minPrice)
                        {
                            if (minPriceProduct.CallForPrice)
                            {
                                priceModel.OldPrice = null;
                                priceModel.Price = "";
                            }
                            else
                            {
                                //calculate prices
                                var finalPrice = (await _taxService.GetProductPrice(minPriceProduct,
                                        minPrice, priceIncludesTax,
                                        _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore))
                                    .productprice;

                                priceModel.OldPrice = null;
                                priceModel.Price =
                                    _priceFormatter.FormatPrice(finalPrice, _contextAccessor.WorkContext.WorkingCurrency);
                                priceModel.PriceValue = finalPrice;

                                //PAngV base price (used in Germany)
                                if (product.BasepriceEnabled)
                                    priceModel.BasePricePAngV = await _mediator.Send(new GetFormatBasePrice {
                                        Currency = _contextAccessor.WorkContext.WorkingCurrency, Product = product,
                                        ProductPrice = finalPrice
                                    });
                            }
                        }
                    }
                    else
                    {
                        //hide prices
                        priceModel.OldPrice = null;
                        priceModel.Price = null;
                    }
                }

                #endregion
            }
                break;
            case ProductType.SimpleProduct:
            case ProductType.Reservation:
            case ProductType.BundledProduct:
            case ProductType.Auction:
            default:
            {
                #region Simple product

                //add to cart button
                priceModel.DisableBuyButton = product.DisableBuyButton || product.IsBuyNowOutbid() ||
                                              !enableShoppingCart || !displayPrices;

                //add to wishlist button
                priceModel.DisableWishlistButton =
                    product.DisableWishlistButton || !enableWishlist || !displayPrices;
                //compare products
                priceModel.DisableAddToCompareListButton = !_catalogSettings.CompareProductsEnabled;

                //pre-order
                if (product.AvailableForPreOrder)
                {
                    priceModel.AvailableForPreOrder = !product.PreOrderDateTimeUtc.HasValue ||
                                                      product.PreOrderDateTimeUtc.Value >= DateTime.UtcNow;
                    priceModel.PreOrderDateTimeUtc = product.PreOrderDateTimeUtc;
                }

                //catalog price, not used in views, but it's for front developer
                if (product.CatalogPrice > 0)
                {
                    var catalogPrice =
                        await _currencyService.ConvertFromPrimaryStoreCurrency(product.CatalogPrice,
                            _contextAccessor.WorkContext.WorkingCurrency);
                    priceModel.CatalogPrice = _priceFormatter.FormatPrice(catalogPrice, _contextAccessor.WorkContext.WorkingCurrency);
                }

                //start price for product auction
                if (product.StartPrice > 0)
                {
                    var startPrice =
                        await _currencyService.ConvertFromPrimaryStoreCurrency(product.StartPrice,
                            _contextAccessor.WorkContext.WorkingCurrency);
                    priceModel.StartPrice = _priceFormatter.FormatPrice(startPrice, _contextAccessor.WorkContext.WorkingCurrency);
                    priceModel.StartPriceValue = startPrice;
                }

                //highest bid for product auction
                if (product.HighestBid > 0)
                {
                    var highestBid =
                        await _currencyService.ConvertFromPrimaryStoreCurrency(product.HighestBid,
                            _contextAccessor.WorkContext.WorkingCurrency);
                    priceModel.HighestBid = _priceFormatter.FormatPrice(highestBid, _contextAccessor.WorkContext.WorkingCurrency);
                    priceModel.HighestBidValue = highestBid;
                }

                //prices
                if (displayPrices)
                {
                    if (!product.EnteredPrice)
                    {
                        if (product.CallForPrice)
                        {
                            //call for price
                            priceModel.OldPrice = null;
                            priceModel.Price = "";
                        }
                        else
                        {
                            //prices

                            //calculate for the maximum quantity (in case if we have tier prices)
                            var infoPrice = await _pricingService.GetFinalPrice(product,
                                _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore, _contextAccessor.WorkContext.WorkingCurrency,
                                0, true, int.MaxValue);

                            priceModel.AppliedDiscounts = infoPrice.appliedDiscounts;
                            priceModel.PreferredTierPrice = infoPrice.preferredTierPrice;

                            var minPossiblePrice = infoPrice.finalPrice;

                            var oldPriceBase = (await _taxService.GetProductPrice(product, product.OldPrice,
                                priceIncludesTax, _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore)).productprice;
                            var finalPrice = (await _taxService.GetProductPrice(product, minPossiblePrice,
                                priceIncludesTax, _contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore)).productprice;

                            var oldPrice =
                                await _currencyService.ConvertFromPrimaryStoreCurrency(oldPriceBase,
                                    _contextAccessor.WorkContext.WorkingCurrency);

                            //do we have tier prices configured?
                            var tierPrices = new List<TierPrice>();
                            if (product.TierPrices.Any())
                                tierPrices.AddRange(product.TierPrices.OrderBy(tp => tp.Quantity)
                                    .FilterByStore(_contextAccessor.StoreContext.CurrentStore.Id)
                                    .FilterByCurrency(_contextAccessor.WorkContext.WorkingCurrency.CurrencyCode)
                                    .FilterForCustomer(_contextAccessor.WorkContext.CurrentCustomer)
                                    .FilterByDate()
                                    .RemoveDuplicatedQuantities());

                            //When there is just one tier (with  qty 1), 
                            //there are no actual savings in the list.
                            var displayFromMessage = tierPrices.Any() &&
                                                     !(tierPrices.Count == 1 && tierPrices[0].Quantity <= 1);
                            if (displayFromMessage)
                            {
                                priceModel.OldPrice = null;
                                priceModel.Price =
                                    _priceFormatter.FormatPrice(finalPrice, _contextAccessor.WorkContext.WorkingCurrency);
                                priceModel.PriceValue = finalPrice;
                            }
                            else
                            {
                                if (!finalPrice.Equals(oldPriceBase) && oldPriceBase != 0)
                                {
                                    priceModel.OldPrice =
                                        _priceFormatter.FormatPrice(oldPrice, _contextAccessor.WorkContext.WorkingCurrency);
                                    priceModel.OldPriceValue = oldPrice;
                                    priceModel.Price =
                                        _priceFormatter.FormatPrice(finalPrice, _contextAccessor.WorkContext.WorkingCurrency);
                                    priceModel.PriceValue = finalPrice;

                                    //the shown old price goes with the lowest price of the last 30 days, taxed and
                                    //converted as the old price is
                                    var lowestPrice = lowestPrices.TryGetValue(product.Id, out var lowestBasePrice)
                                        ? await product.GetLowestPrice30Days(lowestBasePrice,
                                            _contextAccessor.WorkContext.WorkingCurrency, priceIncludesTax,
                                            _contextAccessor.WorkContext.CurrentCustomer,
                                            _contextAccessor.StoreContext.CurrentStore, _taxService, _currencyService)
                                        : null;
                                    if (lowestPrice.HasValue)
                                    {
                                        priceModel.LowestPrice30Days = _priceFormatter.FormatPrice(lowestPrice.Value,
                                            _contextAccessor.WorkContext.WorkingCurrency);
                                        priceModel.LowestPrice30DaysValue = lowestPrice;
                                    }
                                }
                                else
                                {
                                    priceModel.OldPrice = null;
                                    priceModel.Price =
                                        _priceFormatter.FormatPrice(finalPrice, _contextAccessor.WorkContext.WorkingCurrency);
                                    priceModel.PriceValue = finalPrice;
                                }
                            }

                            //PAngV base price (used in Germany)
                            if (product.BasepriceEnabled)
                                priceModel.BasePricePAngV = await _mediator.Send(new GetFormatBasePrice {
                                    Currency = _contextAccessor.WorkContext.WorkingCurrency, Product = product,
                                    ProductPrice = finalPrice
                                });
                        }
                    }
                }
                else
                {
                    //hide prices
                    priceModel.OldPrice = null;
                    priceModel.Price = null;
                }

                #endregion
            }
                break;
        }

        return priceModel;

        #endregion
    }

    private async Task<IList<PictureModel>> PreparePictureModel(Product product, string? name, int pictureSize)
    {
        #region Prepare product picture

        var result = new List<PictureModel>();

        async Task<PictureModel> PreparePictureModel(ProductPicture? productpicture)
        {
            var picture =
                productpicture != null ? await _pictureService.GetPictureById(productpicture.PictureId) : null;

            productpicture ??= new ProductPicture();

            var pictureModel = new PictureModel {
                Id = productpicture.PictureId,
                ImageUrl = await _pictureService.GetPictureUrl(productpicture.PictureId, pictureSize),
                FullSizeImageUrl = await _pictureService.GetPictureUrl(productpicture.PictureId),
                Style = picture?.Style,
                ExtraField = picture?.ExtraField,
                //"title" attribute
                Title =
                    picture != null && !string.IsNullOrEmpty(picture.GetTranslation(x => x.TitleAttribute,
                        _contextAccessor.WorkContext.WorkingLanguage.Id))
                        ? picture.GetTranslation(x => x.TitleAttribute, _contextAccessor.WorkContext.WorkingLanguage.Id)
                        : name,
                //"alt" attribute
                AlternateText =
                    picture != null &&
                    !string.IsNullOrEmpty(picture.GetTranslation(x => x.AltAttribute,
                        _contextAccessor.WorkContext.WorkingLanguage.Id))
                        ? picture.GetTranslation(x => x.AltAttribute, _contextAccessor.WorkContext.WorkingLanguage.Id)
                        : name
            };

            return pictureModel;
        }

        //prepare picture model
        result.Add(await PreparePictureModel(product.ProductPictures.OrderByDescending(p => p.IsDefault)  
            .ThenBy(p => p.DisplayOrder) 
            .FirstOrDefault()));

        //prepare second picture model
        if (!_catalogSettings.SecondPictureOnCatalogPages) return result;

        var secondPicture = product.ProductPictures.OrderByDescending(p => p.IsDefault)  
            .ThenBy(p => p.DisplayOrder).Skip(1).Take(1)
            .FirstOrDefault();
        if (secondPicture != null)
            result.Add(await PreparePictureModel(secondPicture));

        return result;

        #endregion
    }

    private async Task<IList<ProductOverviewModel.ProductAttributeModel>> PrepareAttributesModel(Product product)
    {
        var result = new List<ProductOverviewModel.ProductAttributeModel>();
        if (!product.ProductAttributeMappings.Any(x => x.ShowOnCatalogPage)) return result;


        foreach (var attribute in product.ProductAttributeMappings.Where(x => x.ShowOnCatalogPage)
                     .OrderBy(x => x.DisplayOrder))
        {
            var pa = await _mediator.Send(new GetProductAttribute { Id = attribute.ProductAttributeId });
            if (pa == null) continue;

            var productAttributeModel = new ProductOverviewModel.ProductAttributeModel {
                Name = pa.GetTranslation(x => x.Name, _contextAccessor.WorkContext.WorkingLanguage.Id),
                SeName = pa.SeName,
                TextPrompt = attribute.TextPrompt,
                IsRequired = attribute.IsRequired,
                AttributeControlType = attribute.AttributeControlTypeId,
                UserFields = pa.UserFields
            };
            foreach (var item in attribute.ProductAttributeValues)
            {
                var value = new ProductOverviewModel.ProductAttributeValueModel {
                    Name = item.Name,
                    ColorSquaresRgb = item.ColorSquaresRgb
                };
                //"image square" picture (with with "image squares" attribute type only)
                if (!string.IsNullOrEmpty(item.ImageSquaresPictureId))
                {
                    var pm = new PictureModel();
                    pm = new PictureModel {
                        Id = item.ImageSquaresPictureId,
                        FullSizeImageUrl = await _pictureService.GetPictureUrl(item.ImageSquaresPictureId),
                        ImageUrl = await _pictureService.GetPictureUrl(item.ImageSquaresPictureId,
                            _mediaSettings.ImageSquarePictureSize)
                    };
                    value.ImageSquaresPictureModel = pm;
                }

                //picture of a product attribute value
                if (!string.IsNullOrEmpty(item.PictureId))
                {
                    var pm = new PictureModel();
                    pm = new PictureModel {
                        Id = item.PictureId,
                        FullSizeImageUrl = await _pictureService.GetPictureUrl(item.PictureId),
                        ImageUrl = await _pictureService.GetPictureUrl(item.PictureId, 50)
                    };
                    value.PictureModel = pm;
                }

                productAttributeModel.Values.Add(value);
            }

            result.Add(productAttributeModel);
        }

        return result;
    }
}