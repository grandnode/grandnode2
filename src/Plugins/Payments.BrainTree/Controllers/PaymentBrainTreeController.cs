using Braintree;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Orders;
using Grand.Infrastructure;
using Grand.Web.Common.Controllers;
using Microsoft.AspNetCore.Mvc;
using Payments.BrainTree.Models;
using Payments.BrainTree.Validators;
using System.Globalization;
using System.Net;
using Environment = Braintree.Environment;
using Grand.Web.Common.Extensions;
using Grand.Web.Common.Localization;

namespace Payments.BrainTree.Controllers;

public class PaymentBrainTreeController : BasePaymentController
{
    private readonly BrainTreePaymentSettings _brainTreePaymentSettings;
    private readonly IOrderCalculationService _orderTotalCalculationService;
    private readonly IShoppingCartService _shoppingCartService;
    private readonly IContextAccessor _contextAccessor;
    private readonly IRequestTranslationService _translationService;

    public PaymentBrainTreeController(BrainTreePaymentSettings brainTreePaymentSettings,
        IOrderCalculationService orderTotalCalculationService,
        IShoppingCartService shoppingCartService,
        IContextAccessor contextAccessor,
        IRequestTranslationService translationService)
    {
        _brainTreePaymentSettings = brainTreePaymentSettings;
        _orderTotalCalculationService = orderTotalCalculationService;
        _shoppingCartService = shoppingCartService;
        _contextAccessor = contextAccessor;
        _translationService = translationService;
    }

    /// <summary>
    ///     Renders Braintree Hosted Fields with 3D Secure: the card is entered in fields hosted by
    ///     Braintree and only the resulting nonce is posted back to the store.
    /// </summary>
    public async Task<IActionResult> PaymentInfo()
    {
        var model = new PaymentInfoModel();

        var cart = await _shoppingCartService.GetCurrentCart(_contextAccessor,
            ShoppingCartType.ShoppingCart, ShoppingCartType.Auctions);

        if (!cart.Any())
            throw new Exception("Your cart is empty");

        //get settings
        var useSandBox = _brainTreePaymentSettings.UseSandBox;
        var merchantId = _brainTreePaymentSettings.MerchantId;
        var publicKey = _brainTreePaymentSettings.PublicKey;
        var privateKey = _brainTreePaymentSettings.PrivateKey;

        var gateway = new BraintreeGateway {
            Environment = useSandBox ? Environment.SANDBOX : Environment.PRODUCTION,
            MerchantId = merchantId,
            PublicKey = publicKey,
            PrivateKey = privateKey
        };

        ViewBag.ClientToken = await gateway.ClientToken.GenerateAsync();
        var orderTotal = (await _orderTotalCalculationService.GetShoppingCartTotal(cart,
            new CalculationContext(_contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore,
            _contextAccessor.WorkContext.WorkingCurrency, _contextAccessor.WorkContext.TaxDisplayType))).Total;
        //Braintree expects the amount with a dot as the decimal separator, whatever the working language
        ViewBag.OrderTotal = orderTotal?.ToString("0.00", CultureInfo.InvariantCulture);

        //the checkout posts the form back here when the payment info did not pass validation
        if (Request.Method != WebRequestMethods.Http.Post)
            return View("PaymentInfo", model);

        var form = await HttpContext.Request.ReadFormAsync();
        model.CardNonce = form["CardNonce"];

        var validator = new PaymentInfoValidator(_translationService);
        var results = await validator.ValidateAsync(model);
        if (!results.IsValid)
            model.Errors = string.Join(", ", results.Errors.Select(error => error.ErrorMessage));

        return View("PaymentInfo", model);
    }
}