using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Catalog;
using Grand.Domain.Media;
using Grand.Domain.Orders;
using Grand.Domain.Tax;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.ShoppingCart;
using Grand.Web.Models.Media;
using Grand.Web.Models.ShoppingCart;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using System.Net;

namespace Grand.Web.Features.Handlers.ShoppingCart;

public class GetAddToCartHandler : IRequestHandler<GetAddToCart, AddToCartModel>
{
    private readonly IAuctionService _auctionService;
    private readonly ICurrencyService _currencyService;
    private readonly MediaSettings _mediaSettings;
    private readonly IShoppingCartSubTotalService _shoppingCartSubTotalService;
    private readonly IPictureService _pictureService;
    private readonly IPriceFormatter _priceFormatter;
    private readonly IPricingService _pricingService;
    private readonly IProductAttributeFormatter _productAttributeFormatter;
    private readonly IProductService _productService;
    private readonly IShoppingCartService _shoppingCartService;
    private readonly ShoppingCartSettings _shoppingCartSettings;
    private readonly IProductReservationService _productReservationService;
    private readonly ITaxService _taxService;
    private readonly TaxSettings _taxSettings;
    private readonly IRequestTranslationService _translationService;

    public GetAddToCartHandler(
        IProductAttributeFormatter productAttributeFormatter,
        IRequestTranslationService translationService,
        ITaxService taxService,
        IPricingService priceCalculationService,
        IPriceFormatter priceFormatter,
        IShoppingCartService shoppingCartService,
        IShoppingCartSubTotalService shoppingCartSubTotalService,
        IPictureService pictureService,
        IProductService productService,
        IAuctionService auctionService,
        ICurrencyService currencyService,
        ShoppingCartSettings shoppingCartSettings,
        IProductReservationService productReservationService,
        TaxSettings taxSettings,
        MediaSettings mediaSettings)
    {
        _productAttributeFormatter = productAttributeFormatter;
        _translationService = translationService;
        _taxService = taxService;
        _pricingService = priceCalculationService;
        _priceFormatter = priceFormatter;
        _shoppingCartService = shoppingCartService;
        _shoppingCartSubTotalService = shoppingCartSubTotalService;
        _pictureService = pictureService;
        _productService = productService;
        _auctionService = auctionService;
        _currencyService = currencyService;
        _shoppingCartSettings = shoppingCartSettings;
        _productReservationService = productReservationService;
        _taxSettings = taxSettings;
        _mediaSettings = mediaSettings;
    }

