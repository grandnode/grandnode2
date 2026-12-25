using DiscountRules.Standard.Controllers;
using DiscountRules.Standard.Models;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Domain.Customers;
using Grand.Domain.Discounts;
using Grand.Domain.Permissions;
using Grand.Infrastructure;
using Grand.Web.Common.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Globalization;

namespace Grand.Modules.Tests.Plugins.DiscountRules;

[TestClass]
public class DiscountRuleControllerCultureTests
{
    private readonly Mock<IContextAccessor> _contextAccessor = new();
    private readonly Mock<IDiscountService> _discountService = new();
    private readonly Mock<IRequestPermissionService> _permissionService = new();

    public DiscountRuleControllerCultureTests()
    {
        _contextAccessor.Setup(x => x.WorkContext.CurrentCustomer).Returns(new Customer());
        _permissionService.Setup(x => x.Authorize(StandardPermission.ManageDiscounts)).ReturnsAsync(true);
        var discount = new Discount { Id = "d1" };
        discount.DiscountRules.Add(new DiscountRule { Id = "r1", Metadata = "99.99" });
        _discountService.Setup(x => x.GetDiscountById("d1")).ReturnsAsync(discount);
    }

    private static async Task<T> UnderCulture<T>(string cultureName, Func<Task<T>> action)
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(cultureName);
        try
        {
            return await action();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [TestMethod]
    [DataRow("en-US")]
    [DataRow("de-DE")]
    [DataRow("pl-PL")]
    public async Task ShoppingCartAmount_Configure_ReadsStoredRequirementRegardlessOfCulture(string cultureName)
    {
        var controller = new DiscountRulesShoppingCartAmountController(_discountService.Object, _contextAccessor.Object,
            _permissionService.Object);

        var result = await UnderCulture(cultureName, () => controller.Configure("d1", "r1"));

        var model = (RequirementShoppingCartModel)((ViewResult)result).Model!;
        Assert.AreEqual(99.99, model.SpentAmount);
    }

    [TestMethod]
    [DataRow("en-US")]
    [DataRow("de-DE")]
    [DataRow("pl-PL")]
    public async Task HadSpentAmount_Configure_ReadsStoredRequirementRegardlessOfCulture(string cultureName)
    {
        var controller = new DiscountRulesHadSpentAmountController(_discountService.Object, _contextAccessor.Object,
            _permissionService.Object);

        var result = await UnderCulture(cultureName, () => controller.Configure("d1", "r1"));

        var model = (RequirementSpentAmountModel)((ViewResult)result).Model!;
        Assert.AreEqual(99.99, model.SpentAmount);
    }
}
