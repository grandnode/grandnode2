using Braintree;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Orders;
using Grand.Infrastructure;
using Grand.Web.Common.Controllers;
using Microsoft.AspNetCore.Mvc;
using Payments.BrainTree.Models;
using Environment = Braintree.Environment;
using Grand.Web.Common.Extensions;

namespace Payments.BrainTree.Controllers;

public class PaymentBrainTreeController : BasePaymentController
{
    private readonly BrainTreePaymentSettings _brainTreePaymentSettings;
    private readonly IOrderCalculationService _orderTotalCalculationService;
    private readonly IShoppingCartService _shoppingCartService;
    private readonly IContextAccessor _contextAccessor;

    public PaymentBrainTreeController(BrainTreePaymentSettings brainTreePaymentSettings,
        IOrderCalculationService orderTotalCalculationService,
        IShoppingCartService shoppingCartService,
        IContextAccessor contextAccessor)
    {
        _brainTreePaymentSettings = brainTreePaymentSettings;
        _orderTotalCalculationService = orderTotalCalculationService;
        _shoppingCartService = shoppingCartService;
        _contextAccessor = contextAccessor;
    }

    /// <summary>
    ///     Renders Braintree Hosted Fields with 3D Secure: the card is entered in fields hosted by
    ///     Braintree and only the resulting nonce is posted back to the store.
    /// </summary>
    public async Task<IActionResult> PaymentInfo()
    {
        var cart = await _shoppingCartService.GetCurrentCart(_contextAccessor,
            ShoppingCartType.ShoppingCart);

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
        ViewBag.OrderTotal = (await _orderTotalCalculationService.GetShoppingCartTotal(cart,
            new CalculationContext(_contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore,
            _contextAccessor.WorkContext.WorkingCurrency, _contextAccessor.WorkContext.TaxDisplayType))).Total;

        return View("PaymentInfo", new PaymentInfoModel());
    }
}