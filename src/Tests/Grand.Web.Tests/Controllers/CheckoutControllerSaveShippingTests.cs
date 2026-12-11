using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Domain.Tax;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Controllers;
using Grand.Web.Features.Models.Checkout;
using Grand.Web.Models.Checkout;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

[TestClass]
public class CheckoutControllerSaveShippingTests
{
    private readonly Customer _customer;
    private readonly Mock<ICustomerService> _customerService = new();
    private readonly Mock<IMediator> _mediator = new();
    private readonly Mock<IPickupPointService> _pickupPointService = new();
    private readonly ShippingSettings _shippingSettings = new();
    private readonly CheckoutController _controller;

    public CheckoutControllerSaveShippingTests()
    {
        //the rate of the home address was chosen, and the customer goes on to ship abroad
        var home = new Address { Id = "home", CountryId = "PL", AddressType = AddressType.Any };
        _customer = new Customer { Id = "buyer", ShippingAddress = home };
        _customer.Addresses.Add(home);
        _customer.Addresses.Add(new Address { Id = "abroad", CountryId = "US", AddressType = AddressType.Any });

        var work = new Mock<IWorkContext>();
        work.Setup(w => w.CurrentCustomer).Returns(_customer);
        work.Setup(w => w.WorkingLanguage).Returns(new Language { Id = "en" });
        work.Setup(w => w.WorkingCurrency).Returns(new Currency { Id = "c1", CurrencyCode = "EUR" });
        work.Setup(w => w.TaxDisplayType).Returns(TaxDisplayType.IncludingTax);
        var storeContext = new Mock<IStoreContext>();
        storeContext.Setup(s => s.CurrentStore).Returns(new Grand.Domain.Stores.Store { Id = "s1" });
        var context = new Mock<IContextAccessor>();
        context.Setup(c => c.WorkContext).Returns(work.Object);
        context.Setup(c => c.StoreContext).Returns(storeContext.Object);

        var cart = new List<ShoppingCartItem> { new() { ProductId = "p1", Quantity = 1, IsShipEnabled = true } };
        var cartService = new Mock<IShoppingCartService>();
        cartService.Setup(s => s.GetShoppingCart(_customer, "s1", It.IsAny<ShoppingCartType[]>()))
            .ReturnsAsync(cart);

        _mediator.Setup(m => m.Send(It.IsAny<GetBillingAddress>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutBillingAddressModel());
        _mediator.Setup(m => m.Send(It.IsAny<GetShippingMethod>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutShippingMethodModel());

        var translationService = new Mock<IRequestTranslationService>();
        translationService.Setup(t => t.GetResource(It.IsAny<string>())).Returns("{0}");

        _controller = new CheckoutController(context.Object, translationService.Object,
            _customerService.Object, new Mock<IGroupService>().Object, cartService.Object,
            new Mock<IShippingService>().Object, _pickupPointService.Object,
            new Mock<IPaymentService>().Object, new Mock<IPaymentTransactionService>().Object,
            new Mock<ILogger<CheckoutController>>().Object, new Mock<IOrderService>().Object, _mediator.Object,
            new Mock<IProductService>().Object, new Mock<IShoppingCartValidator>().Object,
            new Mock<IOrderApprovalService>().Object, new Mock<IOrderPlacementService>().Object,
            new Mock<IRecurringPaymentService>().Object, new OrderSettings(),
            new OidcLoginConfig(),
            new LoyaltyPointsSettings(), new PaymentSettings(), _shippingSettings, new AddressSettings()) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private void VerifyShippingSelectionCleared(Times times)
    {
        _customerService.Verify(s => s.ResetCheckoutData(_customer, "s1", false, false, false, true, false),
            times);
    }

    [TestMethod]
    public async Task SaveShipping_AnotherAddressBilledSeparately_DropsTheRateOfThePreviousAddress()
    {
        await _controller.SaveShipping(new AddressSettings(),
            new CheckoutShippingAddressModel { ShippingAddressId = "abroad", BillToTheSameAddress = false });

        Assert.AreEqual("abroad", _customer.ShippingAddress!.Id);
        VerifyShippingSelectionCleared(Times.Once());
    }

    [TestMethod]
    public async Task SaveShipping_AnotherAddressBilledToTheSameAddress_DropsTheRateOfThePreviousAddress()
    {
        await _controller.SaveShipping(new AddressSettings(),
            new CheckoutShippingAddressModel { ShippingAddressId = "abroad", BillToTheSameAddress = true });

        Assert.AreEqual("abroad", _customer.BillingAddress!.Id);
        VerifyShippingSelectionCleared(Times.Once());
    }

    [TestMethod]
    public async Task SaveShipping_AddressAfterPickUpInStore_DropsThePickupRate()
    {
        _shippingSettings.AllowPickUpInStore = true;

        await _controller.SaveShipping(new AddressSettings(),
            new CheckoutShippingAddressModel { ShippingAddressId = "abroad", PickUpInStore = false });

        VerifyShippingSelectionCleared(Times.Once());
    }

    [TestMethod]
    public async Task SaveShipping_PickUpInStore_KeepsThePickupRate()
    {
        _shippingSettings.AllowPickUpInStore = true;
        _pickupPointService.Setup(s => s.LoadActivePickupPoints("s1"))
            .ReturnsAsync(new List<PickupPoint> { new() { Id = "pp1", Name = "Shop", PickupFee = 5 } });

        await _controller.SaveShipping(new AddressSettings(),
            new CheckoutShippingAddressModel { PickUpInStore = true, PickupPointId = "pp1" });

        VerifyShippingSelectionCleared(Times.Never());
        _customerService.Verify(s => s.UpdateUserField(_customer, SystemCustomerFieldNames.SelectedShippingOption,
            It.Is<ShippingOption>(o => o.Rate == 5), "s1"), Times.Once);
    }
}
