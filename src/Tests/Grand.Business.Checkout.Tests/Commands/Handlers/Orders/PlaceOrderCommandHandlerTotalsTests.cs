using Grand.Business.Catalog.Services.Prices;
using Grand.Business.Catalog.Services.Tax;
using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Checkout.Services.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Checkout.CheckoutAttributes;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Discounts;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Domain.Stores;
using Grand.Domain.Tax;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.TypeConverters;
using Grand.Infrastructure.TypeConverters.Converter;
using Grand.Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

/// <summary>
///     From the cart to the amounts of the saved order. The handler, the order preparation and every calculation
///     service between them are the real ones; mocked are only what they read from and write to
/// </summary>
[TestClass]
public class PlaceOrderCommandHandlerTotalsTests
{
    private const string StoreId = "store";
    private const double Precision = 0.000001;

    private readonly Mock<IProductService> _productService = new();
    private readonly Mock<IDiscountService> _discountService = new();
    private readonly Mock<IDiscountValidationService> _discountValidationService = new();
    private readonly Mock<IDiscountHandlerService> _discountHandlerService = new();
    private readonly Mock<ICheckoutAttributeParser> _checkoutAttributeParser = new();
    private readonly Mock<IGiftVoucherService> _giftVoucherService = new();
    private readonly Mock<ILoyaltyPointsService> _loyaltyPointsService = new();
    private readonly Mock<IPaymentService> _paymentService = new();
    private readonly Mock<IPaymentTransactionService> _paymentTransactionService = new();
    private readonly TaxSettings _taxSettings;
    private readonly Customer _customer;
    private readonly PlaceOrderCommandHandler _handler;

    private Currency _currency = new() { Id = "usd", CurrencyCode = "USD", Rate = 1, NumberDecimal = 2 };
    private Order? _order;
    private PlaceOrderContainer? _claimedDetails;
    private double _chargedAmount;

