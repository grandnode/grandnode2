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

    private void CompletedOrdersTotal(double orderTotal)
    {
        _orderService.Setup(x => x.SearchOrders("store1", It.IsAny<string>(), "customer1", It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), (int)OrderStatusSystem.Complete,
                It.IsAny<PaymentStatus?>(), It.IsAny<ShippingStatus?>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new PagedList<Order>([new Order { OrderTotal = orderTotal }], 0, int.MaxValue));
    }

    private static DiscountRuleValidationRequest Request(string spentAmount)
    {
        return new DiscountRuleValidationRequest {
            Discount = new Discount(),
            DiscountRule = new DiscountRule { Metadata = spentAmount },
            Customer = new Customer { Id = "customer1" },
            Store = new Store { Id = "store1" }
        };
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
