using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Checkout.CheckoutAttributes;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Domain.Stores;
using Grand.Domain.Tax;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class PlaceOrderCommandHandlerAuctionTests
{
    [TestMethod]
    public async Task UpdateBids_LinksTheWinningBidOfTheCartProductToTheOrder()
    {
        //Arrange
        var customer = new Customer { Id = "winner" };
        var winningBid = new Bid { ProductId = "p1", CustomerId = "winner", Amount = 20, Win = true };
        var earlierBid = new Bid { ProductId = "p1", CustomerId = "winner", Amount = 10 };
        var auctionService = new Mock<IAuctionService>();
        auctionService.Setup(x => x.GetBidsByProductId("p1", It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<Bid>(new[] { earlierBid, winningBid }, 0, int.MaxValue));
        var handler = new TestHandler(auctionService.Object);
        var details = new PlaceOrderContainer {
            Host = new DomainHost(),
            WorkingLanguage = new Language(),
            Context = new CalculationContext(customer, new Store(), new Currency(), TaxDisplayType.IncludingTax),
            Customer = customer,
            Store = new Store(),
            Cart = [
                new ShoppingCartItem {
                    Id = "cart-item", ProductId = "p1", ShoppingCartTypeId = ShoppingCartType.Auctions
                }
            ]
        };

        //Act
        await handler.RunUpdateBids(new Order { Id = "order1" }, details);

        //Assert
        Assert.AreEqual("order1", winningBid.OrderId);
        Assert.IsNull(earlierBid.OrderId);
        auctionService.Verify(x => x.UpdateBid(winningBid), Times.Once);
    }

    [TestMethod]
    public async Task UpdateBids_DoesNotRelinkABidOfAnEarlierOrder()
    {
        //Arrange
        var customer = new Customer { Id = "winner" };
        var earlierWin = new Bid { ProductId = "p1", CustomerId = "winner", Amount = 20, Win = true, OrderId = "order1" };
        var auctionService = new Mock<IAuctionService>();
        auctionService.Setup(x => x.GetBidsByProductId("p1", It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new PagedList<Bid>(new[] { earlierWin }, 0, int.MaxValue));
        var handler = new TestHandler(auctionService.Object);
        var details = new PlaceOrderContainer {
            Host = new DomainHost(),
            WorkingLanguage = new Language(),
            Context = new CalculationContext(customer, new Store(), new Currency(), TaxDisplayType.IncludingTax),
            Customer = customer,
            Store = new Store(),
            Cart = [
                new ShoppingCartItem {
                    Id = "cart-item", ProductId = "p1", ShoppingCartTypeId = ShoppingCartType.Auctions
                }
            ]
        };

        //Act
        await handler.RunUpdateBids(new Order { Id = "order2" }, details);

        //Assert
        Assert.AreEqual("order1", earlierWin.OrderId);
        auctionService.Verify(x => x.UpdateBid(It.IsAny<Bid>()), Times.Never);
    }

    private class TestHandler(IAuctionService auctionService) : PlaceOrderCommandHandler(
        new Mock<IOrderService>().Object, new Mock<ILanguageService>().Object,
        new Mock<IProductService>().Object, new Mock<IInventoryManageService>().Object,
        new Mock<IPaymentService>().Object, new Mock<IPaymentTransactionService>().Object,
        new Mock<IPaymentTransactionHistoryService>().Object,
        new Mock<ILogger<PlaceOrderCommandHandler>>().Object, new Mock<IOrderCalculationService>().Object,
        new Mock<IShoppingCartSubTotalService>().Object, new Mock<IShoppingCartShippingService>().Object,
        new Mock<IShoppingCartTaxService>().Object,
        new Mock<IPricingService>().Object, new Mock<IProductAttributeFormatter>().Object,
        new Mock<IGiftVoucherService>().Object, new Mock<ICheckoutAttributeFormatter>().Object,
        new Mock<ITaxService>().Object, new Mock<ICustomerService>().Object,
        new Mock<IGroupService>().Object, new Mock<ICatalogMessageProviderService>().Object,
        new Mock<IVendorService>().Object, new Mock<ISalesEmployeeService>().Object,
        new Mock<ICurrencyService>().Object,
        new Mock<IAffiliateService>().Object, new Mock<IMediator>().Object,
        new Mock<IProductReservationService>().Object, auctionService,
        new Mock<ICountryService>().Object, new Mock<IShoppingCartValidator>().Object,
        new Mock<IOrderApprovalService>().Object,
        new Mock<IOrderPlacementService>().Object, new Mock<ICheckoutClaimService>().Object,
        new InMemoryResourceLock(), new Mock<IRecurringPaymentService>().Object,
        new Mock<ITranslationService>().Object, new ShippingSettings(),
        new ShoppingCartSettings(), new PaymentSettings(), new OrderSettings(), new OidcLoginConfig(),
        new TaxSettings())
    {
        public Task RunUpdateBids(Order order, PlaceOrderContainer details)
        {
            return UpdateBids(order, details);
        }
    }
}
