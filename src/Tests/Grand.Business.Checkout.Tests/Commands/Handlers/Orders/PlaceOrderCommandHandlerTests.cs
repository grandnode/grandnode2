using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Commands.Messages.Common;
using Grand.Business.Core.Events.Checkout.Orders;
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
using Grand.Data;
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
public class PlaceOrderCommandHandlerTests
{
    private Mock<ICheckoutAttributeFormatter> _checkoutAttributeFormatterMock;
    private readonly Mock<ICustomerService> _customerService = new();
    private PlaceOrderCommandHandler _handler;

    public PlaceOrderCommandHandlerTests()
    {
        _checkoutAttributeFormatterMock = new Mock<ICheckoutAttributeFormatter>();
        var currencyService = new Mock<ICurrencyService>();
        currencyService.Setup(x => x.GetPrimaryStoreCurrency()).ReturnsAsync(new Currency { CurrencyCode = "USD", Rate = 1 });

        _handler = new PlaceOrderCommandHandler(new Mock<IOrderService>().Object, new Mock<ILanguageService>().Object,
            new Mock<IProductService>().Object, new Mock<IInventoryManageService>().Object,
            new Mock<IPaymentService>().Object, new Mock<IPaymentTransactionService>().Object,
            new Mock<IPaymentTransactionHistoryService>().Object,
            new Mock<ILogger<PlaceOrderCommandHandler>>().Object, new Mock<IOrderCalculationService>().Object,
            new Mock<IShoppingCartSubTotalService>().Object, new Mock<IShoppingCartShippingService>().Object,
            new Mock<IShoppingCartTaxService>().Object,
            new Mock<IPricingService>().Object, new Mock<IProductAttributeFormatter>().Object,
            new Mock<IGiftVoucherService>().Object, _checkoutAttributeFormatterMock.Object,
            new Mock<ITaxService>().Object, _customerService.Object,
            new Mock<IGroupService>().Object, new Mock<ICatalogMessageProviderService>().Object,
            new Mock<IVendorService>().Object, new Mock<ISalesEmployeeService>().Object, currencyService.Object,
            new Mock<IAffiliateService>().Object, new Mock<IMediator>().Object,
            new Mock<IProductReservationService>().Object, new Mock<IAuctionService>().Object,
            new Mock<ICountryService>().Object, new Mock<IShoppingCartValidator>().Object, new Mock<IOrderApprovalService>().Object,
            new Mock<IOrderPlacementService>().Object, new Mock<ICheckoutClaimService>().Object,
            new InMemoryResourceLock(), new Mock<IRecurringPaymentService>().Object,
            new Mock<ITranslationService>().Object, new ShippingSettings(),
            new ShoppingCartSettings(), new PaymentSettings(), new OrderSettings(), new OidcLoginConfig(),
            new TaxSettings());
    }

    [TestMethod]
    public async Task Handle_WithoutContext_ReturnsError()
    {
        //Act
        //null! only here: the handler's guard against a caller outside nullable checking is what is tested
        var result = await _handler.Handle(new PlaceOrderCommand { Context = null!, Language = null!, Host = null! },
            CancellationToken.None);

        //Assert
        Assert.IsNotEmpty(result.Errors);
        Assert.IsNull(result.PlacedOrder);
    }

    [TestMethod]
    public async Task Handle_WithoutLanguage_ReturnsError()
    {
        //Arrange
        var command = new PlaceOrderCommand {
            Context = new CalculationContext(new Customer(), new Store(), new Currency(), TaxDisplayType.IncludingTax),
            Host = new DomainHost { Url = "https://shop.example/" },
            //null! only here: the handler's guard against a caller outside nullable checking is what is tested
            Language = null!
        };

        //Act
        var result = await _handler.Handle(command, CancellationToken.None);

        //Assert
        Assert.IsTrue(result.Errors.Any(e => e.Contains(nameof(PlaceOrderCommand.Language))));
        Assert.IsNull(result.PlacedOrder);
    }

    [TestMethod]
    public async Task Handle_WithoutHost_ReturnsError()
    {
        //Arrange
        var command = new PlaceOrderCommand {
            Context = new CalculationContext(new Customer(), new Store(), new Currency(), TaxDisplayType.IncludingTax),
            Language = new Language { Id = "pl" },
            //null! only here: the handler's guard against a caller outside nullable checking is what is tested
            Host = null!
        };

        //Act
        var result = await _handler.Handle(command, CancellationToken.None);

        //Assert
        Assert.IsTrue(result.Errors.Any(e => e.Contains(nameof(PlaceOrderCommand.Host))));
        Assert.IsNull(result.PlacedOrder);
    }

    [TestMethod]
    public async Task Handle_PreparesDetailsFromTheCommand()
    {
        //Arrange
        var customer = new Customer { BillingAddress = new Address { Email = "buyer@shop.example" } };
        _customerService.Setup(x => x.GetCustomerById(It.IsAny<string>())).ReturnsAsync(customer);
        var command = new PlaceOrderCommand {
            Context = new CalculationContext(customer, new Store { Id = "store" }, new Currency { CurrencyCode = "EUR", Rate = 0.95 },
                TaxDisplayType.IncludingTax),
            Language = new Language { Id = "pl" },
            Host = new DomainHost { Url = "https://shop.example/" }
        };

        //Act
        var result = await _handler.Handle(command, CancellationToken.None);

        //Assert
        _checkoutAttributeFormatterMock.Verify(x => x.FormatAttributes(It.IsAny<IList<CustomAttribute>>(), command.Context,
            command.Language, command.Host, It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()),
            Times.Once);
        Assert.IsTrue(result.Errors.Any(e => e.Contains("Cart is empty")));
    }

    [TestMethod]
    public async Task Handle_CartClearedByAnEarlierRequest_ReturnsEmptyCartError()
    {
        //Arrange: the customer of this request was loaded while the cart was full; an earlier request has since placed
        //its order and cleared the cart in the database
        var customer = new Customer {
            Id = "buyer", BillingAddress = new Address { Email = "buyer@shop.example" },
            ShoppingCartItems = { new ShoppingCartItem { Id = "item", ProductId = "p1", Quantity = 1 } }
        };
        _customerService.Setup(x => x.GetCustomerById("buyer")).ReturnsAsync(new Customer {
            Id = "buyer", BillingAddress = new Address { Email = "buyer@shop.example" }
        });
        var command = new PlaceOrderCommand {
            Context = new CalculationContext(customer, new Store { Id = "store" }, new Currency { CurrencyCode = "EUR", Rate = 1 },
                TaxDisplayType.IncludingTax),
            Language = new Language { Id = "pl" },
            Host = new DomainHost { Url = "https://shop.example/" }
        };

        //Act
        var result = await _handler.Handle(command, CancellationToken.None);

        //Assert
        Assert.IsTrue(result.Errors.Any(e => e.Contains("Cart is empty")));
        Assert.IsNull(result.PlacedOrder);
    }