    public async Task<AddToCartModel> Handle(GetAddToCart request, CancellationToken cancellationToken)
    {
        var model = new AddToCartModel {
            AttributeDescription =
                await _productAttributeFormatter.FormatAttributes(request.Product, request.Attributes,
                    request.CalculationContext(),
                    request.Language, request.Host),
            ProductSeName = request.Product.GetSeName(request.Language.Id),
            CartType = request.CartType,
            ProductId = request.Product.Id,
            ProductName = request.Product.GetTranslation(x => x.Name, request.Language.Id),
            Quantity = request.Quantity
        };

        //reservation info
        if (request.Product.ProductTypeId == ProductType.Reservation)
        {
            var storeTimeZone = await _productReservationService.GetTimeZone(request.Product);
            if (request.EndDate == default(DateTime) || request.EndDate == null)
                model.ReservationInfo =
                    string.Format(_translationService.GetResource("ShoppingCart.Reservation.StartDate"),
                        request.StartDate?.FormatReservationDate(storeTimeZone, _shoppingCartSettings.ReservationDateFormat));
            else
                model.ReservationInfo = string.Format(_translationService.GetResource("ShoppingCart.Reservation.Date"),
                    request.StartDate?.FormatReservationDate(storeTimeZone, _shoppingCartSettings.ReservationDateFormat),
                    request.EndDate?.FormatReservationDate(storeTimeZone, _shoppingCartSettings.ReservationDateFormat));

            if (!string.IsNullOrEmpty(request.Parameter))
                model.ReservationInfo += "<br>" +
                                         string.Format(
                                             _translationService.GetResource("ShoppingCart.Reservation.Option"),
                                             WebUtility.HtmlEncode(request.Parameter));
            if (!string.IsNullOrEmpty(request.Duration))
                model.ReservationInfo += "<br>" +
                                         string.Format(
                                             _translationService.GetResource("ShoppingCart.Reservation.Duration"),
                                             WebUtility.HtmlEncode(request.Duration));
        }

        if (request.CartType != ShoppingCartType.Auctions && request.ShoppingCartItem != null)
        {
            model.ItemQuantity = request.Quantity;

            //unit prices
            if (request.Product.CallForPrice)
            {
                model.Price = _translationService.GetResource("Products.CallForPrice");
            }
            else
            {
                var productprices = await _taxService.GetProductPrice(request.Product,
                    (await _pricingService.GetUnitPrice(request.ShoppingCartItem, request.Product, request.Customer, request.Store,
                        request.Currency)).unitprice,
                        request.TaxDisplayType == TaxDisplayType.IncludingTax, request.Customer, request.Store);
                model.Price = !request.CustomerEnteredPrice.HasValue
                    ? _priceFormatter.FormatPrice(productprices.productprice, request.Currency)
                    : _priceFormatter.FormatPrice(request.CustomerEnteredPrice.Value, request.Currency);
                model.DecimalPrice = request.CustomerEnteredPrice ?? productprices.productprice;
                model.TotalPrice =
                    _priceFormatter.FormatPrice(productprices.productprice * request.ShoppingCartItem.Quantity,
                        request.Currency);
            }

            //picture
            model.Picture = await PrepareCartItemPicture(request);
        }
        else
        {
            model.Picture = await PrepareCartItemPicture(request);
        }

        var cart = await _shoppingCartService.GetShoppingCart(request.Customer, request.Store.Id, request.CartType);

        if (request.CartType != ShoppingCartType.Auctions)
        {
            model.TotalItems = cart.Sum(x => x.Quantity);
        }
        else
        {
            model.TotalItems = 0;
            var grouped = (await _auctionService.GetBidsByCustomerId(request.Customer.Id)).GroupBy(x => x.ProductId);
            foreach (var item in grouped)
            {
                var p = await _productService.GetProductById(item.Key);
                if (p != null && p.AvailableEndDateTimeUtc > DateTime.UtcNow) model.TotalItems++;
            }
        }


        switch (request.CartType)
        {
            case ShoppingCartType.ShoppingCart:
            {
                var subTotalIncludingTax = request.TaxDisplayType == TaxDisplayType.IncludingTax &&
                                           !_taxSettings.ForceTaxExclusionFromOrderSubtotal;
                var shoppingCartSubTotal =
                    await _shoppingCartSubTotalService.GetShoppingCartSubTotal(cart,
                        request.CalculationContext(), subTotalIncludingTax);
                model.SubTotalIncludingTax = subTotalIncludingTax;
                model.SubTotal =
                    _priceFormatter.FormatPrice(shoppingCartSubTotal.SubTotalWithoutDiscount, request.Currency);
                model.DecimalSubTotal = shoppingCartSubTotal.SubTotalWithoutDiscount;
                if (shoppingCartSubTotal.DiscountAmount > 0)
                    model.SubTotalDiscount =
                        _priceFormatter.FormatPrice(-shoppingCartSubTotal.DiscountAmount, request.Currency);

                break;
            }
            case ShoppingCartType.Auctions:
                model.IsAuction = true;
                model.HighestBidValue =
                    await _currencyService.ConvertFromPrimaryStoreCurrency(request.Product.HighestBid,
                        request.Currency);
                model.HighestBid = _priceFormatter.FormatPrice(model.HighestBidValue, request.Currency);
                model.EndTime = request.Product.AvailableEndDateTimeUtc;
                break;
        }

        return model;
    }

    private async Task<PictureModel> PrepareCartItemPicture(GetAddToCart request)
    {
        var sciPicture = await request.Product.GetProductPicture(request.Attributes, _productService, _pictureService);
        return new PictureModel {
            Id = sciPicture?.Id,
            ImageUrl = await _pictureService.GetPictureUrl(sciPicture, _mediaSettings.AddToCartThumbPictureSize),
            Title = string.Format(_translationService.GetResource("Media.Product.ImageLinkTitleFormat"),
                request.Product.Name),
            AlternateText = string.Format(_translationService.GetResource("Media.Product.ImageAlternateTextFormat"),
                request.Product.Name)
        };
    }
}