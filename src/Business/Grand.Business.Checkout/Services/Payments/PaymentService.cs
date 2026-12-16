using Grand.Business.Core.Enums.Checkout;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Infrastructure.Extensions;
using Grand.SharedKernel;

namespace Grand.Business.Checkout.Services.Payments;

/// <summary>
///     Payment service
/// </summary>
public class PaymentService : IPaymentService
{
    #region Ctor

    /// <summary>
    ///     Ctor
    /// </summary>
    /// <param name="paymentSettings">Payment settings</param>
    /// <param name="paymentProviders">Payment providers</param>
    /// <param name="settingService">Setting service</param>
    /// <param name="orderService">Order service</param>
    public PaymentService(PaymentSettings paymentSettings,
        IEnumerable<IPaymentProvider> paymentProviders,
        ISettingService settingService,
        IOrderService orderService)
    {
        _paymentSettings = paymentSettings;
        _paymentProviders = paymentProviders;
        _settingService = settingService;
        _orderService = orderService;
    }

    #endregion

    #region Fields

    private readonly PaymentSettings _paymentSettings;
    private readonly IEnumerable<IPaymentProvider> _paymentProviders;
    private readonly ISettingService _settingService;
    private readonly IOrderService _orderService;

    #endregion

    #region Methods

    /// <summary>
    ///     Load active payment methods
    /// </summary>
    /// <param name="customer">Customer</param>
    /// <param name="storeId">Store ident</param>
    /// <param name="filterByCountryId">Specified country</param>
    /// <returns>Payment methods</returns>
    public virtual async Task<IList<IPaymentProvider>> LoadActivePaymentMethods(Customer? customer = null,
        string storeId = "", string filterByCountryId = "")
    {
        var pm = (await LoadAllPaymentMethods(customer, storeId, filterByCountryId))
            .Where(provider =>
                _paymentSettings.ActivePaymentProviderSystemNames.Contains(provider.SystemName,
                    StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (customer == null) return await Task.FromResult(pm);
        var selectedShippingOption = customer.GetUserFieldFromEntity<ShippingOption>(
            SystemCustomerFieldNames.SelectedShippingOption, storeId);

        if (selectedShippingOption == null) return await Task.FromResult(pm);
        for (var i = pm.Count - 1; i >= 0; i--)
        {
            var restrictedGroupIds =await  GetRestrictedShippingIds(pm[i], storeId);
            if (selectedShippingOption.Name != null && restrictedGroupIds.Contains(selectedShippingOption.Name))
                pm.Remove(pm[i]);
        }

        return await Task.FromResult(pm);
    }

    /// <summary>
    ///     Load payment provider by system name
    /// </summary>
    /// <param name="systemName">System name</param>
    /// <returns>Found payment provider</returns>
    public virtual IPaymentProvider? LoadPaymentMethodBySystemName(string? systemName)
    {
        return _paymentProviders.FirstOrDefault(
            x => x.SystemName.Equals(systemName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Load all payment providers
    /// </summary>
    /// <param name="storeId">Store ident</param>
    /// <param name="customer">Customer</param>
    /// <param name="filterByCountryId">Load records allowed only in a specified country; pass "" to load all records</param>
    /// <returns>Payment providers</returns>
    public virtual async Task<IList<IPaymentProvider>> LoadAllPaymentMethods(Customer? customer = null, string storeId = "",
        string filterByCountryId = "")
    {
        var paymentMethods = _paymentProviders
            .Where(x =>
                x.IsAuthenticateStore(storeId) &&
                x.IsAuthenticateGroup(customer))
            .OrderBy(x => x.Priority).ToList();

        if (string.IsNullOrEmpty(filterByCountryId))
            return paymentMethods;

        var filteredPaymentMethods = new List<IPaymentProvider>();
        foreach (var pm in paymentMethods)
        {
            var restrictedCountryIds = await GetRestrictedCountryIds(pm, storeId);
            if (!restrictedCountryIds.Contains(filterByCountryId))
            {
                filteredPaymentMethods.Add(pm);
            }
        }
        return filteredPaymentMethods;
    }

    /// <summary>
    ///     Gets a list of country identifiers in which a certain payment method is now allowed
    /// </summary>
    /// <param name="paymentMethod">Payment method</param>
    /// <returns>A list of country identifiers</returns>
    public virtual async Task<IList<string>> GetRestrictedCountryIds(IPaymentProvider paymentMethod, string storeId = "")
    {
        ArgumentNullException.ThrowIfNull(paymentMethod);

        var settingKey = $"PaymentMethodRestictions.{paymentMethod.SystemName}";
        var restrictedCountryIds = await _settingService.GetSettingByKey<PaymentRestrictedSettings>(settingKey, storeId: storeId);
        return restrictedCountryIds == null ? new List<string>() : restrictedCountryIds.Ids;
    }

    /// <summary>
    ///     Gets a list of role identifiers in which a certain payment method is now allowed
    /// </summary>
    /// <param name="paymentMethod">Payment method</param>
    /// <returns>A list of role identifiers</returns>
    public virtual async Task<IList<string>> GetRestrictedShippingIds(IPaymentProvider paymentMethod, string storeId = "")
    {
        ArgumentNullException.ThrowIfNull(paymentMethod);

        var settingKey = $"PaymentMethodRestictionsShipping.{paymentMethod.SystemName}";
        var restrictedShippingIds = await _settingService.GetSettingByKey<PaymentRestrictedSettings>(settingKey, storeId: storeId);
        return restrictedShippingIds == null ? new List<string>() : restrictedShippingIds.Ids;
    }

    /// <summary>
    ///     Saves a list of country identifiers in which a certain payment method is now allowed
    /// </summary>
    /// <param name="paymentMethod">Payment method</param>
    /// <param name="countryIds">A list of country identifiers</param>
    public virtual async Task SaveRestrictedCountryIds(IPaymentProvider paymentMethod, List<string> countryIds, string storeId = "")
    {
        ArgumentNullException.ThrowIfNull(paymentMethod);

        var settingKey = $"PaymentMethodRestictions.{paymentMethod.SystemName}";
        await _settingService.SetSetting(settingKey, new PaymentRestrictedSettings { Ids = countryIds }, storeId);
    }

    /// <summary>
    ///     Saves a list of role identifiers in which a certain payment method is now allowed
    /// </summary>
    /// <param name="paymentMethod">Payment method</param>
    /// <param name="groupIds">A list of group identifiers</param>
    public virtual async Task SaveRestrictedGroupIds(IPaymentProvider paymentMethod, List<string> groupIds)
    {
        ArgumentNullException.ThrowIfNull(paymentMethod);

        var settingKey = $"PaymentMethodRestictionsGroup.{paymentMethod.SystemName}";
        await _settingService.SetSetting(settingKey, new PaymentRestrictedSettings { Ids = groupIds });
    }

    /// <summary>
    ///     Saves a list of shipping identifiers in which a certain payment method is now allowed
    /// </summary>
    /// <param name="paymentMethod">Payment method</param>
    /// <param name="shippingIds">A list of country identifiers</param>
    public virtual async Task SaveRestrictedShippingIds(IPaymentProvider paymentMethod, List<string> shippingIds, string storeId = "")
    {
        ArgumentNullException.ThrowIfNull(paymentMethod);

        var settingKey = $"PaymentMethodRestictionsShipping.{paymentMethod.SystemName}";
        await _settingService.SetSetting(settingKey, new PaymentRestrictedSettings { Ids = shippingIds }, storeId);
    }

    /// <summary>
    ///     Process a payment
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    /// <returns>Process payment result</returns>
    public virtual async Task<ProcessPaymentResult> ProcessPayment(PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        if (paymentTransaction.TransactionAmount == 0)
        {
            var result = new ProcessPaymentResult {
                NewPaymentTransactionStatus = TransactionStatus.Paid
            };
            return result;
        }

        var paymentMethod = LoadPaymentMethodBySystemName(paymentTransaction.PaymentMethodSystemName);
        if (paymentMethod == null)
            throw new GrandException("Payment method couldn't be loaded");
        return await paymentMethod.ProcessPayment(paymentTransaction);
    }

    /// <summary>
    ///     Post process payment
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    public virtual async Task PostProcessPayment(PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        if (paymentTransaction.TransactionStatus == TransactionStatus.Paid)
            return;

        var paymentMethod = LoadPaymentMethodBySystemName(paymentTransaction.PaymentMethodSystemName);
        if (paymentMethod == null)
            throw new GrandException("Payment method couldn't be loaded");
        await paymentMethod.PostProcessPayment(paymentTransaction);
    }

    /// <summary>
    ///     Post redirect payment (used by payment gateways that redirecting to a another URL)
    /// </summary>
    /// <param name="paymentTransaction">Payment Transaction</param>
    public virtual async Task<string> PostRedirectPayment(PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        //already paid or order.OrderTotal == 0
        if (paymentTransaction.TransactionStatus == TransactionStatus.Paid)
            return "";

        var paymentMethod = LoadPaymentMethodBySystemName(paymentTransaction.PaymentMethodSystemName);
        if (paymentMethod == null)
            throw new GrandException("Payment method couldn't be loaded");
        return await paymentMethod.PostRedirectPayment(paymentTransaction);
    }

    /// <summary>
    ///     Cancel payment transaction
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    public virtual async Task CancelPayment(PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        var paymentMethod = LoadPaymentMethodBySystemName(paymentTransaction.PaymentMethodSystemName);
        if (paymentMethod == null)
            throw new GrandException("Payment method couldn't be loaded");
        await paymentMethod.CancelPayment(paymentTransaction);
    }


    /// <summary>
    ///     Gets a value indicating whether customers can complete a payment after order is placed but not completed (for
    ///     redirection payment methods)
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    /// <returns>Result</returns>
    public virtual async Task<bool> CanRePostRedirectPayment(PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        if (!_paymentSettings.AllowRePostingPayments)
            return false;

        var paymentMethod = LoadPaymentMethodBySystemName(paymentTransaction.PaymentMethodSystemName);
        if (paymentMethod is not { PaymentMethodType: PaymentMethodType.Redirection })
            return false; //Payment method couldn't be loaded (for example, was uninstalled)

        if (paymentTransaction.TransactionStatus is TransactionStatus.Canceled or not TransactionStatus.Pending)
            return false; //do not allow for cancelled orders

        //a provider may leave its transaction Pending when the order is cancelled
        var order = await _orderService.GetOrderByGuid(paymentTransaction.OrderGuid);
        if (order is not { Deleted: false } || order.OrderStatusId == (int)OrderStatusSystem.Cancelled)
            return false;

        return await paymentMethod.CanRePostRedirectPayment(paymentTransaction);
    }


    /// <summary>
    ///     Gets an additional handling fee of a payment method
    /// </summary>
    /// <param name="cart">Shopping cart</param>
    /// <param name="paymentMethodSystemName">Payment method system name</param>
    /// <returns>Additional handling fee</returns>
    public virtual async Task<double> GetAdditionalHandlingFee(IList<ShoppingCartItem> cart,
        string? paymentMethodSystemName)
    {
        if (string.IsNullOrEmpty(paymentMethodSystemName))
            return 0;

        var paymentMethod = LoadPaymentMethodBySystemName(paymentMethodSystemName);
        if (paymentMethod == null)
            return 0;

        var result = await paymentMethod.GetAdditionalHandlingFee(cart);
        if (result < 0)
            result = 0;

        return result;
    }


    /// <summary>
    ///     Gets a value indicating whether capture is supported by payment method
    /// </summary>
    /// <param name="paymentMethodSystemName">Payment method system name</param>
    /// <returns>A value indicating whether capture is supported</returns>
    public virtual async Task<bool> SupportCapture(string? paymentMethodSystemName)
    {
        var paymentMethod = LoadPaymentMethodBySystemName(paymentMethodSystemName);
        if (paymentMethod == null)
            return false;
        return await paymentMethod.SupportCapture();
    }

    /// <summary>
    ///     Captures payment
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    /// <returns>Capture payment result</returns>
    public virtual async Task<CapturePaymentResult> Capture(PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        var paymentMethod = LoadPaymentMethodBySystemName(paymentTransaction.PaymentMethodSystemName);
        if (paymentMethod == null)
            throw new GrandException("Payment method couldn't be loaded");
        return await paymentMethod.Capture(paymentTransaction);
    }


    /// <summary>
    ///     Gets a value indicating whether partial refund is supported by payment method
    /// </summary>
    /// <param name="paymentMethodSystemName">Payment method system name</param>
    /// <returns>A value indicating whether partial refund is supported</returns>
    public virtual async Task<bool> SupportPartiallyRefund(string? paymentMethodSystemName)
    {
        var paymentMethod = LoadPaymentMethodBySystemName(paymentMethodSystemName);
        if (paymentMethod == null)
            return false;
        return await paymentMethod.SupportPartiallyRefund();
    }

    /// <summary>
    ///     Gets a value indicating whether refund is supported by payment method
    /// </summary>
    /// <param name="paymentMethodSystemName">Payment method system name</param>
    /// <returns>A value indicating whether refund is supported</returns>
    public virtual async Task<bool> SupportRefund(string? paymentMethodSystemName)
    {
        var paymentMethod = LoadPaymentMethodBySystemName(paymentMethodSystemName);
        if (paymentMethod == null)
            return false;
        return await paymentMethod.SupportRefund();
    }

    /// <summary>
    ///     Refunds a payment
    /// </summary>
    /// <param name="refundPaymentRequest">Request</param>
    /// <returns>Result</returns>
    public virtual async Task<RefundPaymentResult> Refund(RefundPaymentRequest refundPaymentRequest)
    {
        var paymentMethod =
            LoadPaymentMethodBySystemName(refundPaymentRequest.PaymentTransaction.PaymentMethodSystemName);
        if (paymentMethod == null)
            throw new GrandException("Payment method couldn't be loaded");
        return await paymentMethod.Refund(refundPaymentRequest);
    }


    /// <summary>
    ///     Gets a value indicating whether void is supported by payment method
    /// </summary>
    /// <param name="paymentMethodSystemName">Payment method system name</param>
    /// <returns>A value indicating whether void is supported</returns>
    public virtual async Task<bool> SupportVoid(string? paymentMethodSystemName)
    {
        var paymentMethod = LoadPaymentMethodBySystemName(paymentMethodSystemName);
        if (paymentMethod == null)
            return false;
        return await paymentMethod.SupportVoid();
    }

    /// <summary>
    ///     Gets a value indicating whether recurring payments are supported by payment method
    /// </summary>
    /// <param name="paymentMethodSystemName">Payment method system name</param>
    /// <returns>A value indicating whether recurring payments are supported</returns>
    public virtual async Task<bool> SupportRecurringPayment(string paymentMethodSystemName)
    {
        var paymentMethod = LoadPaymentMethodBySystemName(paymentMethodSystemName);
        if (paymentMethod == null)
            return false;
        return await paymentMethod.SupportRecurringPayment();
    }

    /// <summary>
    ///     Asks the payment method to stop the gateway schedule of a recurring payment
    /// </summary>
    /// <param name="recurringPayment">Recurring payment</param>
    /// <returns>Result; an error when the payment method could not be loaded</returns>
    public virtual async Task<CancelRecurringPaymentResult> CancelRecurringPayment(RecurringPayment recurringPayment)
    {
        ArgumentNullException.ThrowIfNull(recurringPayment);

        var paymentMethod = LoadPaymentMethodBySystemName(recurringPayment.PaymentMethodSystemName);
        if (paymentMethod == null)
        {
            var result = new CancelRecurringPaymentResult();
            result.AddError("Payment method couldn't be loaded");
            return result;
        }

        return await paymentMethod.CancelRecurringPayment(recurringPayment);
    }

    /// <summary>
    ///     Voids a payment
    /// </summary>
    /// <param name="paymentTransaction">Payment transaction</param>
    /// <returns>Result</returns>
    public virtual async Task<VoidPaymentResult> Void(PaymentTransaction paymentTransaction)
    {
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        var paymentMethod = LoadPaymentMethodBySystemName(paymentTransaction.PaymentMethodSystemName);
        if (paymentMethod == null)
            throw new GrandException("Payment method couldn't be loaded");
        return await paymentMethod.Void(paymentTransaction);
    }


    /// <summary>
    ///     Gets a payment method type
    /// </summary>
    /// <param name="paymentMethodSystemName">Payment method system name</param>
    /// <returns>A payment method type</returns>
    public virtual PaymentMethodType GetPaymentMethodType(string paymentMethodSystemName)
    {
        var paymentMethod = LoadPaymentMethodBySystemName(paymentMethodSystemName);
        return paymentMethod?.PaymentMethodType ?? PaymentMethodType.Other;
    }

    #endregion
}