    [TestMethod]
    public async Task Handle_TwoRequestsOfOneCustomer_PlaceOneAtATime()
    {
        //Arrange
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();
        handler.PaymentDelay = TimeSpan.FromMilliseconds(100);

        //Act: a double submit
        await Task.WhenAll(handler.Handle(ClaimCommand(details), CancellationToken.None),
            handler.Handle(ClaimCommand(details), CancellationToken.None));

        //Assert
        Assert.AreEqual(2, handler.PaymentCalls);
        Assert.AreEqual(1, handler.MostPaymentsAtOnce);
    }

    [TestMethod]
    public async Task Handle_TwoBuyersOfOneCompanyWithCredit_PlaceOneAtATime()
    {
        //Arrange: the credit limit is the company's, so what it owes is read by one buyer at a time
        var (handler, _, _, _, _, customers, details, _) = ClaimSetup();
        customers.Setup(x => x.GetCustomerById("owner"))
            .ReturnsAsync(new Customer { Id = "owner", CreditLimit = 10000, PaymentTermDays = 30 });
        handler.PaymentDelay = TimeSpan.FromMilliseconds(100);
        PlaceOrderCommand CommandOf(Customer buyer)
        {
            return new PlaceOrderCommand {
                Context = new CalculationContext(buyer, details.Store, details.Currency, TaxDisplayType.IncludingTax),
                Language = details.Language, Host = new DomainHost { Url = "https://shop.example/" }
            };
        }

        //Act
        await Task.WhenAll(
            handler.Handle(CommandOf(new Customer { Id = "owner" }), CancellationToken.None),
            handler.Handle(CommandOf(new Customer { Id = "employee", OwnerId = "owner" }), CancellationToken.None));

        //Assert
        Assert.AreEqual(2, handler.PaymentCalls);
        Assert.AreEqual(1, handler.MostPaymentsAtOnce);
    }

    [TestMethod]
    public async Task Handle_TwoBuyersOfOneCompanyWithoutCredit_PlaceTogether()
    {
        //Arrange: without a credit limit the buyers of a company share nothing at checkout
        var (handler, _, _, _, _, customers, details, _) = ClaimSetup();
        customers.Setup(x => x.GetCustomerById("owner")).ReturnsAsync(new Customer { Id = "owner" });
        handler.PaymentDelay = TimeSpan.FromMilliseconds(100);
        PlaceOrderCommand CommandOf(Customer buyer)
        {
            return new PlaceOrderCommand {
                Context = new CalculationContext(buyer, details.Store, details.Currency, TaxDisplayType.IncludingTax),
                Language = details.Language, Host = new DomainHost { Url = "https://shop.example/" }
            };
        }

        //Act
        await Task.WhenAll(
            handler.Handle(CommandOf(new Customer { Id = "first", OwnerId = "owner" }), CancellationToken.None),
            handler.Handle(CommandOf(new Customer { Id = "second", OwnerId = "owner" }), CancellationToken.None));

        //Assert
        Assert.AreEqual(2, handler.MostPaymentsAtOnce);
    }

    [TestMethod]
    public async Task Handle_PlacementLockTimesOut_ReturnsIntervalMessageAndSkipsPayment()
    {
        //Arrange
        var resourceLock = new Mock<IResourceLock>();
        resourceLock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ResourceLockTimeoutException("PlaceOrder:buyer"));
        var (handler, _, orders, _, _, _, details, _) = ClaimSetup(resourceLock.Object);
        Assert.IsNotNull(_translation);
        _translation.Setup(x => x.GetResource("Checkout.MinOrderPlacementInterval", "pl", It.IsAny<string>(),
            It.IsAny<bool>())).Returns("Please wait");

