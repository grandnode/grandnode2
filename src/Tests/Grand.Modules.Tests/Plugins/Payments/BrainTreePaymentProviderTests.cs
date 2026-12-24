using Braintree;
using Braintree.Exceptions;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Directory;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Payments.BrainTree;
using Grand.Web.Common.Localization;
using System.Diagnostics.CodeAnalysis;
using System.Xml;
using Address = Grand.Domain.Common.Address;
using Customer = Grand.Domain.Customers.Customer;
using TransactionStatus = Grand.Domain.Payments.TransactionStatus;

namespace Grand.Modules.Tests.Plugins.Payments;

[TestClass]
public class BrainTreePaymentProviderTests
{
    private Mock<ICurrencyService> _currencyService;
    private Mock<ICustomerService> _customerService;
    private Mock<ITransactionGateway> _gateway;
    private HttpContextAccessor _httpContextAccessor;
    private Mock<ILogger<BrainTreePaymentProvider>> _logger;
    private Mock<IPaymentTransactionService> _paymentTransactionService;
    private ServiceProvider _root;
    private IServiceScope _scope;
    private BrainTreePaymentSettings _settings;
    private Mock<IShoppingCartSubTotalService> _subTotalService;

    public BrainTreePaymentProviderTests()
    {
        _settings = new BrainTreePaymentSettings();
        _subTotalService = new Mock<IShoppingCartSubTotalService>();
        _currencyService = new Mock<ICurrencyService>();
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(c => c.WorkContext.WorkingCurrency).Returns(new Currency());
        contextAccessor.Setup(c => c.StoreContext.CurrentStore).Returns(new Grand.Domain.Stores.Store());

        var services = new ServiceCollection();
        services.AddSingleton(_settings);
        services.AddSingleton(Mock.Of<ITranslationService>());
        var translationService = new Mock<IRequestTranslationService>();
        translationService.Setup(t => t.GetResource(It.IsAny<string>())).Returns((string name) => name);
        translationService.Setup(t => t.GetResource("Checkout.PaymentNotConfirmed")).Returns("Contact the store, code {0}");
        services.AddSingleton(translationService.Object);
        _customerService = new Mock<ICustomerService>();
        services.AddSingleton(_customerService.Object);
        //the card form lives in the session, but no request is running here: HttpContext is null
        _httpContextAccessor = new HttpContextAccessor();
        services.AddSingleton<IHttpContextAccessor>(_httpContextAccessor);
        services.AddSingleton(_subTotalService.Object);
        services.AddSingleton(_currencyService.Object);
        services.AddSingleton(contextAccessor.Object);
        _paymentTransactionService = new Mock<IPaymentTransactionService>();
        services.AddSingleton(_paymentTransactionService.Object);
        _logger = new Mock<ILogger<BrainTreePaymentProvider>>();
        services.AddSingleton(_logger.Object);
        _gateway = new Mock<ITransactionGateway>();
        services.AddSingleton(_gateway.Object);
        services.AddScoped<IPaymentProvider, BrainTreePaymentProvider>();
        services.AddScoped<TestBrainTreePaymentProvider>();

        _root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _scope = _root.CreateScope();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _scope.Dispose();
        _root.Dispose();
    }

    [TestMethod]
    public async Task GetAdditionalHandlingFee_Percentage_WorksWithoutHttpContext()
    {
        _settings.AdditionalFee = 2;
        _settings.AdditionalFeePercentage = true;
        var cart = new List<ShoppingCartItem> { new() };
        _subTotalService.Setup(s => s.GetShoppingCartSubTotal(cart, It.IsAny<Grand.Business.Core.Utilities.Checkout.CalculationContext>(), true))
            .ReturnsAsync(new Grand.Business.Core.Utilities.Checkout.ShoppingCartSubTotal(0d, new List<ApplyDiscount>(),
                500d, 500d, new SortedDictionary<double, double>()));

        var provider = _scope.ServiceProvider.GetRequiredService<IPaymentProvider>();
        var fee = await provider.GetAdditionalHandlingFee(cart);

        Assert.AreEqual(10, fee, 0.0001);
        _currencyService.Verify(c => c.ConvertFromPrimaryStoreCurrency(It.IsAny<double>(), It.IsAny<Currency>()),
            Times.Never);
    }

    [TestMethod]
    public async Task SavePaymentInfo_KeepsOnlyTheCardNonceInSession()
    {
        var session = new TestSession();
        _httpContextAccessor.HttpContext = new DefaultHttpContext { Session = session };
        var provider = _scope.ServiceProvider.GetRequiredService<IPaymentProvider>();

        await provider.SavePaymentInfo(new Dictionary<string, string> {
            { "CardNonce", "nonce" }, { "CardholderName", "John" }, { "CardNumber", "4111111111111111" },
            { "ExpireMonth", "12" }, { "ExpireYear", "2030" }, { "CardCode", "123" }
        });

        CollectionAssert.AreEquivalent(new[] { "CardNonce" }, session.Keys.ToList());
    }

