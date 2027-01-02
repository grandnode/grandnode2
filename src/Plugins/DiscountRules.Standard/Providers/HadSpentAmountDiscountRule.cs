using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Orders;
using Grand.Web.Common.Localization;
using System.Collections.Concurrent;
using System.Globalization;

namespace DiscountRules.Standard.Providers;

public class HadSpentAmountDiscountRule : IDiscountRule
{
    private readonly IOrderService _orderService;
    private readonly IRequestTranslationService _translationService;

    //a product list checks the rule for each of its products, all at once; the rule is scoped,
    //so the orders of a customer are read once per request. Lazy: the products continue on several threads
    private readonly ConcurrentDictionary<(string StoreId, string CustomerId), Lazy<Task<double>>>
        _spentAmounts = new();

    public HadSpentAmountDiscountRule(IOrderService orderService, IRequestTranslationService translationService)
    {
        _orderService = orderService;
        _translationService = translationService;
    }

    /// <summary>
    ///     Check discount requirement
    /// </summary>
    /// <param name="request">
    ///     Object that contains all information required to check the requirement (Current customer,
    ///     discount, etc)
    /// </param>
    /// <returns>true - requirement is met; otherwise, false</returns>
    public async Task<DiscountRuleValidationResult> CheckRequirement(DiscountRuleValidationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        //invalid by default
        var result = new DiscountRuleValidationResult();

        if (!double.TryParse(request.DiscountRule.Metadata, NumberStyles.Float, CultureInfo.InvariantCulture,
                out var spentAmountRequirement)) return result;

        if (spentAmountRequirement == 0)
        {
            //valid
            result.IsValid = true;
            return result;
        }

        var spentAmount = await _spentAmounts.GetOrAdd((request.Store.Id, request.Customer.Id),
            key => new Lazy<Task<double>>(() => GetSpentAmount(key.StoreId, key.CustomerId))).Value;
        if (spentAmount > spentAmountRequirement)
            result.IsValid = true;
        else
            result.UserError =
                _translationService.GetResource("Plugins.DiscountRules.Standard.HadSpentAmount.NotEnough");
        return result;
    }

    private async Task<double> GetSpentAmount(string storeId, string customerId)
    {
        var orders = await _orderService.SearchOrders(storeId,
            customerId: customerId,
            os: (int)OrderStatusSystem.Complete);
        return orders.Sum(o => o.OrderTotal);
    }

    /// <summary>
    ///     Get URL for rule configuration
    /// </summary>
    /// <param name="discountId">Discount identifier</param>
    /// <param name="discountRequirementId">Discount requirement identifier (if editing)</param>
    /// <returns>URL</returns>
    public string GetConfigurationUrl(string discountId, string discountRequirementId)
    {
        //configured 
        var result = $"/DiscountRulesHadSpentAmount/Configure/?discountId=" + discountId;
        if (!string.IsNullOrEmpty(discountRequirementId))
            result += $"&discountRequirementId={discountRequirementId}";
        return result;
    }

    public string FriendlyName => "Customer had spent x.xx amount";

    public string SystemName => "DiscountRules.Standard.HadSpentAmount";
}