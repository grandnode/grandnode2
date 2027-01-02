using DiscountRules.Standard.Providers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain;
using Grand.Domain.Customers;
using Grand.Domain.Discounts;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Domain.Stores;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Globalization;

namespace Grand.Modules.Tests.Plugins.DiscountRules;

[TestClass]
public class HadSpentAmountDiscountRuleTests
{
    private readonly Mock<IOrderService> _orderService;
    private readonly HadSpentAmountDiscountRule _rule;

    public HadSpentAmountDiscountRuleTests()
    {
        _orderService = new Mock<IOrderService>();
        var translationService = new Mock<IRequestTranslationService>();
        translationService.Setup(x => x.GetResource(It.IsAny<string>())).Returns<string>(key => key);
        _rule = new HadSpentAmountDiscountRule(_orderService.Object, translationService.Object);
    }

    private void CompletedOrdersTotal(double orderTotal, string storeId = "store1", string customerId = "customer1")
    {
        _orderService.Setup(x => x.SearchOrders(storeId, It.IsAny<string>(), customerId, It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), (int)OrderStatusSystem.Complete,
                It.IsAny<PaymentStatus?>(), It.IsAny<ShippingStatus?>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new PagedList<Order>([new Order { OrderTotal = orderTotal }], 0, int.MaxValue));
    }

    private static DiscountRuleValidationRequest Request(string spentAmount, string customerId = "customer1",
        string storeId = "store1")
    {
        return new DiscountRuleValidationRequest {
            Discount = new Discount(),
            DiscountRule = new DiscountRule { Metadata = spentAmount },
            Customer = new Customer { Id = customerId },
            Store = new Store { Id = storeId }
        };
    }

    private void VerifyOrdersRead(Times times)
    {
        _orderService.Verify(x => x.SearchOrders(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<int?>(),
            It.IsAny<PaymentStatus?>(), It.IsAny<ShippingStatus?>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<bool>()), times);
    }

    [TestMethod]
    public async Task CheckRequirement_ForManyProducts_ReadsTheOrdersOnce()
    {
        CompletedOrdersTotal(100);

        var results = await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => _rule.CheckRequirement(Request("50"))));
        //another rule of the same kind compares the same total with its own amount
        var higher = await _rule.CheckRequirement(Request("500"));

        Assert.IsTrue(results.All(x => x.IsValid));
        Assert.IsFalse(higher.IsValid);
        VerifyOrdersRead(Times.Once());
    }

    [TestMethod]
    public async Task CheckRequirement_AnotherCustomerOrStore_ReadsTheirOrders()
    {
        CompletedOrdersTotal(100);
        CompletedOrdersTotal(10, customerId: "customer2");
        CompletedOrdersTotal(20, storeId: "store2");

        var own = await _rule.CheckRequirement(Request("50"));
        var otherCustomer = await _rule.CheckRequirement(Request("50", customerId: "customer2"));
        var otherStore = await _rule.CheckRequirement(Request("50", storeId: "store2"));

        Assert.IsTrue(own.IsValid);
        Assert.IsFalse(otherCustomer.IsValid);
        Assert.IsFalse(otherStore.IsValid);
        VerifyOrdersRead(Times.Exactly(3));
    }

    [TestMethod]
    [DataRow("en-US")]
    [DataRow("de-DE")]
    [DataRow("pl-PL")]
    public async Task CheckRequirement_FractionalRequirement_ParsedRegardlessOfCulture(string cultureName)
    {
        CompletedOrdersTotal(100);

        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(cultureName);
        try
        {
            var result = await _rule.CheckRequirement(Request("99.99"));

            Assert.IsTrue(result.IsValid);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [TestMethod]
    public async Task CheckRequirement_SpentNotAboveRequirement_IsNotValid()
    {
        CompletedOrdersTotal(99.99);

        var result = await _rule.CheckRequirement(Request("99.99"));

        Assert.IsFalse(result.IsValid);
        Assert.AreEqual("Plugins.DiscountRules.Standard.HadSpentAmount.NotEnough", result.UserError);
    }

    [TestMethod]
    public async Task CheckRequirement_InvalidMetadata_IsNotValid()
    {
        var result = await _rule.CheckRequirement(Request("abc"));

        Assert.IsFalse(result.IsValid);
        _orderService.VerifyNoOtherCalls();
    }
}