    [TestMethod]
    public async Task ValidatePaymentForm_RequiresCardNonce()
    {
        var provider = _scope.ServiceProvider.GetRequiredService<IPaymentProvider>();

        var withoutNonce = await provider.ValidatePaymentForm(new Dictionary<string, string> {
            { "CardNumber", "4111111111111111" }, { "ExpireMonth", "12" }, { "ExpireYear", "2030" }, { "CardCode", "123" }
        });
        var withNonce = await provider.ValidatePaymentForm(new Dictionary<string, string> { { "CardNonce", "nonce" } });

        Assert.HasCount(1, withoutNonce);
        Assert.IsEmpty(withNonce);
    }

    [TestMethod]
    public async Task ProcessPayment_RemovesCardNonceFromSession_EvenWhenPaymentFails()
    {
        var session = new TestSession();
        _httpContextAccessor.HttpContext = new DefaultHttpContext { Session = session };
        _customerService.Setup(c => c.GetCustomerById("c1"))
            .ReturnsAsync(new Customer { BillingAddress = new Address() });
        var provider = _scope.ServiceProvider.GetRequiredService<IPaymentProvider>();
        await provider.SavePaymentInfo(new Dictionary<string, string> { { "CardNonce", "nonce" } });
        Assert.IsNotEmpty(session.Keys);

        //no merchant is configured, so the gateway call fails
        await Assert.ThrowsAsync<Exception>(() =>
            provider.ProcessPayment(new PaymentTransaction { CustomerId = "c1", CurrencyCode = "USD" }));

        Assert.IsEmpty(session.Keys);
    }

    [TestMethod]
    public async Task ProcessPayment_SendsTheOrderCodeToTheGateway()
    {
        TransactionRequest? request = null;
        _gateway.Setup(g => g.SaleAsync(It.IsAny<TransactionRequest>()))
            .Callback((TransactionRequest r) => request = r)
            .ReturnsAsync(Mock.Of<Result<Transaction>>(r => r.IsSuccess()));

        var result = await ProcessPayment(PreparePayment());

        Assert.IsTrue(result.Success);
        Assert.AreEqual("CODE1", OrderIdOf(request!.ToXml()));
        _gateway.Verify(g => g.SearchAsync(It.IsAny<TransactionSearchRequest>()), Times.Never);
    }