    public PlaceOrderCommandHandlerTotalsTests()
    {
        //the selected shipping option and the checkout attributes are read from the customer's user fields
        new WebTypeConverter().Register();

        //a cart of 2 x 100 at 20% tax and 1 x 50 at 10% tax, shipping 10 and a payment fee of 5, both at 20% tax
        AddProduct("desk", 100, "standard");
        AddProduct("lamp", 50, "reduced");
        _customer = new Customer {
            Id = "buyer",
            BillingAddress = new Address { Email = "buyer@shop.example" },
            ShippingAddress = new Address { Email = "buyer@shop.example" },
            ShoppingCartItems = { CartLine("desk", 2), CartLine("lamp", 1) }
        };
        SelectShippingOption(10);
        SetUserField(SystemCustomerFieldNames.SelectedPaymentMethod, "Payments.Test", StoreId);

        _taxSettings = new TaxSettings {
            TaxDisplayType = TaxDisplayType.ExcludingTax,
            ShippingIsTaxable = true,
            ShippingTaxCategoryId = "standard",
            PaymentMethodAdditionalFeeIsTaxable = true,
            PaymentMethodAdditionalFeeTaxCategoryId = "standard"
        };
        var shoppingCartSettings = new ShoppingCartSettings { RoundPrices = true };
        var catalogSettings = new CatalogSettings();
        var shippingSettings = new ShippingSettings();

        var currencyService = new Mock<ICurrencyService>();
        currencyService.Setup(x => x.GetPrimaryStoreCurrency())
            .ReturnsAsync(new Currency { CurrencyCode = "USD", Rate = 1, NumberDecimal = 2 });
        currencyService.Setup(x => x.GetPrimaryExchangeRateCurrency())
            .ReturnsAsync(new Currency { CurrencyCode = "USD", Rate = 1, NumberDecimal = 2 });
        currencyService.Setup(x => x.ConvertFromPrimaryStoreCurrency(It.IsAny<double>(), It.IsAny<Currency>()))
            .ReturnsAsync((double amount, Currency currency) => amount * currency.Rate);
        currencyService.Setup(x => x.ConvertToPrimaryStoreCurrency(It.IsAny<double>(), It.IsAny<Currency>()))
            .ReturnsAsync((double amount, Currency currency) => amount / currency.Rate);

        var groupService = new Mock<IGroupService>();
        groupService.Setup(x => x.GetAllByIds(It.IsAny<string[]>())).ReturnsAsync([]);

        var taxProvider = new Mock<ITaxProvider>();
        taxProvider.Setup(x => x.SystemName).Returns("Tax.Test");
        taxProvider.Setup(x => x.GetTaxRate(It.IsAny<TaxRequest>())).ReturnsAsync((TaxRequest request) =>
            new TaxResult { TaxRate = request.TaxCategoryId == "standard" ? 20 : 10 });

        _discountHandlerService.Setup(x => x.GetDiscountAmount(It.IsAny<Product>(), It.IsAny<Customer>(),
                It.IsAny<Store>(), It.IsAny<Currency>(), It.IsAny<double>()))
            .ReturnsAsync((new List<ApplyDiscount>(), 0));
        _discountService.Setup(x => x.GetPreferredDiscount(It.IsAny<IList<ApplyDiscount>>(), It.IsAny<Customer>(),
                It.IsAny<Currency>(), It.IsAny<double>()))
            .ReturnsAsync((new List<ApplyDiscount>(), 0));
        _discountValidationService.Setup(x => x.ValidateDiscount(It.IsAny<Discount>(), It.IsAny<Customer>(),
                It.IsAny<Store>(), It.IsAny<Currency>()))
            .ReturnsAsync(new DiscountValidationResult { IsValid = true });
        _checkoutAttributeParser.Setup(x => x.ParseCheckoutAttributeValue(It.IsAny<IList<CustomAttribute>>()))
            .ReturnsAsync([]);

        var paymentProvider = new Mock<IPaymentProvider>();
        paymentProvider.Setup(x => x.SystemName).Returns("Payments.Test");
        _paymentService.Setup(x => x.LoadPaymentMethodBySystemName("Payments.Test")).Returns(paymentProvider.Object);
        _paymentService.Setup(x => x.GetAdditionalHandlingFee(It.IsAny<IList<ShoppingCartItem>>(), "Payments.Test"))
            .ReturnsAsync(5);
        PaymentTransaction? transaction = null;
        _paymentTransactionService.Setup(x => x.InsertPaymentTransaction(It.IsAny<PaymentTransaction>()))
            .Callback<PaymentTransaction>(x => transaction = x);
        //the gateway takes the whole amount of the transaction
        _paymentService.Setup(x => x.ProcessPayment(It.IsAny<PaymentTransaction>()))
            .ReturnsAsync(() =>
            {
                _chargedAmount = transaction!.TransactionAmount;
                return new ProcessPaymentResult {
                    NewPaymentTransactionStatus = TransactionStatus.Paid, PaidAmount = _chargedAmount
                };
            });

        var pricingService = new PricingService(_productService.Object, new Mock<IMediator>().Object,
            currencyService.Object, _discountHandlerService.Object, shoppingCartSettings, catalogSettings);
        var taxService = new TaxService(groupService.Object, new Mock<ICountryService>().Object, [taxProvider.Object],
            new Mock<ILogger<TaxService>>().Object, _taxSettings,
            new TaxProviderSettings { ActiveTaxProviderSystemName = "Tax.Test" }, new CustomerSettings(),
            new AddressSettings());
        var subTotalService = new ShoppingCartSubTotalService(pricingService, taxService,
            _checkoutAttributeParser.Object, _discountService.Object, _discountValidationService.Object,
            _productService.Object, currencyService.Object, shoppingCartSettings, catalogSettings);
        var shippingService = new ShoppingCartShippingService(subTotalService, taxService,
            new Mock<IShippingService>().Object, _discountService.Object, _discountValidationService.Object,
            currencyService.Object, groupService.Object, shippingSettings, shoppingCartSettings, catalogSettings);
        var taxTotalService = new ShoppingCartTaxService(subTotalService, shippingService, _paymentService.Object,
            taxService, _taxSettings, shoppingCartSettings);
        var loyaltyPointsService = new LoyaltyPointsCalculationService(_loyaltyPointsService.Object,
            currencyService.Object, new LoyaltyPointsSettings { Enabled = true, ExchangeRate = 0.5 },
            shoppingCartSettings);
        var calculationService = new OrderCalculationService(subTotalService, shippingService, taxTotalService,
            loyaltyPointsService, taxService, _paymentService.Object, _discountService.Object,
            _discountValidationService.Object, _giftVoucherService.Object, shoppingCartSettings, catalogSettings);

        var customerService = new Mock<ICustomerService>();
        customerService.Setup(x => x.GetCustomerById("buyer")).ReturnsAsync(_customer);

        var validator = new Mock<IShoppingCartValidator>();
        validator.Setup(x => x.GetShoppingCartWarnings(It.IsAny<IList<ShoppingCartItem>>(),
                It.IsAny<IList<CustomAttribute>>(), It.IsAny<CalculationContext>(), It.IsAny<Language>(),
                It.IsAny<bool>(), It.IsAny<bool>()))
            .ReturnsAsync([]);
        validator.Setup(x => x.GetShoppingCartItemWarnings(It.IsAny<Customer>(), It.IsAny<ShoppingCartItem>(),
                It.IsAny<Product>(), It.IsAny<ShoppingCartValidatorOptions>(), It.IsAny<Language>()))
            .ReturnsAsync([]);

        var placementService = new Mock<IOrderPlacementService>();
        placementService.Setup(x => x.Evaluate(It.IsAny<IList<ShoppingCartItem>>(), It.IsAny<CalculationContext>(),
                It.IsAny<Language>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderPlacementEvaluation(OrderPlacementDecision.Allow, []));

        var claimService = new Mock<ICheckoutClaimService>();
        claimService.Setup(x => x.Claim(It.IsAny<PlaceOrderContainer>(), It.IsAny<string>(),
                It.IsAny<IReadOnlyDictionary<string, string>>()))
            .Callback<PlaceOrderContainer, string, IReadOnlyDictionary<string, string>>((details, _, _) =>
                _claimedDetails = details)
            .ReturnsAsync(new CheckoutClaim {
                OrderId = "order", OrderCode = "CODE1", CustomerId = "buyer", StoreId = StoreId, Succeeded = true
            });

        var orderService = new Mock<IOrderService>();
        orderService.Setup(x => x.InsertOrder(It.IsAny<Order>())).Callback<Order>(x => _order = x);

        var mediator = new Mock<IMediator>();
        mediator.Setup(x => x.Send(It.IsAny<PrepareOrderCodeCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("CODE1");

        _handler = new PlaceOrderCommandHandler(orderService.Object, new Mock<ILanguageService>().Object,
            _productService.Object, new Mock<IInventoryManageService>().Object, _paymentService.Object,
            _paymentTransactionService.Object, new Mock<IPaymentTransactionHistoryService>().Object,
            new Mock<ILogger<PlaceOrderCommandHandler>>().Object, calculationService, subTotalService,
            shippingService, taxTotalService, pricingService, new Mock<IProductAttributeFormatter>().Object,
            _giftVoucherService.Object, new Mock<ICheckoutAttributeFormatter>().Object, taxService,
            customerService.Object, groupService.Object, new Mock<ICatalogMessageProviderService>().Object,
            new Mock<IVendorService>().Object, new Mock<ISalesEmployeeService>().Object, currencyService.Object,
            new Mock<IAffiliateService>().Object, mediator.Object, new Mock<IProductReservationService>().Object,
            new Mock<IAuctionService>().Object, new Mock<ICountryService>().Object, validator.Object,
            new Mock<IOrderApprovalService>().Object, placementService.Object, claimService.Object,
            new InMemoryResourceLock(), new Mock<IRecurringPaymentService>().Object,
            new Mock<ITranslationService>().Object, shippingSettings, shoppingCartSettings,
            new PaymentSettings { ActivePaymentProviderSystemNames = ["Payments.Test"] }, new OrderSettings(),
            new OidcLoginConfig(), _taxSettings);
    }

    [TestMethod]
    public async Task Handle_CartWithShippingFeeAndTwoTaxRates_SavesAndChargesTheCalculatedAmounts()
    {
        var order = await PlaceOrder();

        AssertAmount(250, order.OrderSubtotalExclTax);
        AssertAmount(295, order.OrderSubtotalInclTax);
        AssertAmount(10, order.OrderShippingExclTax);
        AssertAmount(12, order.OrderShippingInclTax);
        AssertAmount(5, order.PaymentMethodAdditionalFeeExclTax);
        AssertAmount(6, order.PaymentMethodAdditionalFeeInclTax);
        AssertAmount(48, order.OrderTax);
        AssertTaxes(order, (10, 5), (20, 43));
        AssertAmount(313, order.OrderTotal);
        AssertAmount(313, _chargedAmount);
        AssertAmount(313, order.PaidAmount);
        Assert.AreEqual(PaymentStatus.Paid, order.PaymentStatusId);
    }

    [TestMethod]
    public async Task Handle_CartWithTwoLines_SavesEachLineWithItsOwnPriceAndTaxRate()
    {
        var order = await PlaceOrder();

        Assert.HasCount(2, order.OrderItems);
        var desk = order.OrderItems.Single(x => x.ProductId == "desk");
        Assert.AreEqual(2, desk.Quantity);
        AssertAmount(20, desk.TaxRate);
        AssertAmount(100, desk.UnitPriceExclTax);
        AssertAmount(120, desk.UnitPriceInclTax);
        AssertAmount(200, desk.PriceExclTax);
        AssertAmount(240, desk.PriceInclTax);
        var lamp = order.OrderItems.Single(x => x.ProductId == "lamp");
        AssertAmount(10, lamp.TaxRate);
        AssertAmount(50, lamp.PriceExclTax);
        AssertAmount(55, lamp.PriceInclTax);
    }

    [TestMethod]
    public async Task Handle_PricesEnteredWithTax_SavesTheSameAmounts()
    {
        _taxSettings.PricesIncludeTax = true;
        AddProduct("desk", 120, "standard");
        AddProduct("lamp", 55, "reduced");

        var order = await PlaceOrder();

        AssertAmount(250, order.OrderSubtotalExclTax);
        AssertAmount(295, order.OrderSubtotalInclTax);
        AssertAmount(48, order.OrderTax);
        AssertAmount(313, order.OrderTotal);
        var desk = order.OrderItems.Single(x => x.ProductId == "desk");
        AssertAmount(100, desk.UnitPriceExclTax);
        AssertAmount(120, desk.UnitPriceInclTax);
    }

    [TestMethod]
    public async Task Handle_ProductDiscount_LowersTheLineAndTheOrderTotals()
    {
        _discountHandlerService.Setup(x => x.GetDiscountAmount(It.Is<Product>(p => p.Id == "desk"),
                It.IsAny<Customer>(), It.IsAny<Store>(), It.IsAny<Currency>(), 100))
            .ReturnsAsync((new List<ApplyDiscount> { new() { DiscountId = "desk-discount" } }, 10));

        var order = await PlaceOrder();

        var desk = order.OrderItems.Single(x => x.ProductId == "desk");
        AssertAmount(100, desk.UnitPriceWithoutDiscExclTax);
        AssertAmount(90, desk.UnitPriceExclTax);
        AssertAmount(180, desk.PriceExclTax);
        AssertAmount(216, desk.PriceInclTax);
        AssertAmount(20, desk.DiscountAmountExclTax);
        AssertAmount(24, desk.DiscountAmountInclTax);
        AssertAmount(230, order.OrderSubtotalExclTax);
        AssertAmount(271, order.OrderSubtotalInclTax);
        AssertAmount(44, order.OrderTax);
        AssertAmount(289, order.OrderTotal);
        CollectionAssert.AreEqual(new[] { "desk-discount" }, ClaimedDiscounts());
    }

    [TestMethod]
    public async Task Handle_CheckoutAttribute_IsAddedToTheSubtotalAndTaxed()
    {
        var wrapping = new CheckoutAttribute { Id = "wrapping", TaxCategoryId = "standard" };
        _checkoutAttributeParser.Setup(x => x.ParseCheckoutAttributeValue(It.IsAny<IList<CustomAttribute>>()))
            .ReturnsAsync([(wrapping, new CheckoutAttributeValue { PriceAdjustment = 10 })]);

        var order = await PlaceOrder();

        AssertAmount(260, order.OrderSubtotalExclTax);
        AssertAmount(307, order.OrderSubtotalInclTax);
        AssertAmount(50, order.OrderTax);
        AssertAmount(325, order.OrderTotal);
    }

    [TestMethod]
    public async Task Handle_OrderDiscountsGiftVoucherAndLoyaltyPoints_AreTakenOffInTurn()
    {
        //10% off the subtotal, then 10% off the total
        AddOrderDiscount(DiscountType.AssignedToOrderSubTotal, "subtotal-discount", 10);
        AddOrderDiscount(DiscountType.AssignedToOrderTotal, "total-discount", 10);
        var voucher = new GiftVoucher { Amount = 70, CurrencyCode = "USD", IsGiftVoucherActivated = true };
        SetUserField(SystemCustomerFieldNames.GiftVoucherCoupons, "GIFT");
        _giftVoucherService.Setup(x => x.GetAllGiftVouchers(It.IsAny<string>(), It.IsAny<DateTime?>(),
                It.IsAny<DateTime?>(), true, "GIFT", It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<string>()))
            .ReturnsAsync(new PagedList<GiftVoucher> { voucher });
        //100 points worth 0.5 each
        SetUserField(SystemCustomerFieldNames.UseLoyaltyPointsDuringCheckout, "true", StoreId);
        _loyaltyPointsService.Setup(x => x.GetLoyaltyPointsBalance("buyer", StoreId)).ReturnsAsync(100);

        var order = await PlaceOrder();

        AssertAmount(250, order.OrderSubtotalExclTax);
        AssertAmount(295, order.OrderSubtotalInclTax);
        AssertAmount(25, order.OrderSubTotalDiscountExclTax);
        AssertAmount(29.5, order.OrderSubTotalDiscountInclTax);
        AssertAmount(43.5, order.OrderTax);
        AssertTaxes(order, (10, 4.5), (20, 39));
        //225 + 10 shipping + 5 fee + 43.5 tax = 283.5, of which 10% is the order discount
        AssertAmount(28.35, order.OrderDiscount);
        var applied = _claimedDetails!.AppliedGiftVouchers.Single();
        AssertAmount(70, applied.AmountCanBeUsed);
        Assert.AreEqual(100, order.RedeemedLoyaltyPoints);
        AssertAmount(50, order.RedeemedLoyaltyPointsAmount);
        AssertAmount(135.15, order.OrderTotal);
        AssertAmount(135.15, _chargedAmount);
        CollectionAssert.AreEqual(new[] { "subtotal-discount", "total-discount" }, ClaimedDiscounts());
    }

    [TestMethod]
    public async Task Handle_CustomerCurrency_SavesTheAmountsInIt()
    {
        _currency = new Currency { Id = "eur", CurrencyCode = "EUR", Rate = 2, NumberDecimal = 2, Published = true };
        //the rate provider and the payment method answer in the customer's currency
        SelectShippingOption(20);
        _paymentService.Setup(x => x.GetAdditionalHandlingFee(It.IsAny<IList<ShoppingCartItem>>(), "Payments.Test"))
            .ReturnsAsync(10);

        var order = await PlaceOrder();

        Assert.AreEqual("EUR", order.CustomerCurrencyCode);
        Assert.AreEqual("USD", order.PrimaryCurrencyCode);
        AssertAmount(2, order.CurrencyRate);
        AssertAmount(500, order.OrderSubtotalExclTax);
        AssertAmount(590, order.OrderSubtotalInclTax);
        AssertAmount(96, order.OrderTax);
        AssertAmount(626, order.OrderTotal);
        AssertAmount(200, order.OrderItems.Single(x => x.ProductId == "desk").UnitPriceExclTax);
    }

    private static ShoppingCartItem CartLine(string productId, int quantity)
    {
        return new ShoppingCartItem {
            Id = "line-" + productId, ProductId = productId, Quantity = quantity, StoreId = StoreId,
            ShoppingCartTypeId = ShoppingCartType.ShoppingCart, IsShipEnabled = true
        };
    }

    private async Task<Order> PlaceOrder()
    {
        var command = new PlaceOrderCommand {
            Context = new CalculationContext(_customer, new Store { Id = StoreId }, _currency,
                TaxDisplayType.ExcludingTax),
            Language = new Language { Id = "en" },
            Host = new DomainHost { Url = "https://shop.example/" }
        };

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.IsEmpty(result.Errors, string.Join(", ", result.Errors));
        Assert.IsNotNull(_order);
        return _order;
    }

    private void AddProduct(string id, double price, string taxCategoryId)
    {
        _productService.Setup(x => x.GetProductById(id, false))
            .ReturnsAsync(new Product { Id = id, Price = price, TaxCategoryId = taxCategoryId, IsShipEnabled = true });
    }

    private void SelectShippingOption(double rate)
    {
        var option = new ShippingOption { Name = "Ground", Rate = rate };
        var value = (string)new ShippingOptionTypeConverter().ConvertTo(null, null, option, typeof(string))!;
        SetUserField(SystemCustomerFieldNames.SelectedShippingOption, value, StoreId);
    }

    private void SetUserField(string key, string value, string storeId = "")
    {
        var field = _customer.UserFields.FirstOrDefault(x => x.Key == key && x.StoreId == storeId);
        if (field != null)
            field.Value = value;
        else
            _customer.UserFields.Add(new UserField { Key = key, Value = value, StoreId = storeId });
    }

    private void AddOrderDiscount(DiscountType type, string id, double percent)
    {
        _discountService.Setup(x => x.GetActiveDiscountsByContext(type, StoreId, "USD"))
            .ReturnsAsync([new Discount { Id = id, DiscountTypeId = type }]);
        _discountService.Setup(x => x.GetPreferredDiscount(
                It.Is<IList<ApplyDiscount>>(d => d.Any(a => a.DiscountId == id)), It.IsAny<Customer>(),
                It.IsAny<Currency>(), It.IsAny<double>()))
            .ReturnsAsync((IList<ApplyDiscount> discounts, Customer _, Currency _, double amount) =>
                (discounts.ToList(), amount * percent / 100));
    }

    private string?[] ClaimedDiscounts()
    {
        return _claimedDetails!.AppliedDiscounts.Select(x => x.DiscountId).ToArray();
    }

    private static void AssertTaxes(Order order, params (double Percent, double Amount)[] expected)
    {
        var taxes = order.OrderTaxes.OrderBy(x => x.Percent).ToList();
        Assert.HasCount(expected.Length, taxes);
        for (var i = 0; i < expected.Length; i++)
        {
            AssertAmount(expected[i].Percent, taxes[i].Percent);
            AssertAmount(expected[i].Amount, taxes[i].Amount);
        }
    }

    private static void AssertAmount(double expected, double actual)
    {
        Assert.AreEqual(expected, actual, Precision);
    }
}