        //Act
        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        //Assert
        CollectionAssert.AreEqual(new[] { "Please wait" }, result.Errors.ToList());
        Assert.AreEqual(0, handler.PaymentCalls);
        orders.Verify(x => x.InsertOrder(It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_InnerLockTimesOut_IsNotTakenForAnotherOrderBeingPlaced()
    {
        //Arrange: a lock taken while the order is placed (stock, a voucher) is not the placement lock
        var (handler, claims, _, _, _, _, details, _) = ClaimSetup();
        claims.Setup(x => x.Claim(It.IsAny<PlaceOrderContainer>(), It.IsAny<string>(),
                It.IsAny<IReadOnlyDictionary<string, string>>()))
            .ThrowsAsync(new ResourceLockTimeoutException("ProductStock:p1"));
        Assert.IsNotNull(_translation);
        _translation.Setup(x => x.GetResource("Checkout.MinOrderPlacementInterval", "pl", It.IsAny<string>(),
            It.IsAny<bool>())).Returns("Please wait");

        //Act
        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        //Assert
        Assert.IsNotEmpty(result.Errors);
        CollectionAssert.DoesNotContain(result.Errors.ToList(), "Please wait");
    }

    [TestMethod]
    public async Task Handle_PlacementLockReleaseFails_KeepsThePlacedOrder()
    {
        //Arrange
        var handle = new Mock<IAsyncDisposable>();
        handle.Setup(x => x.DisposeAsync()).ThrowsAsync(new InvalidOperationException("database unreachable"));
        var resourceLock = new Mock<IResourceLock>();
        resourceLock.Setup(x => x.Acquire(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(handle.Object);
        var (handler, _, _, _, _, customers, details, _) = ClaimSetup(resourceLock.Object);

        //Act
        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        //Assert
        Assert.IsEmpty(result.Errors);
        Assert.IsNotNull(result.PlacedOrder);
        customers.Verify(x => x.ClearShoppingCartItem("buyer", details.Cart), Times.Once);
        handle.Verify(x => x.DisposeAsync(), Times.Once);
    }

    [TestMethod]
    public async Task Handle_BuyersOfDifferentCompanies_PlaceTogether()
    {
        //Arrange
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();
        handler.PaymentDelay = TimeSpan.FromMilliseconds(100);
        PlaceOrderCommand CommandOf(Customer buyer)
        {
            return new PlaceOrderCommand {
                Context = new CalculationContext(buyer, details.Store, details.Currency, TaxDisplayType.IncludingTax),
                Language = details.Language, Host = new DomainHost { Url = "https://shop.example/" }
            };
        }

        //Act
        await Task.WhenAll(
            handler.Handle(CommandOf(new Customer { Id = "a" }), CancellationToken.None),
            handler.Handle(CommandOf(new Customer { Id = "b" }), CancellationToken.None));

        //Assert
        Assert.AreEqual(2, handler.MostPaymentsAtOnce);
    }

    private const string ChangedText = "Some items are no longer available";

    private Mock<IPaymentTransactionService>? _paymentTransactions;
    private Mock<IPaymentTransactionHistoryService>? _history;
    private Mock<IProductService>? _products;
    private Mock<IProductReservationService>? _reservations;
    private Mock<ITranslationService>? _translation;
    private Mock<ILogger<PlaceOrderCommandHandler>>? _logger;
    private Mock<IMediator>? _mediator;

    private (ClaimTestHandler handler, Mock<ICheckoutClaimService> claims, Mock<IOrderService> orders,
        Mock<IInventoryManageService> inventory, Mock<IGiftVoucherService> giftVouchers,
        Mock<ICustomerService> customers, PlaceOrderContainer details, List<string> calls) ClaimSetup(
        IResourceLock? resourceLock = null)
    {
        var customer = new Customer { Id = "buyer" };
        var store = new Store { Id = "store" };
        var context = new CalculationContext(customer, store, new Currency { CurrencyCode = "EUR", Rate = 1 },
            TaxDisplayType.IncludingTax);
        var details = new PlaceOrderContainer {
            Host = new DomainHost(),
            WorkingLanguage = new Language(),
            Context = context,
            Customer = customer,
            Store = store,
            Language = new Language { Id = "pl" },
            Currency = new Currency { CurrencyCode = "EUR", Rate = 1 },
            PrimaryCurrencyCode = "EUR",
            PaymentMethodSystemName = "Payments.Card",
            OrderTotal = 100,
            Cart = [new ShoppingCartItem { ProductId = "p1", Quantity = 1 }],
            AppliedDiscounts = [new ApplyDiscount { DiscountId = "d1" }],
            AppliedGiftVouchers = [
                new AppliedGiftVoucher { GiftVoucher = new GiftVoucher { Id = "g1" }, AmountCanBeUsed = 10 }
            ]
        };
        var calls = new List<string>();

        var claims = new Mock<ICheckoutClaimService>();
        claims.Setup(x => x.Claim(It.IsAny<PlaceOrderContainer>(), It.IsAny<string>(),
                It.IsAny<IReadOnlyDictionary<string, string>>()))
            .Callback(() => calls.Add("claim"))
            .ReturnsAsync((PlaceOrderContainer d, string _, IReadOnlyDictionary<string, string> _) => new CheckoutClaim { CustomerId = "", OrderCode = "", StoreId = "", OrderId = d.OrderId ?? "", Succeeded = true });
        var orders = new Mock<IOrderService>();
        var inventory = new Mock<IInventoryManageService>();
        var giftVouchers = new Mock<IGiftVoucherService>();
        var customers = new Mock<ICustomerService>();
        var products = new Mock<IProductService>();
        products.Setup(x => x.GetProductById("p1", false)).ReturnsAsync(new Product { Id = "p1" });
        _products = products;
        var reservations = new Mock<IProductReservationService>();
        _reservations = reservations;
        var placement = new Mock<IOrderPlacementService>();
        placement.Setup(x => x.Evaluate(It.IsAny<IList<ShoppingCartItem>>(), It.IsAny<CalculationContext>(),
                It.IsAny<Language>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderPlacementEvaluation(OrderPlacementDecision.Allow, []));
        var translation = new Mock<ITranslationService>();
        translation.Setup(x => x.GetResource("ShoppingCart.ChangedDuringCheckout", "pl", It.IsAny<string>(),
            It.IsAny<bool>())).Returns(ChangedText);
        _translation = translation;

        _paymentTransactions = new Mock<IPaymentTransactionService>();
        _history = new Mock<IPaymentTransactionHistoryService>();
        _recurringPayments = new Mock<IRecurringPaymentService>();
        _logger = new Mock<ILogger<PlaceOrderCommandHandler>>();
        _mediator = new Mock<IMediator>();
        _mediator.Setup(x => x.Send(It.IsAny<PrepareOrderCodeCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("CODE2");

        var handler = new ClaimTestHandler(details, calls, orders.Object, products.Object, inventory.Object,
            giftVouchers.Object, customers.Object, reservations.Object, placement.Object, claims.Object,
            translation.Object, _paymentTransactions.Object, _history.Object, _recurringPayments.Object,
            _logger.Object, _mediator.Object, resourceLock, _paymentService = new Mock<IPaymentService>());
        return (handler, claims, orders, inventory, giftVouchers, customers, details, calls);
    }

    private Mock<IPaymentService> _paymentService = new();

    //a store of its own: listeners are process-wide, and other tests place orders too
    private static void UseStore(PlaceOrderContainer details, string storeId)
    {
        details.Store.Id = storeId;
    }

    private void UseGateway(ClaimTestHandler handler, Func<Task<ProcessPaymentResult>> gateway)
    {
        handler.UseGateway = true;
        var provider = new Mock<IPaymentProvider>();
        provider.SetupGet(x => x.SystemName).Returns("Payments.Card");
        _paymentService.Setup(x => x.LoadPaymentMethodBySystemName("Payments.Card")).Returns(provider.Object);
        _paymentService.Setup(x => x.ProcessPayment(It.IsAny<PaymentTransaction>())).Returns(gateway);
    }

    [TestMethod]
    public async Task Handle_OrderSaved_CountsAPlacedOrder()
    {
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();
        UseStore(details, "metrics-placed");
        using var measurements = new MeasurementCapture();

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsNotNull(result.PlacedOrder);
        var placed = measurements.Of("grandnode.orders.placed", "grandnode.store.id", "metrics-placed").Single();
        Assert.AreEqual(1, placed.Value);
        Assert.AreEqual(result.PlacedOrder.PaymentMethodSystemName, placed.Tags["grandnode.payment.method"]);
        Assert.IsEmpty(measurements.Of("grandnode.payments.failed", "grandnode.store.id", "metrics-placed"));
    }

    [TestMethod]
    public async Task Handle_PaymentRefused_CountsAFailedPaymentAndNoOrder()
    {
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();
        UseStore(details, "metrics-refused");
        UseGateway(handler, () => {
            var refused = new ProcessPaymentResult();
            refused.AddError("declined");
            return Task.FromResult(refused);
        });
        using var measurements = new MeasurementCapture();

        await handler.Handle(ClaimCommand(details), CancellationToken.None);

        var failed = measurements.Of("grandnode.payments.failed", "grandnode.store.id", "metrics-refused").Single();
        Assert.AreEqual(1, failed.Value);
        Assert.AreEqual("Payments.Card", failed.Tags["grandnode.payment.method"]);
        Assert.IsEmpty(measurements.Of("grandnode.orders.placed", "grandnode.store.id", "metrics-refused"));
    }

    [TestMethod]
    public async Task Handle_GatewayThrows_CountsAFailedPayment()
    {
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();
        UseStore(details, "metrics-threw");
        UseGateway(handler, () => Task.FromException<ProcessPaymentResult>(new TimeoutException("gateway")));
        using var measurements = new MeasurementCapture();

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.Contains(result.Errors.ToList(), "gateway");
        Assert.HasCount(1, measurements.Of("grandnode.payments.failed", "grandnode.store.id", "metrics-threw"));
    }

    private static PlaceOrderCommand ClaimCommand(PlaceOrderContainer details)
    {
        return new PlaceOrderCommand {
            Context = details.Context, Language = details.Language,
            Host = new DomainHost { Url = "https://shop.example/" }
        };
    }

    [TestMethod]
    public async Task Handle_ClaimRefused_ReturnsErrorAndSkipsPayment()
    {
        var (handler, claims, orders, _, _, _, details, _) = ClaimSetup();
        claims.Setup(x => x.Claim(It.IsAny<PlaceOrderContainer>(), It.IsAny<string>(),
                It.IsAny<IReadOnlyDictionary<string, string>>()))
            .ReturnsAsync(new CheckoutClaim { CustomerId = "", OrderCode = "", OrderId = "", StoreId = "", Succeeded = false });

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.Contains(result.Errors.ToList(), ChangedText);
        Assert.AreEqual(0, handler.PaymentCalls);
        orders.Verify(x => x.InsertOrder(It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_ClaimRefusedWithReason_ReturnsTheReason()
    {
        var (handler, claims, _, _, _, _, details, _) = ClaimSetup();
        claims.Setup(x => x.Claim(It.IsAny<PlaceOrderContainer>(), It.IsAny<string>(),
                It.IsAny<IReadOnlyDictionary<string, string>>()))
            .ReturnsAsync(new CheckoutClaim {
                CustomerId = "", OrderCode = "", OrderId = "", StoreId = "", Succeeded = false,
                Refusal = "ShoppingCart.Reservation.NoFreeReservationsInThisPeriod"
            });
        Assert.IsNotNull(_translation);
        _translation.Setup(x => x.GetResource("ShoppingCart.Reservation.NoFreeReservationsInThisPeriod", "pl",
            It.IsAny<string>(), It.IsAny<bool>())).Returns("No free bookings in this period");

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.Contains(result.Errors.ToList(), "No free bookings in this period");
        CollectionAssert.DoesNotContain(result.Errors.ToList(), ChangedText);
        Assert.AreEqual(0, handler.PaymentCalls);
    }

    [TestMethod]
    public async Task Handle_ClaimRefused_RecordsWhyOnThePaymentTransaction()
    {
        var (handler, claims, _, _, _, _, details, _) = ClaimSetup();
        claims.Setup(x => x.Claim(It.IsAny<PlaceOrderContainer>(), It.IsAny<string>(),
                It.IsAny<IReadOnlyDictionary<string, string>>()))
            .ReturnsAsync(new CheckoutClaim { CustomerId = "", OrderCode = "", OrderId = "", StoreId = "", Succeeded = false });

        await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsNotNull(_paymentTransactions);
        _paymentTransactions.Verify(x => x.SetError("tx", It.Is<List<string>>(e => e.Contains(ChangedText))),
            Times.Once);
    }

    [TestMethod]
    public async Task Handle_OrderInsertedButItsNotificationThrows_KeepsClaim()
    {
        var (handler, claims, orders, _, _, _, details, _) = ClaimSetup();
        Order? inserted = null;
        //the order is written, then a handler of its inserted event throws out of InsertOrder
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).Callback<Order>(o => inserted = o)
            .ThrowsAsync(new Exception("handler failed"));
        orders.Setup(x => x.GetOrderById(It.IsAny<string>()))
            .ReturnsAsync((string id) => inserted?.Id == id ? inserted : null);

        await handler.Handle(ClaimCommand(details), CancellationToken.None);

        claims.Verify(x => x.Release(It.IsAny<CheckoutClaim>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_ItemsPricedBeforeClaimAndClaimBeforePayment()
    {
        var (handler, _, _, _, _, _, details, calls) = ClaimSetup();

        await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "price", "claim", "payment" }, calls);
    }

    [TestMethod]
    public async Task Handle_PaymentDeclined_ReleasesClaim()
    {
        var (handler, claims, orders, _, _, _, details, _) = ClaimSetup();
        handler.Declined = true;

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsNotEmpty(result.Errors);
        claims.Verify(x => x.Release(It.Is<CheckoutClaim>(c => c.OrderId == details.OrderId)), Times.Once);
        orders.Verify(x => x.InsertOrder(It.IsAny<Order>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_ExceptionBeforeOrderInsert_ReleasesClaim()
    {
        var (handler, claims, orders, _, _, _, details, _) = ClaimSetup();
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).ThrowsAsync(new Exception("database down"));

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.Contains(result.Errors.ToList(), "database down");
        claims.Verify(x => x.Release(It.IsAny<CheckoutClaim>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_ExceptionBeforeOrderInsert_PaymentAlreadyRecorded()
    {
        var (handler, _, orders, _, _, _, details, _) = ClaimSetup();
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).ThrowsAsync(new Exception("database down"));

        await handler.Handle(ClaimCommand(details), CancellationToken.None);

        //what the gateway did stays visible, and the transaction is not taken for an abandoned checkout
        Assert.IsNotNull(_paymentTransactions);
        _paymentTransactions.Verify(x => x.UpdatePaymentTransaction(It.Is<PaymentTransaction>(t =>
            t.Id == "tx" && !t.Temp && t.TransactionAmount == details.OrderTotal)), Times.Once);
    }

    //a gift voucher product bought twice: its vouchers are written with the order items, before the order
    private List<GiftVoucher> GiftVoucherSetup(Mock<IGiftVoucherService> giftVouchers, PlaceOrderContainer details)
    {
        details.Cart[0].Quantity = 2;
        Assert.IsNotNull(_products);
        _products.Setup(x => x.GetProductById("p1", false))
            .ReturnsAsync(new Product { Id = "p1", IsGiftVoucher = true });
        var written = new List<GiftVoucher>();
        giftVouchers.Setup(x => x.InsertGiftVoucher(It.IsAny<GiftVoucher>())).Callback<GiftVoucher>(written.Add);
        giftVouchers.Setup(x => x.GetGiftVouchersByPurchasedWithOrderItemId(It.IsAny<string>()))
            .ReturnsAsync((string id) => written.Where(g => g.PurchasedWithOrderItem?.Id == id).ToList());
        return written;
    }

    [TestMethod]
    public async Task Handle_OrderInsertFails_DeletesItsGiftVouchers()
    {
        var (handler, _, orders, _, giftVouchers, _, details, _) = ClaimSetup();
        var written = GiftVoucherSetup(giftVouchers, details);
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).ThrowsAsync(new Exception("database down"));

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.Contains(result.Errors.ToList(), "database down");
        Assert.HasCount(2, written);
        foreach (var giftVoucher in written)
            giftVouchers.Verify(x => x.DeleteGiftVoucher(giftVoucher), Times.Once);
    }

    [TestMethod]
    public async Task Handle_OrderInsertedButItsNotificationThrows_KeepsGiftVouchers()
    {
        var (handler, _, orders, _, giftVouchers, _, details, _) = ClaimSetup();
        var written = GiftVoucherSetup(giftVouchers, details);
        Order? inserted = null;
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).Callback<Order>(o => inserted = o)
            .ThrowsAsync(new Exception("handler failed"));
        orders.Setup(x => x.GetOrderById(It.IsAny<string>()))
            .ReturnsAsync((string id) => inserted?.Id == id ? inserted : null);

        await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.HasCount(2, written);
        giftVouchers.Verify(x => x.DeleteGiftVoucher(It.IsAny<GiftVoucher>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_OrderPlaced_KeepsGiftVouchers()
    {
        var (handler, _, _, _, giftVouchers, _, details, _) = ClaimSetup();
        var written = GiftVoucherSetup(giftVouchers, details);

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        Assert.HasCount(2, written);
        giftVouchers.Verify(x => x.DeleteGiftVoucher(It.IsAny<GiftVoucher>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_ExceptionAfterOrderInsert_KeepsClaim()
    {
        var (handler, claims, _, _, _, customers, details, _) = ClaimSetup();
        customers.Setup(x => x.ClearShoppingCartItem(It.IsAny<string>(), It.IsAny<IList<ShoppingCartItem>>()))
            .ThrowsAsync(new Exception("cart not cleared"));

        await handler.Handle(ClaimCommand(details), CancellationToken.None);

        claims.Verify(x => x.Release(It.IsAny<CheckoutClaim>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_OrderPlaced_KeepsClaimAndUsesItsOrderId()
    {
        var (handler, claims, orders, _, _, _, details, _) = ClaimSetup();
        Order? inserted = null;
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).Callback<Order>(o => inserted = o);

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        Assert.IsFalse(string.IsNullOrEmpty(details.OrderId));
        Assert.IsNotNull(inserted);
        Assert.AreEqual(details.OrderId, inserted.Id);
        //each cart line is claimed with the id its order item is inserted with
        claims.Verify(x => x.Claim(details, "CODE1", It.Is<IReadOnlyDictionary<string, string>>(ids =>
            ids.Count == details.Cart.Count && ids.ContainsKey(details.Cart[0].Id) &&
            ids[details.Cart[0].Id] == inserted.OrderItems.First().Id)), Times.Once);
        claims.Verify(x => x.Release(It.IsAny<CheckoutClaim>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_OrderPlaced_WritesNoSlotAfterThePayment()
    {
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();
        details.Cart[0].ReservationId = "slot1";
        details.Cart[0].RentalStartDateUtc = DateTime.UtcNow.AddDays(1);
        details.Cart[0].RentalEndDateUtc = DateTime.UtcNow.AddDays(2);
        Assert.IsNotNull(_reservations);

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        _reservations.Verify(x => x.UpdateProductReservation(It.IsAny<ProductReservation>()), Times.Never);
        _reservations.Verify(x => x.GetProductReservation(It.IsAny<string>()), Times.Never);
        _reservations.Verify(x => x.GetProductReservationsByProductId(It.IsAny<string>(), It.IsAny<bool?>(),
            It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>()),
            Times.Never);
        _reservations.Verify(x => x.TryHold(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Handle_OrderPlaced_DoesNotWriteUsageAfterPayment()
    {
        var (handler, _, _, inventory, giftVouchers, _, details, _) = ClaimSetup();

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        inventory.Verify(x => x.AdjustReserved(It.IsAny<Product>(), It.IsAny<int>(),
            It.IsAny<IList<CustomAttribute>>(), It.IsAny<string>()), Times.Never);
        giftVouchers.Verify(x => x.UpdateGiftVoucher(It.IsAny<GiftVoucher>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_PaidAtCheckout_RecordsPaymentByThePaymentMethod()
    {
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();
        handler.PaymentResult = new ProcessPaymentResult
            { NewPaymentTransactionStatus = TransactionStatus.Paid, PaidAmount = 100 };

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        //kept off the order notes: no order is passed
        Assert.IsNotNull(_history);
        Assert.IsNotNull(result.PaymentTransaction);
        _history.Verify(x => x.Record(result.PaymentTransaction, null, PaymentTransactionEntryType.Payment, 100,
            "Payments.Card", null, null), Times.Once);
    }

    [TestMethod]
    public async Task Handle_AuthorizedAtCheckout_RecordsAuthorization()
    {
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();
        handler.PaymentResult = new ProcessPaymentResult { NewPaymentTransactionStatus = TransactionStatus.Authorized };

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsNotNull(_history);
        Assert.IsNotNull(result.PaymentTransaction);
        _history.Verify(x => x.Record(result.PaymentTransaction, null, PaymentTransactionEntryType.Authorization, 100,
            "Payments.Card", null, null), Times.Once);
    }

    [TestMethod]
    public async Task Handle_PendingAtCheckout_RecordsNothing()
    {
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        Assert.IsNotNull(_history);
        _history.Verify(x => x.Record(It.IsAny<PaymentTransaction>(), It.IsAny<Order>(),
            It.IsAny<PaymentTransactionEntryType>(), It.IsAny<double>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>()), Times.Never);
    }

    private const string PaidWithoutOrderText = "Payment for {0} accepted, contact the store";

    private void SetupPaidWithoutOrderText()
    {
        Assert.IsNotNull(_translation);
        _translation.Setup(x => x.GetResource("Checkout.PaidWithoutOrder", It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<bool>())).Returns(PaidWithoutOrderText);
    }

    [TestMethod]
    public async Task Handle_PaidButOrderNotSaved_ShowsContactTheStoreInsteadOfTheException()
    {
        var (handler, _, orders, _, _, _, details, _) = ClaimSetup();
        SetupPaidWithoutOrderText();
        handler.PaymentResult = new ProcessPaymentResult
            { NewPaymentTransactionStatus = TransactionStatus.Paid, PaidAmount = 100 };
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).ThrowsAsync(new Exception("database down"));

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "Payment for CODE1 accepted, contact the store" }, result.Errors.ToList());
        Assert.IsNull(result.PlacedOrder);
    }

    [TestMethod]
    public async Task Handle_PaidButOrderNotSaved_MarksTransactionAndLogsCritical()
    {
        var (handler, _, orders, _, _, _, details, _) = ClaimSetup();
        SetupPaidWithoutOrderText();
        handler.PaymentResult = new ProcessPaymentResult { NewPaymentTransactionStatus = TransactionStatus.Authorized };
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).ThrowsAsync(new Exception("database down"));
        var saved = CaptureSavedPaymentTransactions();

        await handler.Handle(ClaimCommand(details), CancellationToken.None);

        var last = saved.Last();
        Assert.AreEqual(TransactionStatus.Authorized, last.Status);
        Assert.IsFalse(last.Temp);
        CollectionAssert.Contains(last.Errors, "database down");
        Assert.IsNotNull(_logger);
        _logger.Verify(x => x.Log(LogLevel.Critical, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.Is<Exception>(e => e.Message == "database down"), It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [TestMethod]
    public async Task Handle_PaidButTransactionNotUpdated_StillShowsContactTheStore()
    {
        //the database is down: neither the paid state nor the error reaches the transaction, and the order and the
        //claim cannot be looked at either
        var (handler, claims, orders, _, _, _, details, _) = ClaimSetup();
        SetupPaidWithoutOrderText();
        handler.PaymentResult = new ProcessPaymentResult
            { NewPaymentTransactionStatus = TransactionStatus.Paid, PaidAmount = 100 };
        Assert.IsNotNull(_paymentTransactions);
        _paymentTransactions.Setup(x => x.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()))
            .ThrowsAsync(new Exception("database down"));
        orders.Setup(x => x.GetOrderById(It.IsAny<string>())).ThrowsAsync(new Exception("database down"));
        claims.Setup(x => x.Release(It.IsAny<CheckoutClaim>())).ThrowsAsync(new Exception("database down"));

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "Payment for CODE1 accepted, contact the store" }, result.Errors.ToList());
        Assert.IsNotNull(_logger);
        _logger.Verify(x => x.Log(LogLevel.Critical, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_PendingPaymentOrderNotSaved_IsNotReportedAsPaid()
    {
        var (handler, _, orders, _, _, _, details, _) = ClaimSetup();
        SetupPaidWithoutOrderText();
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).ThrowsAsync(new Exception("database down"));

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.DoesNotContain(result.Errors.ToList(), "Payment for CODE1 accepted, contact the store");
        Assert.IsNotNull(_logger);
        _logger.Verify(x => x.Log(LogLevel.Critical, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_PaidButFirstTransactionWriteFails_PaidStateIsWrittenWithTheError()
    {
        //a transaction left pending would be taken and charged again on the next attempt
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();
        SetupPaidWithoutOrderText();
        handler.PaymentResult = new ProcessPaymentResult
            { NewPaymentTransactionStatus = TransactionStatus.Paid, PaidAmount = 100 };
        var saved = CaptureSavedPaymentTransactions(failFirst: true);

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "Payment for CODE1 accepted, contact the store" }, result.Errors.ToList());
        var last = saved.Last();
        Assert.AreEqual(TransactionStatus.Paid, last.Status);
        Assert.AreEqual(100, last.PaidAmount);
        Assert.IsFalse(last.Temp);
        CollectionAssert.Contains(last.Errors, "database down");
    }

    [TestMethod]
    public async Task Handle_FreeOrderNotSaved_IsNotReportedAsPaid()
    {
        var (handler, _, orders, _, _, _, details, _) = ClaimSetup();
        SetupPaidWithoutOrderText();
        details.OrderTotal = 0;
        handler.PaymentResult = new ProcessPaymentResult { NewPaymentTransactionStatus = TransactionStatus.Paid };
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).ThrowsAsync(new Exception("database down"));

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.DoesNotContain(result.Errors.ToList(), "Payment for CODE1 accepted, contact the store");
        Assert.IsNotNull(_logger);
        _logger.Verify(x => x.Log(LogLevel.Critical, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_PaidOrderSavedButInsertedEventFails_IsNotReportedAsUnsaved()
    {
        var (handler, claims, orders, _, _, _, details, _) = ClaimSetup();
        SetupPaidWithoutOrderText();
        handler.PaymentResult = new ProcessPaymentResult
            { NewPaymentTransactionStatus = TransactionStatus.Paid, PaidAmount = 100 };
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).ThrowsAsync(new Exception("handler failed"));
        orders.Setup(x => x.GetOrderById(It.IsAny<string>())).ReturnsAsync(new Order());

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        CollectionAssert.DoesNotContain(result.Errors.ToList(), "Payment for CODE1 accepted, contact the store");
        Assert.IsNotNull(_logger);
        _logger.Verify(x => x.Log(LogLevel.Critical, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
        //the saved order holds what was claimed
        claims.Verify(x => x.Release(It.IsAny<CheckoutClaim>()), Times.Never);
    }

    private List<(TransactionStatus Status, double PaidAmount, bool Temp, List<string> Errors)>
        CaptureSavedPaymentTransactions(bool failFirst = false)
    {
        var saved = new List<(TransactionStatus Status, double PaidAmount, bool Temp, List<string> Errors)>();
        var calls = 0;
        Assert.IsNotNull(_paymentTransactions);
        _paymentTransactions.Setup(x => x.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()))
            .Returns((PaymentTransaction t) =>
            {
                if (failFirst && calls++ == 0)
                    return Task.FromException(new Exception("database down"));
                saved.Add((t.TransactionStatus, t.PaidAmount, t.Temp, t.Errors.ToList()));
                return Task.CompletedTask;
            });
        return saved;
    }

    private PaymentTransaction StoredPaymentTransaction(ClaimTestHandler handler, PlaceOrderContainer details,
        TransactionStatus status, double paidAmount)
    {
        var stored = new PaymentTransaction {
            Id = "stored", OrderCode = "CODE0", CustomerId = "buyer", StoreId = "store",
            TransactionStatus = status, PaidAmount = paidAmount
        };
        details.Customer.UserFields.Add(new UserField
            { Key = SystemCustomerFieldNames.PaymentTransaction, Value = stored.Id, StoreId = "store" });
        Assert.IsNotNull(_paymentTransactions);
        _paymentTransactions.Setup(x => x.GetById(stored.Id)).ReturnsAsync(stored);
        handler.UseStoredPaymentTransaction = true;
        return stored;
    }

    [TestMethod]
    [DataRow(TransactionStatus.Paid, 0d)]
    [DataRow(TransactionStatus.Authorized, 0d)]
    [DataRow(TransactionStatus.PartialPaid, 40d)]
    [DataRow(TransactionStatus.Pending, 100d)]
    [DataRow(TransactionStatus.Voided, 0d)]
    [DataRow(TransactionStatus.Refunded, 0d)]
    [DataRow(TransactionStatus.Canceled, 0d)]
    public async Task Handle_StoredTransactionAlreadyProcessed_IsLeftAndANewOneIsCharged(TransactionStatus status,
        double paidAmount)
    {
        //the stored transaction is not cleared on every checkout path: refusing it would lock the customer out
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();
        var stored = StoredPaymentTransaction(handler, details, status, paidAmount);

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        Assert.AreEqual(1, handler.PaymentCalls);
        Assert.AreNotEqual("stored", result.PaymentTransaction?.Id);
        Assert.AreEqual("CODE2", result.PaymentTransaction?.OrderCode);
        //the record of the first payment is left as it is
        Assert.AreEqual(status, stored.TransactionStatus);
        Assert.AreEqual(paidAmount, stored.PaidAmount);
        Assert.AreEqual("CODE0", stored.OrderCode);
        Assert.IsNotNull(_paymentTransactions);
        _paymentTransactions.Verify(x => x.UpdatePaymentTransaction(It.Is<PaymentTransaction>(t => t.Id == "stored")),
            Times.Never);
        _paymentTransactions.Verify(x => x.InsertPaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_StoredTransactionNotPaid_IsReused()
    {
        var (handler, _, _, _, _, _, details, _) = ClaimSetup();
        StoredPaymentTransaction(handler, details, TransactionStatus.Pending, 0);

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        Assert.AreEqual(1, handler.PaymentCalls);
        Assert.AreEqual("stored", result.PaymentTransaction?.Id);
    }

    private Mock<IRecurringPaymentService>? _recurringPayments;

    //a product billed every month until cancelled; the payment method is checked by an order placement rule
    private (ClaimTestHandler handler, Mock<IOrderService> orders, Mock<ICustomerService> customers,
        PlaceOrderContainer details) RecurringSetup()
    {
        var (handler, _, orders, _, _, customers, details, _) = ClaimSetup();
        details.IsRecurring = true;
        details.RecurringCycleLength = 1;
        details.RecurringCyclePeriodId = RecurringCyclePeriod.Months;
        details.RecurringTotalCycles = 0;
        return (handler, orders, customers, details);
    }

    [TestMethod]
    public async Task Handle_RecurringOrder_CreatesPendingRecurringPaymentForTheOrder()
    {
        var (handler, orders, _, details) = RecurringSetup();
        Order? inserted = null;
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).Callback<Order>(o => inserted = o);

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        Assert.IsNotNull(inserted);
        Assert.AreEqual(1, inserted.RecurringCycleNumber);
        Assert.IsNotNull(_recurringPayments);
        _recurringPayments.Verify(x => x.InsertRecurringPayment(It.Is<RecurringPayment>(rp =>
            rp.InitialOrderId == inserted.Id && rp.StoreId == "store" && rp.CustomerId == "buyer" &&
            rp.PaymentMethodSystemName == "Payments.Card" && rp.CycleLength == 1 &&
            rp.CyclePeriodId == RecurringCyclePeriod.Months && rp.TotalCycles == 0 && rp.CyclesPaid == 0 &&
            rp.Status == RecurringPaymentStatus.Pending)), Times.Once);
    }

    [TestMethod]
    public async Task Handle_StandardOrder_CreatesNoRecurringPayment()
    {
        var (handler, _, orders, _, _, _, details, _) = ClaimSetup();
        Order? inserted = null;
        orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).Callback<Order>(o => inserted = o);

        await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsNotNull(inserted);
        Assert.AreEqual(0, inserted.RecurringCycleNumber);
        Assert.IsNotNull(_recurringPayments);
        _recurringPayments.Verify(x => x.InsertRecurringPayment(It.IsAny<RecurringPayment>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_RecurringPaymentWriteFails_OrderIsPlacedWithoutGoingOnToTheGateway()
    {
        //an error would let the buyer place a second order; the gateway would charge once and run no schedule
        var (handler, _, customers, details) = RecurringSetup();
        Assert.IsNotNull(_recurringPayments);
        _recurringPayments.Setup(x => x.InsertRecurringPayment(It.IsAny<RecurringPayment>()))
            .ThrowsAsync(new Exception("write failed"));

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        Assert.AreEqual(details.OrderId, result.PlacedOrder?.Id);
        Assert.IsNull(result.PaymentTransaction);
        customers.Verify(x => x.ClearShoppingCartItem("buyer", details.Cart), Times.Once);
        Assert.IsNotNull(_logger);
        _logger.Verify(x => x.Log(LogLevel.Critical, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.Is<Exception>(e => e.Message == "write failed"), It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
        Assert.IsNotNull(_mediator);
        _mediator.Verify(x => x.Publish(It.IsAny<OrderPlacedEvent>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private void FailAfterOrderSaved(string step, ClaimTestHandler handler, Mock<IOrderService> orders,
        Mock<ICustomerService> customers)
    {
        Assert.IsNotNull(_mediator);
        var failure = new Exception("step failed");
        switch (step)
        {
            case "inserted event":
                //the order is written, then a handler of its inserted event throws out of InsertOrder
                orders.Setup(x => x.InsertOrder(It.IsAny<Order>())).ThrowsAsync(failure);
                orders.Setup(x => x.GetOrderById(It.IsAny<string>())).ReturnsAsync(new Order());
                break;
            case "bids":
                handler.BidsFailure = failure;
                break;
            case "cart":
                customers.Setup(x => x.ClearShoppingCartItem(It.IsAny<string>(), It.IsAny<IList<ShoppingCartItem>>()))
                    .ThrowsAsync(failure);
                break;
            case "checkout data":
                customers.Setup(x => x.ResetCheckoutData(It.IsAny<Customer>(), It.IsAny<string>(), It.IsAny<bool>(),
                    It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>())).ThrowsAsync(failure);
                break;
            case "notification":
                _mediator.Setup(x => x.Send(It.IsAny<OrderNotificationCommand>(), It.IsAny<CancellationToken>()))
                    .ThrowsAsync(failure);
                break;
            case "order status":
                _mediator.Setup(x => x.Send(It.IsAny<CheckOrderStatusCommand>(), It.IsAny<CancellationToken>()))
                    .ThrowsAsync(failure);
                break;
            case "placed event":
                _mediator.Setup(x => x.Publish(It.IsAny<OrderPlacedEvent>(), It.IsAny<CancellationToken>()))
                    .ThrowsAsync(failure);
                break;
            case "paid processing":
                _mediator.Setup(x => x.Send(It.IsAny<ProcessOrderPaidCommand>(), It.IsAny<CancellationToken>()))
                    .ThrowsAsync(failure);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step, null);
        }
    }

    [TestMethod]
    [DataRow("inserted event")]
    [DataRow("bids")]
    [DataRow("cart")]
    [DataRow("checkout data")]
    [DataRow("notification")]
    [DataRow("order status")]
    [DataRow("placed event")]
    [DataRow("paid processing")]
    public async Task Handle_StepAfterOrderSavedFails_OrderIsReportedAsPlacedAndTheOtherStepsRun(string step)
    {
        //a saved order reported as failed would be placed, and paid, again
        var (handler, _, orders, _, _, customers, details, _) = ClaimSetup();
        handler.PaymentResult = new ProcessPaymentResult
            { NewPaymentTransactionStatus = TransactionStatus.Paid, PaidAmount = 100 };
        FailAfterOrderSaved(step, handler, orders, customers);

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        Assert.AreEqual(details.OrderId, result.PlacedOrder?.Id);
        Assert.AreEqual("tx", result.PaymentTransaction?.Id);
        Assert.IsNotNull(_logger);
        _logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.Is<Exception>(e => e.Message == "step failed"), It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
        customers.Verify(x => x.ClearShoppingCartItem("buyer", details.Cart), Times.Once);
        customers.Verify(x => x.ResetCheckoutData(details.Customer, "store", true, true, true, true, true), Times.Once);
        Assert.IsNotNull(_mediator);
        _mediator.Verify(x => x.Send(It.IsAny<OrderNotificationCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        _mediator.Verify(x => x.Send(It.IsAny<CheckOrderStatusCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        _mediator.Verify(x => x.Publish(It.IsAny<OrderPlacedEvent>(), It.IsAny<CancellationToken>()), Times.Once);
        _mediator.Verify(x => x.Send(It.IsAny<ProcessOrderPaidCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_UnpaidOrderSavedButInsertedEventFails_IsReportedAsPlaced()
    {
        var (handler, _, orders, _, _, customers, details, _) = ClaimSetup();
        FailAfterOrderSaved("inserted event", handler, orders, customers);

        var result = await handler.Handle(ClaimCommand(details), CancellationToken.None);

        Assert.IsEmpty(result.Errors);
        Assert.AreEqual(details.OrderId, result.PlacedOrder?.Id);
        customers.Verify(x => x.ClearShoppingCartItem("buyer", details.Cart), Times.Once);
    }

    private class ClaimTestHandler : PlaceOrderCommandHandler
    {
        private readonly List<string> _calls;
        private readonly PlaceOrderContainer _details;

        public ClaimTestHandler(PlaceOrderContainer details, List<string> calls, IOrderService orderService,
            IProductService productService, IInventoryManageService inventoryManageService,
            IGiftVoucherService giftVoucherService, ICustomerService customerService,
            IProductReservationService productReservationService, IOrderPlacementService orderPlacementService,
            ICheckoutClaimService checkoutClaimService, ITranslationService translationService,
            IPaymentTransactionService paymentTransactionService,
            IPaymentTransactionHistoryService paymentTransactionHistoryService,
            IRecurringPaymentService recurringPaymentService, ILogger<PlaceOrderCommandHandler> logger,
            IMediator mediator, IResourceLock? resourceLock = null, Mock<IPaymentService>? paymentService = null) : base(
            orderService, new Mock<ILanguageService>().Object, productService, inventoryManageService,
            (paymentService ?? new Mock<IPaymentService>()).Object, paymentTransactionService,
            paymentTransactionHistoryService, logger, new Mock<IOrderCalculationService>().Object,
            new Mock<IShoppingCartSubTotalService>().Object, new Mock<IShoppingCartShippingService>().Object,
            new Mock<IShoppingCartTaxService>().Object, new Mock<IPricingService>().Object,
            new Mock<IProductAttributeFormatter>().Object, giftVoucherService,
            new Mock<ICheckoutAttributeFormatter>().Object, new Mock<ITaxService>().Object, customerService,
            new Mock<IGroupService>().Object, new Mock<ICatalogMessageProviderService>().Object,
            new Mock<IVendorService>().Object, new Mock<ISalesEmployeeService>().Object,
            new Mock<ICurrencyService>().Object, new Mock<IAffiliateService>().Object, mediator,
            productReservationService, new Mock<IAuctionService>().Object, new Mock<ICountryService>().Object,
            new Mock<IShoppingCartValidator>().Object, new Mock<IOrderApprovalService>().Object,
            orderPlacementService, checkoutClaimService, resourceLock ?? new InMemoryResourceLock(),
            recurringPaymentService, translationService, new ShippingSettings(),
            new ShoppingCartSettings(), new PaymentSettings { ActivePaymentProviderSystemNames = ["Payments.Card"] },
            new OrderSettings(), new OidcLoginConfig(), new TaxSettings())
        {
            _details = details;
            _calls = calls;
        }

        private int _paymentsRunning;

        public int PaymentCalls { get; private set; }
        public int MostPaymentsAtOnce { get; private set; }
        public TimeSpan PaymentDelay { get; set; }
        public bool Declined { get; set; }
        public ProcessPaymentResult? PaymentResult { get; set; }
        public bool UseStoredPaymentTransaction { get; set; }
        public Exception? BidsFailure { get; set; }
        public bool UseGateway { get; set; }

        protected override Task UpdateBids(Order order, PlaceOrderContainer details)
        {
            return BidsFailure == null ? base.UpdateBids(order, details) : Task.FromException(BidsFailure);
        }

        protected override Task<PlaceOrderContainer> PreparePlaceOrderDetails(PlaceOrderCommand command)
        {
            return Task.FromResult(_details);
        }

        protected override Task<OrderItem> PrepareOrderItem(ShoppingCartItem sc, Product product,
            PlaceOrderContainer details)
        {
            _calls.Add("price");
            return Task.FromResult(new OrderItem { ProductId = sc.ProductId, Quantity = sc.Quantity });
        }

        protected override Task<PaymentTransaction> PreparePaymentTransaction(PlaceOrderContainer details)
        {
            if (UseStoredPaymentTransaction)
                return base.PreparePaymentTransaction(details);
            return Task.FromResult(new PaymentTransaction {
                Id = "tx", StoreId = details.Store.Id, OrderCode = "CODE1",
                PaymentMethodSystemName = details.PaymentMethodSystemName, Temp = true
            });
        }

        protected override async Task<ProcessPaymentResult> ProcessPayment(PlaceOrderContainer details,
            PaymentTransaction paymentTransaction)
        {
            if (UseGateway)
                return await base.ProcessPayment(details, paymentTransaction);
            PaymentCalls++;
            _calls.Add("payment");
            var running = Interlocked.Increment(ref _paymentsRunning);
            MostPaymentsAtOnce = Math.Max(MostPaymentsAtOnce, running);
            await Task.Delay(PaymentDelay);
            Interlocked.Decrement(ref _paymentsRunning);
            var result = PaymentResult ??
                         new ProcessPaymentResult { NewPaymentTransactionStatus = TransactionStatus.Pending };
            if (Declined)
                result.AddError("declined");
            return result;
        }
    }
}