    [TestMethod]
    public async Task ProcessPayment_NoAnswerButTheCardWasCharged_IsPaid()
    {
        TransactionSearchRequest? search = null;
        _gateway.Setup(g => g.SaleAsync(It.IsAny<TransactionRequest>())).ThrowsAsync(new TaskCanceledException("timeout"));
        _gateway.Setup(g => g.SearchAsync(It.IsAny<TransactionSearchRequest>()))
            .Callback((TransactionSearchRequest s) => search = s)
            .ReturnsAsync(Found("bt1"));
        var paymentTransaction = PreparePayment();

        var result = await ProcessPayment(paymentTransaction);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(TransactionStatus.Paid, result.NewPaymentTransactionStatus);
        Assert.AreEqual(100, result.PaidAmount);
        Assert.IsFalse(paymentTransaction.GatewayCheckRequired);
        var xml = search!.ToXml();
        Assert.AreEqual("CODE1", OrderIdOf(xml));
        StringAssert.Contains(xml, "submitted_for_settlement");
        Assert.DoesNotContain("processor_declined", xml);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "the gateway knows no charge")]
    [DataRow(true, DisplayName = "the gateway cannot be asked")]
    public async Task ProcessPayment_OutcomeUnknown_AsksToContactTheStoreAndFlagsTheTransaction(bool searchFails)
    {
        _gateway.Setup(g => g.SaleAsync(It.IsAny<TransactionRequest>())).ThrowsAsync(new HttpRequestException("reset"));
        var search = _gateway.Setup(g => g.SearchAsync(It.IsAny<TransactionSearchRequest>()));
        if (searchFails)
            search.ThrowsAsync(new HttpRequestException("reset"));
        else
            search.ReturnsAsync(Found());
        var paymentTransaction = PreparePayment();

        var result = await ProcessPayment(paymentTransaction);

        CollectionAssert.AreEqual(new[] { "Contact the store, code CODE1" }, result.Errors.ToList());
        Assert.IsTrue(paymentTransaction.GatewayCheckRequired);
        Assert.IsFalse(paymentTransaction.Temp);
        Assert.AreEqual(TransactionStatus.Pending, paymentTransaction.TransactionStatus);
        _paymentTransactionService.Verify(s => s.UpdatePaymentTransaction(paymentTransaction), Times.Once);
        _logger.Verify(l => l.Log(LogLevel.Critical, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => $"{state}".Contains("CODE1")), It.IsAny<HttpRequestException>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [TestMethod]
    public async Task ProcessPayment_OutcomeUnknownAndTheFlagIsNotSaved_StillAsksToContactTheStore()
    {
        _gateway.Setup(g => g.SaleAsync(It.IsAny<TransactionRequest>())).ThrowsAsync(new GatewayTimeoutException());
        _gateway.Setup(g => g.SearchAsync(It.IsAny<TransactionSearchRequest>())).ReturnsAsync(Found());
        _paymentTransactionService.Setup(s => s.UpdatePaymentTransaction(It.IsAny<PaymentTransaction>()))
            .ThrowsAsync(new Exception("database down"));

        var result = await ProcessPayment(PreparePayment());

        CollectionAssert.AreEqual(new[] { "Contact the store, code CODE1" }, result.Errors.ToList());
    }

    [TestMethod]
    public async Task ProcessPayment_RequestRefusedByTheGateway_IsNotAnUnknownOutcome()
    {
        _gateway.Setup(g => g.SaleAsync(It.IsAny<TransactionRequest>())).ThrowsAsync(new AuthenticationException());
        var paymentTransaction = PreparePayment();

        await Assert.ThrowsExactlyAsync<AuthenticationException>(() => ProcessPayment(paymentTransaction));

        Assert.IsFalse(paymentTransaction.GatewayCheckRequired);
        _gateway.Verify(g => g.SearchAsync(It.IsAny<TransactionSearchRequest>()), Times.Never);
    }

    [TestMethod]
    public async Task ProcessPayment_CardDeclined_ReturnsTheErrorWithoutASearch()
    {
        _gateway.Setup(g => g.SaleAsync(It.IsAny<TransactionRequest>()))
            .ReturnsAsync(Mock.Of<Result<Transaction>>(r => !r.IsSuccess() && r.Message == "Declined"));
        var paymentTransaction = PreparePayment();

        var result = await ProcessPayment(paymentTransaction);

        StringAssert.Contains(result.Errors.Single(), "Declined");
        Assert.IsFalse(paymentTransaction.GatewayCheckRequired);
        _gateway.Verify(g => g.SearchAsync(It.IsAny<TransactionSearchRequest>()), Times.Never);
    }

    private PaymentTransaction PreparePayment()
    {
        _httpContextAccessor.HttpContext = new DefaultHttpContext { Session = new TestSession() };
        _customerService.Setup(c => c.GetCustomerById("c1"))
            .ReturnsAsync(new Customer { BillingAddress = new Address() });
        return new PaymentTransaction {
            CustomerId = "c1", CurrencyCode = "USD", OrderCode = "CODE1", TransactionAmount = 100, Temp = true
        };
    }

    private Task<Grand.Business.Core.Utilities.Checkout.ProcessPaymentResult> ProcessPayment(PaymentTransaction paymentTransaction)
    {
        return _scope.ServiceProvider.GetRequiredService<TestBrainTreePaymentProvider>().ProcessPayment(paymentTransaction);
    }

    private static string? OrderIdOf(string xml)
    {
        var document = new XmlDocument();
        document.LoadXml(xml);
        return document.GetElementsByTagName("order-id")[0]?.InnerText;
    }

    private static ResourceCollection<Transaction> Found(params string[] ids)
    {
        var xml = new XmlDocument();
        xml.LoadXml("<search-results><page-size type=\"integer\">50</page-size><ids type=\"array\">" +
                    string.Concat(ids.Select(id => $"<item>{id}</item>")) + "</ids></search-results>");
        return new ResourceCollection<Transaction>(new NodeWrapper(xml.DocumentElement), _ => []);
    }

    //the gateway is a mock, so no request leaves the test
    private sealed class TestBrainTreePaymentProvider(
        IRequestTranslationService translationService,
        ICustomerService customerService,
        IHttpContextAccessor httpContextAccessor,
        IShoppingCartSubTotalService shoppingCartSubTotalService,
        ICurrencyService currencyService,
        IContextAccessor contextAccessor,
        IPaymentTransactionService paymentTransactionService,
        ILogger<BrainTreePaymentProvider> logger,
        BrainTreePaymentSettings settings,
        ITransactionGateway transactionGateway)
        : BrainTreePaymentProvider(translationService, customerService, httpContextAccessor,
            shoppingCartSubTotalService, currencyService, contextAccessor, paymentTransactionService, logger, settings)
    {
        protected override IBraintreeGateway CreateGateway()
        {
            return Mock.Of<IBraintreeGateway>(g => g.Transaction == transactionGateway);
        }
    }

    private sealed class TestSession : ISession
    {
        private readonly Dictionary<string, byte[]> _values = new();
        public bool IsAvailable => true;
        public string Id => "test";
        public IEnumerable<string> Keys => _values.Keys;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public bool TryGetValue(string key, [NotNullWhen(true)] out byte[]? value) => _values.TryGetValue(key, out value);
        public void Set(string key, byte[] value) => _values[key] = value;
        public void Remove(string key) => _values.Remove(key);
        public void Clear() => _values.Clear();
    }
}
