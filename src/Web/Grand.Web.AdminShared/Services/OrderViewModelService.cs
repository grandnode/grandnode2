using Grand.Business.Core.Extensions;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Business.Core.Interfaces.Catalog.Discounts;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Addresses;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Queries.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Directory;
using Grand.Domain.Media;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Domain.Tax;
using Grand.Infrastructure;
using Grand.Web.AdminShared.Extensions;
using Grand.Web.AdminShared.Extensions.Mapping;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Orders;
using Grand.Web.Common.Localization;
using Grand.Mediator;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.Net;
using Grand.Business.Core.Queries.Checkout.Orders;

namespace Grand.Web.AdminShared.Services;

public class OrderViewModelService : IOrderViewModelService
{

    #region Fields

    private readonly IOrderService _orderService;
    private readonly IDateTimeService _dateTimeService;
    private readonly IPriceFormatter _priceFormatter;
    private readonly IDiscountService _discountService;
    private readonly IRequestTranslationService _translationService;
    private readonly IContextAccessor _contextAccessor;
    private readonly ICurrencyService _currencyService;
    private readonly IPaymentService _paymentService;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly ICountryService _countryService;
    private readonly IProductService _productService;
    private readonly IGiftVoucherService _giftVoucherService;
    private readonly IDownloadService _downloadService;
    private readonly IStoreService _storeService;
    private readonly IVendorService _vendorService;
    private readonly ISalesEmployeeService _salesEmployeeService;
    private readonly IAddressAttributeParser _addressAttributeParser;
    private readonly IAffiliateService _affiliateService;
    private readonly IPictureService _pictureService;
    private readonly ICustomerService _customerService;
    private readonly IWarehouseService _warehouseService;
    private readonly CurrencySettings _currencySettings;
    private readonly TaxSettings _taxSettings;
    private readonly AddressSettings _addressSettings;
    private readonly IOrderTagService _orderTagService;
    private readonly IOrderStatusService _orderStatusService;
    private readonly IMediator _mediator;
    private readonly IEnumTranslationService _enumTranslationService;
    private readonly IAdminDataScope<Order> _scope;
    private readonly IOrderApprovalService _orderApprovalService;
    private readonly IShipmentService _shipmentService;
    private readonly IAdminDataScope<MerchandiseReturn> _merchandiseReturnScope;
    private readonly IRecurringPaymentService _recurringPaymentService;

    #endregion

    #region Ctor

    public OrderViewModelService(IOrderService orderService,
        IDateTimeService dateTimeService,
        IPriceFormatter priceFormatter,
        IDiscountService discountService,
        IRequestTranslationService translationService,
        IContextAccessor contextAccessor,
        ICurrencyService currencyService,
        IPaymentService paymentService,
        IPaymentTransactionService paymentTransactionService,
        ICountryService countryService,
        IProductService productService,
        IGiftVoucherService giftVoucherService,
        IDownloadService downloadService,
        IStoreService storeService,
        IVendorService vendorService,
        ISalesEmployeeService salesEmployeeService,
        IAddressAttributeParser addressAttributeParser,
        IAffiliateService affiliateService,
        IPictureService pictureService,
        ICustomerService customerService,
        IWarehouseService warehouseService,
        CurrencySettings currencySettings,
        TaxSettings taxSettings,
        AddressSettings addressSettings,
        IOrderTagService orderTagService,
        IOrderStatusService orderStatusService,
        IMediator mediator,
        IEnumTranslationService enumTranslationService,
        IAdminDataScope<Order> scope,
        IOrderApprovalService orderApprovalService,
        IShipmentService shipmentService,
        IAdminDataScope<MerchandiseReturn> merchandiseReturnScope,
        IRecurringPaymentService recurringPaymentService)
    {
        _recurringPaymentService = recurringPaymentService;
        _orderApprovalService = orderApprovalService;
        _shipmentService = shipmentService;
        _orderService = orderService;
        _dateTimeService = dateTimeService;
        _priceFormatter = priceFormatter;
        _discountService = discountService;
        _translationService = translationService;
        _contextAccessor = contextAccessor;
        _currencyService = currencyService;
        _paymentService = paymentService;
        _paymentTransactionService = paymentTransactionService;
        _countryService = countryService;
        _productService = productService;
        _giftVoucherService = giftVoucherService;
        _downloadService = downloadService;
        _storeService = storeService;
        _vendorService = vendorService;
        _salesEmployeeService = salesEmployeeService;
        _addressAttributeParser = addressAttributeParser;
        _affiliateService = affiliateService;
        _pictureService = pictureService;
        _merchandiseReturnScope = merchandiseReturnScope;
        _warehouseService = warehouseService;
        _currencySettings = currencySettings;
        _taxSettings = taxSettings;
        _addressSettings = addressSettings;
        _customerService = customerService;
        _orderTagService = orderTagService;
        _orderStatusService = orderStatusService;
        _mediator = mediator;
        _enumTranslationService = enumTranslationService;
        _scope = scope;
    }

    #endregion


    public virtual async Task<OrderListModel> PrepareOrderListModel(
        int? orderStatusId = null,
        int? paymentStatusId = null,
        int? shippingStatusId = null,
        DateTime? startDate = null,
        string? storeId = null,
        string? code = null)
    {
        //order statuses
        var statuses = await _orderStatusService.GetAll();
        var model = new OrderListModel {
            AvailableOrderStatuses = statuses
                .Select(x => new SelectListItem { Value = x.StatusId.ToString(), Text = x.Name }).ToList()
        };
        model.AvailableOrderStatuses.Insert(0,
            new SelectListItem { Text = _translationService.GetResource("Admin.Common.All"), Value = " " });
        if (orderStatusId.HasValue)
        {
            //pre-select value?
            var item = model.AvailableOrderStatuses.FirstOrDefault(x => x.Value == orderStatusId.Value.ToString());
            if (item != null)
                item.Selected = true;
        }

        //payment statuses
        model.AvailablePaymentStatuses = _enumTranslationService.ToSelectList(PaymentStatus.Pending, false).ToList();
        model.AvailablePaymentStatuses.Insert(0,
            new SelectListItem { Text = _translationService.GetResource("Admin.Common.All"), Value = " " });
        if (paymentStatusId.HasValue)
        {
            //pre-select value?
            var item = model.AvailablePaymentStatuses.FirstOrDefault(x =>
                x.Value == paymentStatusId.Value.ToString());
            if (item != null)
                item.Selected = true;
        }

        //order's tags
        model.AvailableOrderTags.Add(new SelectListItem { Text = _translationService.GetResource("Admin.Common.All"), Value = " " });
        foreach (var s in await _orderTagService.GetAllOrderTags())
            model.AvailableOrderTags.Add(new SelectListItem { Text = s.Name, Value = s.Id });

        //shipping statuses
        model.AvailableShippingStatuses = _enumTranslationService.ToSelectList(ShippingStatus.ShippingNotRequired, false).ToList();
        model.AvailableShippingStatuses.Insert(0,
            new SelectListItem { Text = _translationService.GetResource("Admin.Common.All"), Value = " " });

        if (shippingStatusId.HasValue)
        {
            //pre-select value?
            var item = model.AvailableShippingStatuses.FirstOrDefault(x =>
                x.Value == shippingStatusId.Value.ToString());
            if (item != null)
                item.Selected = true;
        }

        //stores
        model.AvailableStores.Add(new SelectListItem { Text = _translationService.GetResource("Admin.Common.All"), Value = " " });
        foreach (var s in (await _storeService.GetAllStores()).Where(x =>
                     x.Id == storeId || string.IsNullOrWhiteSpace(storeId)))
            model.AvailableStores.Add(new SelectListItem { Text = s.Shortcut, Value = s.Id });

        //vendors
        model.AvailableVendors.Add(new SelectListItem { Text = _translationService.GetResource("Admin.Common.All"), Value = " " });
        foreach (var v in await _vendorService.GetAllVendors(showHidden: true))
            model.AvailableVendors.Add(new SelectListItem { Text = v.Name, Value = v.Id });

        //warehouses
        model.AvailableWarehouses.Add(new SelectListItem { Text = _translationService.GetResource("Admin.Common.All"), Value = " " });
        foreach (var w in await _warehouseService.GetAllWarehouses())
            model.AvailableWarehouses.Add(new SelectListItem { Text = w.Name, Value = w.Id });

        //payment methods
        model.AvailablePaymentMethods = await _paymentService.PaymentMethodSelectList(_translationService, storeId);

        //billing countries
        foreach (var c in await _countryService.GetAllCountriesForBilling(showHidden: true))
            model.AvailableCountries.Add(new SelectListItem { Text = c.Name, Value = c.Id });

        model.AvailableCountries.Insert(0,
            new SelectListItem { Text = _translationService.GetResource("Admin.Common.All"), Value = " " });

        if (startDate.HasValue)
            model.StartDate = startDate.Value;

        if (!string.IsNullOrEmpty(code))
            model.GoDirectlyToNumber = code;

        return model;
    }

    public virtual async Task<(IEnumerable<OrderModel> orderModels, int totalCount)> PrepareOrderModel(
        OrderListModel model, int pageIndex, int pageSize)
    {
        DateTime? startDateValue = model.StartDate == null
            ? null
            : _dateTimeService.ConvertToUtcTime(model.StartDate.Value, _dateTimeService.CurrentTimeZone);

        DateTime? endDateValue = model.EndDate == null
            ? null
            : _dateTimeService.ConvertToUtcTime(model.EndDate.Value, _dateTimeService.CurrentTimeZone).AddDays(1);

        int? orderStatus = model.OrderStatusId > 0 ? model.OrderStatusId : null;
        var paymentStatus = model.PaymentStatusId > 0 ? (PaymentStatus?)model.PaymentStatusId : null;
        var shippingStatus =
            model.ShippingStatusId.HasValue ? (ShippingStatus?)model.ShippingStatusId : null;


        var filterByProductId = "";
        var product = await _productService.GetProductById(model.ProductId);
        if (product != null)
            filterByProductId = model.ProductId;

        var salesEmployeeId = _contextAccessor.WorkContext.CurrentCustomer.SeId;

        //load orders
        var orders = await _orderService.SearchOrders(
            model.StoreId,
            model.VendorId,
            model.CustomerId,
            filterByProductId,
            warehouseId: model.WarehouseId,
            salesEmployeeId: salesEmployeeId,
            paymentMethodSystemName: model.PaymentMethodSystemName,
            createdFromUtc: startDateValue,
            createdToUtc: endDateValue,
            os: orderStatus,
            ps: paymentStatus,
            ss: shippingStatus,
            billingEmail: model.BillingEmail,
            billingLastName: model.BillingLastName,
            billingCountryId: model.BillingCountryId,
            orderGuid: model.OrderGuid,
            orderCode: model.GoDirectlyToNumber,
            pageIndex: pageIndex - 1,
            pageSize: pageSize,
            orderTagId: model.OrderTag,
            purchaseOrderNumber: model.PurchaseOrderNumber,
            overdueOnly: model.OverdueOnly);


        var primaryStoreCurrency = await _currencyService.GetCurrencyById(_currencySettings.PrimaryStoreCurrencyId);
        if (primaryStoreCurrency == null)
            throw new Exception("Cannot load primary store currency");

        var status = await _orderStatusService.GetAll();
        var items = new List<OrderModel>();
        foreach (var x in orders)
        {
            var store = await _storeService.GetStoreById(x.StoreId);
            var orderTotal = _priceFormatter.FormatPrice(x.OrderTotal,
                await _currencyService.GetCurrencyByCode(x.CustomerCurrencyCode));
            items.Add(new OrderModel {
                Id = x.Id,
                OrderNumber = x.OrderNumber,
                Code = x.Code,
                StoreName = store != null ? store.Shortcut : "Unknown",
                OrderTotal = orderTotal,
                CurrencyCode = x.CustomerCurrencyCode,
                OrderStatus = status.FirstOrDefault(y => y.StatusId == x.OrderStatusId)?.Name,
                OrderStatusId = x.OrderStatusId,
                PaymentStatus = _enumTranslationService.GetTranslationEnum(x.PaymentStatusId),
                ShippingStatus = _enumTranslationService.GetTranslationEnum(x.ShippingStatusId),
                CustomerEmail = x.BillingAddress?.Email,
                CustomerId = x.CustomerId,
                CustomerFullName = $"{x.BillingAddress?.FirstName} {x.BillingAddress?.LastName}",
                CreatedOn = _dateTimeService.ConvertToUserTime(x.CreatedOnUtc, DateTimeKind.Utc)
            });
        }

        return (items, orders.TotalCount);
    }


    /// <summary>
    ///     The order's approval request, for the panels that own the whole order: a vendor sees neither it nor its reasons
    /// </summary>
    public virtual async Task PrepareOrderRecurringPayment(OrderModel model, Order order)
    {
        //the vendor panel has no recurring payment screens
        if (_scope.DefaultVendorId is not null)
            return;

        model.RecurringCycleNumber = order.RecurringCycleNumber;
        switch (order.RecurringCycleNumber)
        {
            case 1:
                model.RecurringPaymentId =
                    (await _recurringPaymentService.GetRecurringPaymentByInitialOrderId(order.Id))?.Id;
                break;
            //a cycle order copies the initial order's store and sales employee, so whoever opens one can open the other
            case > 1 when !string.IsNullOrEmpty(order.InitialOrderId):
                var initialOrder = await _orderService.GetOrderById(order.InitialOrderId);
                if (initialOrder == null)
                    break;
                model.InitialOrderNumber = initialOrder.OrderNumber;
                if (!initialOrder.Deleted)
                    model.InitialOrderId = initialOrder.Id;
                break;
        }
    }

    public virtual async Task PrepareOrderApprovalDetails(OrderModel model, Order order)
    {
        if (_scope.DefaultVendorId is not null)
            return;

        var approval = await _orderApprovalService.GetByOrderId(order.Id);
        if (approval == null)
            return;

        model.ApprovalStatus = _enumTranslationService.GetTranslationEnum(approval.Status);
        model.ApprovalDecider = _enumTranslationService.GetTranslationEnum(approval.Decider);
        model.ApprovalReasons = approval.Reasons;
        model.CanDecideApproval = CanDecideApproval(approval, order);
    }

    public virtual async Task<OrderApprovalDecisionModel?> PrepareOrderApprovalDecisionModel(Order order)
    {
        if (_scope.DefaultVendorId is not null)
            return null;

        var approval = await _orderApprovalService.GetByOrderId(order.Id);
        if (approval == null || !CanDecideApproval(approval, order))
            return null;

        return new OrderApprovalDecisionModel {
            OrderId = order.Id,
            OrderNumber = order.OrderNumber,
            Reasons = approval.Reasons
        };
    }

    /// <summary>
    ///     An open request the store decides; a company's stays with the company, and nobody decides their own order
    /// </summary>
    private bool CanDecideApproval(OrderApproval approval, Order order)
    {
        return approval is { Status: OrderApprovalStatus.Pending, Decider: OrderApprovalDecider.Store } &&
               order.OrderStatusId == (int)OrderStatusSystem.AwaitingApproval &&
               approval.CustomerId != _contextAccessor.WorkContext.CurrentCustomer.Id;
    }

    /// <summary>
    ///     The order's merchandise returns, as the panel's return list scopes them: a vendor sees its own, the store
    ///     panel its store's
    /// </summary>
    public virtual async Task PrepareOrderMerchandiseReturns(OrderModel model, Order order)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(order);

        var merchandiseReturns = await _mediator.Send(new GetMerchandiseReturnQuery {
            OrderId = order.Id,
            StoreId = await _merchandiseReturnScope.GetDefaultStoreIdAsync() ?? "",
            VendorId = _merchandiseReturnScope.DefaultVendorId ?? ""
        });
        model.MerchandiseReturns = merchandiseReturns.Select(x => new OrderModel.MerchandiseReturnRowModel {
            Id = x.Id,
            ReturnNumber = x.ReturnNumber,
            CreatedOn = _dateTimeService.ConvertToUserTime(x.CreatedOnUtc, DateTimeKind.Utc),
            Status = _enumTranslationService.GetTranslationEnum(x.MerchandiseReturnStatus),
            ReturnMethod = x.ReturnShipping?.OptionName ?? "",
            Quantity = x.MerchandiseReturnItems.Sum(item => item.Quantity)
        }).ToList();
    }

    public virtual async Task PrepareOrderDetailsModel(OrderModel model, Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(model);

        model.Id = order.Id;
        model.OrderNumber = order.OrderNumber;
        model.Code = order.Code;
        model.PurchaseOrderNumber = order.PurchaseOrderNumber;
        //a calendar date: shown as stored, a time zone shift could move it to the day before
        model.PaymentDueDate = order.PaymentDueDateUtc?.Date;
        model.IsPaymentOverdue = order.IsPaymentOverdue(DateTime.UtcNow);
        model.OrderStatusId = order.OrderStatusId;
        model.OrderGuid = order.OrderGuid;

        var status = await _orderStatusService.GetAll();
        //Awaiting approval is set only by the checkout, so it is not offered as a target of a manual change
        if (_scope.DefaultVendorId is null)
            model.OrderStatuses = status
                .Where(x => x.StatusId != (int)OrderStatusSystem.AwaitingApproval || x.StatusId == order.OrderStatusId)
                .Select(x => new SelectListItem { Value = x.StatusId.ToString(), Text = x.Name }).ToList();
        model.OrderStatus = status.FirstOrDefault(x => x.StatusId == order.OrderStatusId)?.Name;
        //cancelling runs the order's side effects (stock, gift vouchers) for the whole order, so it is
        //offered to the panels that own the order, not to a vendor who sees only his own items
        if (_scope.DefaultVendorId is null)
        {
            model.CanCancelOrder = await _mediator.Send(new CanCancelOrderQuery { Order = order });
            model.IsCancellationUnfinished = order.IsCancellationUnfinished();
        }

        await PrepareOrderApprovalDetails(model, order);
        await PrepareOrderRecurringPayment(model, order);
        await PrepareOrderMerchandiseReturns(model, order);

        var store = await _storeService.GetStoreById(order.StoreId);
        model.StoreName = store != null ? store.Shortcut : "Unknown";
        if (_scope.DefaultVendorId is null)
            model.CustomerId = order.CustomerId;
        model.UserFields = order.UserFields;

        var customer = await _customerService.GetCustomerById(order.CustomerId);
        if (customer != null)
            model.CustomerInfo = !string.IsNullOrEmpty(customer.Email)
                ? customer.Email
                : _translationService.GetResource($"{_scope.ResourceKeyPrefix}.Customers.Guest");

        if (_scope.DefaultVendorId is null)
            model.CustomerIp = order.CustomerIp;
        model.VatNumber = order.VatNumber;
        model.CreatedOn = _dateTimeService.ConvertToUserTime(order.CreatedOnUtc, DateTimeKind.Utc);
        model.TaxDisplayType = _taxSettings.TaxDisplayType;

        if (_scope.DefaultVendorId is null)
        {
            if (!string.IsNullOrEmpty(order.AffiliateId))
            {
                var affiliate = await _affiliateService.GetAffiliateById(order.AffiliateId);
                if (affiliate != null)
                {
                    model.AffiliateId = affiliate.Id;
                    model.AffiliateName = affiliate.GetFullName();
                }
            }
        }

        if (_scope.DefaultVendorId is null)
        {
            if (!string.IsNullOrEmpty(order.SeId))
            {
                var salesEmployee = await _salesEmployeeService.GetSalesEmployeeById(order.SeId);
                if (salesEmployee != null)
                {
                    model.SalesEmployeeId = salesEmployee.Id;
                    model.SalesEmployeeName = salesEmployee.Name;
                }
            }
        }

        //order's tags
        if (_scope.DefaultVendorId is null)
        {
            if (order.OrderTags.Any())
            {
                var tagsName = new List<string>();
                foreach (var item in order.OrderTags)
                {
                    var tag = await _orderTagService.GetOrderTagById(item);
                    if (tag is { Name: not null })
                        tagsName.Add(tag.Name);
                }

                model.OrderTags = string.Join(",", tagsName);
            }
        }

        model.CurrencyRate = order.CurrencyRate;
        model.CurrencyCode = order.CustomerCurrencyCode;

        #region Order totals

        // primaryStoreCurrency/orderCurrency stay ungated: they're needed below (outside this
        // gate) to format each OrderItemModel's unit price/discount/subtotal/commission, which
        // Vendor's own OrderDetails.Products partial does render.
        var primaryStoreCurrency = await _currencyService.GetCurrencyByCode(order.PrimaryCurrencyCode) ??
                                   await _currencyService.GetCurrencyById(_currencySettings.PrimaryStoreCurrencyId);

        if (primaryStoreCurrency == null)
            throw new Exception("Cannot load primary store currency");

        var orderCurrency = await _currencyService.GetCurrencyByCode(order.CustomerCurrencyCode);
        if (orderCurrency == null)
            throw new Exception("Cannot load order currency");

        // Vendor's original service never populated the rest of this block (subtotal, discount,
        // shipping, tax, payment fee, order total, refund, loyalty points, gift vouchers,
        // discount usage, profit) - matches the gating already applied above for CustomerId,
        // CustomerIp, Affiliate, SalesEmployee, OrderTags and OrderStatuses (final review I2).
        // None of Vendor's own Order partials render these fields today, so this has no visible
        // behavior change for Vendor - it closes a latent exposure risk (e.g. a future shared
        // view rendering merchant Profit to a vendor).
        if (_scope.DefaultVendorId is null)
        {
        //subtotal
        model.OrderSubtotalInclTax = _priceFormatter.FormatPrice(order.OrderSubtotalInclTax, orderCurrency);
        model.OrderSubtotalExclTax = _priceFormatter.FormatPrice(order.OrderSubtotalExclTax, orderCurrency);
        model.OrderSubtotalInclTaxValue = order.OrderSubtotalInclTax;
        model.OrderSubtotalExclTaxValue = order.OrderSubtotalExclTax;
        //discount (applied to order subtotal)
        var orderSubtotalDiscountInclTaxStr =
            _priceFormatter.FormatPrice(order.OrderSubTotalDiscountInclTax, orderCurrency);
        var orderSubtotalDiscountExclTaxStr =
            _priceFormatter.FormatPrice(order.OrderSubTotalDiscountExclTax, orderCurrency);
        if (order.OrderSubTotalDiscountInclTax > 0)
            model.OrderSubTotalDiscountInclTax = orderSubtotalDiscountInclTaxStr;
        if (order.OrderSubTotalDiscountExclTax > 0)
            model.OrderSubTotalDiscountExclTax = orderSubtotalDiscountExclTaxStr;
        model.OrderSubTotalDiscountInclTaxValue = order.OrderSubTotalDiscountInclTax;
        model.OrderSubTotalDiscountExclTaxValue = order.OrderSubTotalDiscountExclTax;

        //shipping
        model.OrderShippingInclTax = _priceFormatter.FormatPrice(order.OrderShippingInclTax, orderCurrency);
        model.OrderShippingExclTax = _priceFormatter.FormatPrice(order.OrderShippingExclTax, orderCurrency);
        model.OrderShippingInclTaxValue = order.OrderShippingInclTax;
        model.OrderShippingExclTaxValue = order.OrderShippingExclTax;

        //payment method additional fee
        if (order.PaymentMethodAdditionalFeeInclTax > 0)
        {
            model.PaymentMethodAdditionalFeeInclTax =
                _priceFormatter.FormatPrice(order.PaymentMethodAdditionalFeeInclTax, orderCurrency);
            model.PaymentMethodAdditionalFeeExclTax =
                _priceFormatter.FormatPrice(order.PaymentMethodAdditionalFeeExclTax, orderCurrency);
        }

        model.PaymentMethodAdditionalFeeInclTaxValue = order.PaymentMethodAdditionalFeeInclTax;
        model.PaymentMethodAdditionalFeeExclTaxValue = order.PaymentMethodAdditionalFeeExclTax;

        //tax
        model.Tax = _priceFormatter.FormatPrice(order.OrderTax, orderCurrency);
        var displayTaxRates = _taxSettings.DisplayTaxRates && order.OrderTaxes.Any();
        var displayTax = !displayTaxRates;
        foreach (var tr in order.OrderTaxes)
            model.TaxRates.Add(new OrderModel.TaxRate {
                Rate = _priceFormatter.FormatTaxRate(tr.Percent),
                Value = _priceFormatter.FormatPrice(tr.Amount, orderCurrency)
            });

        model.DisplayTaxRates = displayTaxRates;
        model.DisplayTax = displayTax;
        model.TaxValue = order.OrderTax;
        //model.TaxRatesValue = order.TaxRates;

        //discount
        if (order.OrderDiscount > 0)
            model.OrderTotalDiscount = _priceFormatter.FormatPrice(-order.OrderDiscount, orderCurrency);
        model.OrderTotalDiscountValue = order.OrderDiscount;

        //gift vouchers
        foreach (var gcuh in await _giftVoucherService.GetAllGiftVoucherUsageHistory(order.Id))
        {
            var giftVoucher = await _giftVoucherService.GetGiftVoucherById(gcuh.GiftVoucherId);
            if (giftVoucher != null)
                model.GiftVouchers.Add(new OrderModel.GiftVoucher {
                    CouponCode = giftVoucher.Code,
                    Amount = _priceFormatter.FormatPrice(-gcuh.UsedValue, orderCurrency)
                });
        }

        //loyalty points
        if (order.RedeemedLoyaltyPoints > 0)
        {
            model.RedeemedLoyaltyPoints = order.RedeemedLoyaltyPoints;
            model.RedeemedLoyaltyPointsAmount =
                _priceFormatter.FormatPrice(-order.RedeemedLoyaltyPointsAmount, orderCurrency);
        }

        //total
        model.OrderTotal = _priceFormatter.FormatPrice(order.OrderTotal, orderCurrency);
        model.OrderTotalValue = order.OrderTotal;

        //refunded amount
        if (order.RefundedAmount > 0)
            model.RefundedAmount = _priceFormatter.FormatPrice(order.RefundedAmount, orderCurrency);

        var suggestedRefundedAmount = order.OrderItems.Sum(x => x.CancelAmount);
        if (suggestedRefundedAmount > 0)
            model.SuggestedRefundedAmount = _priceFormatter.FormatPrice(suggestedRefundedAmount, orderCurrency);

        //used discounts
        var duh = await _mediator.Send(new GetDiscountUsageHistoryQuery { OrderId = order.Id });

        foreach (var d in duh)
        {
            var discount = await _discountService.GetDiscountById(d.DiscountId);
            if (discount != null)
                model.UsedDiscounts.Add(new OrderModel.UsedDiscountModel {
                    DiscountId = d.DiscountId,
                    DiscountName = discount.Name
                });
        }

        //profit
        var productCost = order.OrderItems.Sum(orderItem => orderItem.OriginalProductCost * orderItem.Quantity);
        if (order.CurrencyRate > 0)
        {
            var profit = Convert.ToDouble(order.OrderTotal / order.CurrencyRate -
                                          order.OrderShippingExclTax / order.CurrencyRate -
                                          order.OrderTax / order.CurrencyRate - productCost);
            model.Profit = _priceFormatter.FormatPrice(profit, primaryStoreCurrency);
        }

        if (order.PrimaryCurrencyCode != order.CustomerCurrencyCode)
        {
            model.OrderTotal +=
                $" ({_priceFormatter.FormatPrice(order.OrderTotal / order.CurrencyRate, primaryStoreCurrency)})";
            model.OrderSubtotalInclTax +=
                $" ({_priceFormatter.FormatPrice(order.OrderSubtotalInclTax / order.CurrencyRate, primaryStoreCurrency)})";
            model.OrderSubtotalExclTax +=
                $" ({_priceFormatter.FormatPrice(order.OrderSubtotalExclTax / order.CurrencyRate, primaryStoreCurrency)})";

            //discount (applied to order subtotal)
            if (order.OrderSubTotalDiscountInclTax > 0)
                model.OrderSubTotalDiscountInclTax +=
                    $" ({_priceFormatter.FormatPrice(order.OrderSubTotalDiscountInclTax / order.CurrencyRate, primaryStoreCurrency)})";
            if (order.OrderSubTotalDiscountExclTax > 0)
                model.OrderSubTotalDiscountExclTax +=
                    $" ({_priceFormatter.FormatPrice(order.OrderSubTotalDiscountExclTax / order.CurrencyRate, primaryStoreCurrency)})";

            //shipping
            model.OrderShippingInclTax +=
                $" ({_priceFormatter.FormatPrice(order.OrderShippingInclTax / order.CurrencyRate, primaryStoreCurrency)})";
            model.OrderShippingExclTax +=
                $" ({_priceFormatter.FormatPrice(order.OrderShippingExclTax / order.CurrencyRate, primaryStoreCurrency)})";

            //payment method additional fee
            if (order.PaymentMethodAdditionalFeeInclTax > 0)
            {
                model.PaymentMethodAdditionalFeeInclTax +=
                    $" ({_priceFormatter.FormatPrice(order.PaymentMethodAdditionalFeeInclTax / order.CurrencyRate, primaryStoreCurrency)})";
                model.PaymentMethodAdditionalFeeExclTax +=
                    $" ({_priceFormatter.FormatPrice(order.PaymentMethodAdditionalFeeExclTax / order.CurrencyRate, primaryStoreCurrency)})";
            }

            model.Tax +=
                $" ({_priceFormatter.FormatPrice(order.OrderTax / order.CurrencyRate, primaryStoreCurrency)})";

            //refunded amount
            if (order.RefundedAmount > 0)
                model.RefundedAmount +=
                    $" ({_priceFormatter.FormatPrice(order.RefundedAmount / order.CurrencyRate, primaryStoreCurrency)})";
        }

        #endregion
        }

        #region Payment info

        //payment method info
        var pm = _paymentService.LoadPaymentMethodBySystemName(order.PaymentMethodSystemName);
        model.PaymentMethod = pm != null ? pm.FriendlyName : order.PaymentMethodSystemName;
        model.PaymentStatus = _enumTranslationService.GetTranslationEnum(order.PaymentStatusId);
        model.PaymentStatusEnum = order.PaymentStatusId;

        // Vendor's original service never populated PaymentTransactionId or PrimaryStoreCurrencyCode
        // either - same gate as the totals block above (final review I2).
        if (_scope.DefaultVendorId is null)
        {
            var pt = await _paymentTransactionService.GetOrderByGuid(order.OrderGuid);
            if (pt != null)
                model.PaymentTransactionId = pt.Id;

            model.PrimaryStoreCurrencyCode = order.PrimaryCurrencyCode;
        }

        #endregion

        #region Billing & shipping info

        //an order placed without a billing address shows none
        if (order.BillingAddress != null)
        {
            var billingAddress = await order.BillingAddress.ToModel(_countryService);
            billingAddress.FormattedCustomAddressAttributes =
                await _addressAttributeParser.FormatAttributes(_contextAccessor.WorkContext.WorkingLanguage,
                    order.BillingAddress.Attributes);
            billingAddress.NameEnabled = _addressSettings.NameEnabled;
            billingAddress.FirstNameEnabled = true;
            billingAddress.FirstNameRequired = true;
            billingAddress.LastNameEnabled = true;
            billingAddress.LastNameRequired = true;
            billingAddress.EmailEnabled = true;
            billingAddress.EmailRequired = true;
            billingAddress.CompanyEnabled = _addressSettings.CompanyEnabled;
            billingAddress.CompanyRequired = _addressSettings.CompanyRequired;
            billingAddress.VatNumberEnabled = _addressSettings.VatNumberEnabled;
            billingAddress.VatNumberRequired = _addressSettings.VatNumberRequired;
            billingAddress.CountryEnabled = _addressSettings.CountryEnabled;
            billingAddress.StateProvinceEnabled = _addressSettings.StateProvinceEnabled;
            billingAddress.CityEnabled = _addressSettings.CityEnabled;
            billingAddress.CityRequired = _addressSettings.CityRequired;
            billingAddress.StreetAddressEnabled = _addressSettings.StreetAddressEnabled;
            billingAddress.StreetAddressRequired = _addressSettings.StreetAddressRequired;
            billingAddress.StreetAddress2Enabled = _addressSettings.StreetAddress2Enabled;
            billingAddress.StreetAddress2Required = _addressSettings.StreetAddress2Required;
            billingAddress.ZipPostalCodeEnabled = _addressSettings.ZipPostalCodeEnabled;
            billingAddress.ZipPostalCodeRequired = _addressSettings.ZipPostalCodeRequired;
            billingAddress.PhoneEnabled = _addressSettings.PhoneEnabled;
            billingAddress.PhoneRequired = _addressSettings.PhoneRequired;
            billingAddress.FaxEnabled = _addressSettings.FaxEnabled;
            billingAddress.FaxRequired = _addressSettings.FaxRequired;
            billingAddress.NoteEnabled = _addressSettings.NoteEnabled;
            model.BillingAddress = billingAddress;
        }

        // Vendor's original service never populated ShippingStatus - same gate as the totals
        // block above (final review I2).
        if (_scope.DefaultVendorId is null)
            model.ShippingStatus = _enumTranslationService.GetTranslationEnum(order.ShippingStatusId);
        if (order.ShippingStatusId != ShippingStatus.ShippingNotRequired)
        {
            model.IsShippable = true;

            model.PickUpInStore = order.PickUpInStore;
            if (!order.PickUpInStore)
            {
                if (order.ShippingAddress != null)
                {
                    model.ShippingAddress = await order.ShippingAddress.ToModel(_countryService);
                    model.ShippingAddress.FormattedCustomAddressAttributes =
                        await _addressAttributeParser.FormatAttributes(_contextAccessor.WorkContext.WorkingLanguage,
                            order.ShippingAddress.Attributes);
                    model.ShippingAddress.NameEnabled = _addressSettings.NameEnabled;
                    model.ShippingAddress.FirstNameEnabled = true;
                    model.ShippingAddress.FirstNameRequired = true;
                    model.ShippingAddress.LastNameEnabled = true;
                    model.ShippingAddress.LastNameRequired = true;
                    model.ShippingAddress.EmailEnabled = true;
                    model.ShippingAddress.EmailRequired = true;
                    model.ShippingAddress.CompanyEnabled = _addressSettings.CompanyEnabled;
                    model.ShippingAddress.CompanyRequired = _addressSettings.CompanyRequired;
                    model.ShippingAddress.VatNumberEnabled = _addressSettings.VatNumberEnabled;
                    model.ShippingAddress.VatNumberRequired = _addressSettings.VatNumberRequired;
                    model.ShippingAddress.CountryEnabled = _addressSettings.CountryEnabled;
                    model.ShippingAddress.StateProvinceEnabled = _addressSettings.StateProvinceEnabled;
                    model.ShippingAddress.CityEnabled = _addressSettings.CityEnabled;
                    model.ShippingAddress.CityRequired = _addressSettings.CityRequired;
                    model.ShippingAddress.StreetAddressEnabled = _addressSettings.StreetAddressEnabled;
                    model.ShippingAddress.StreetAddressRequired = _addressSettings.StreetAddressRequired;
                    model.ShippingAddress.StreetAddress2Enabled = _addressSettings.StreetAddress2Enabled;
                    model.ShippingAddress.StreetAddress2Required = _addressSettings.StreetAddress2Required;
                    model.ShippingAddress.ZipPostalCodeEnabled = _addressSettings.ZipPostalCodeEnabled;
                    model.ShippingAddress.ZipPostalCodeRequired = _addressSettings.ZipPostalCodeRequired;
                    model.ShippingAddress.PhoneEnabled = _addressSettings.PhoneEnabled;
                    model.ShippingAddress.PhoneRequired = _addressSettings.PhoneRequired;
                    model.ShippingAddress.FaxEnabled = _addressSettings.FaxEnabled;
                    model.ShippingAddress.FaxRequired = _addressSettings.FaxRequired;
                    model.ShippingAddress.NoteEnabled = _addressSettings.NoteEnabled;

                    model.ShippingAddressGoogleMapsUrl =
                        $"https://maps.google.com/maps?f=q&hl=en&ie=UTF8&oe=UTF8&geocode=&q={WebUtility.UrlEncode(order.ShippingAddress.Address1 + " " + order.ShippingAddress.ZipPostalCode + " " + order.ShippingAddress.City + " " + (!string.IsNullOrEmpty(order.ShippingAddress.CountryId) ? (await _countryService.GetCountryById(order.ShippingAddress.CountryId))?.Name : ""))}";
                }
            }
            else
            {
                if (order.PickupPoint is { Address: not null })
                {
                    model.PickupAddress = await order.PickupPoint.Address.ToModel(_countryService);
                    var country = await _countryService.GetCountryById(order.PickupPoint.Address.CountryId);
                    if (country != null)
                        model.PickupAddress.CountryName = country.Name;
                }
            }

            model.ShippingMethod = order.ShippingMethod;
            model.ShippingAdditionDescription = order.ShippingOptionAttributeDescription;
            model.CanAddNewShipments = false;

            foreach (var orderItem in order.OrderItems)
            {
                //we can ship only shippable products
                if (!orderItem.IsShipEnabled)
                    continue;

                if (orderItem.OpenQty <= 0)
                    continue;

                model.CanAddNewShipments = true;
            }

            //nothing ships before the approver decides
            if (order.OrderStatusId == (int)OrderStatusSystem.AwaitingApproval)
                model.CanAddNewShipments = false;
        }

        #endregion

        #region Products

        model.CheckoutAttributeInfo = order.CheckoutAttributeDescription;
        var hasDownloadableItems = false;
        var products = _scope.FilterOrderItems(order.OrderItems).ToList();
        //the units the shipments shipped, with their warranty
        var shipments = products.Any(x => x.ShipQty > 0)
            ? await _shipmentService.GetShipmentsByOrder(order.Id)
            : [];
        foreach (var orderItem in products)
        {
            var product = await _productService.GetProductByIdIncludeArch(orderItem.ProductId);

            if (product == null) continue;

            if (product.IsDownload)
                hasDownloadableItems = true;

            var orderItemModel = new OrderModel.OrderItemModel {
                UnitsInfo = UnitsInfo(ShippedUnits.Of(shipments, orderItem.Id)),
                Id = orderItem.Id,
                ProductId = orderItem.ProductId,
                ProductName = product.Name,
                Sku = orderItem.Sku,
                Quantity = orderItem.Quantity,
                OpenQty = orderItem.OpenQty,
                CancelQty = orderItem.CancelQty,
                ReturnQty = orderItem.ReturnQty,
                ShipQty = orderItem.ShipQty,
                IsShipEnabled = orderItem.IsShipEnabled,
                Status = orderItem.Status,
                IsGiftVoucher = product.IsGiftVoucher,
                IsDownload = product.IsDownload,
                DownloadCount = orderItem.DownloadCount,
                DownloadActivationType = product.DownloadActivationTypeId,
                IsDownloadActivated = orderItem.IsDownloadActivated
            };
            //picture
            var orderItemPicture = await GetProductPicture(product, orderItem.Attributes);
            orderItemModel.PictureThumbnailUrl = await _pictureService.GetPictureUrl(orderItemPicture, 75);

            //license file
            if (!string.IsNullOrEmpty(orderItem.LicenseDownloadId))
            {
                var licenseDownload = await _downloadService.GetDownloadById(orderItem.LicenseDownloadId);
                if (licenseDownload != null) orderItemModel.LicenseDownloadGuid = licenseDownload.DownloadGuid;
            }

            //vendor
            var vendor = await _vendorService.GetVendorById(orderItem.VendorId);
            orderItemModel.VendorName = vendor != null ? vendor.Name : "";

            //unit price
            orderItemModel.UnitPriceInclTaxValue = orderItem.UnitPriceInclTax;
            orderItemModel.UnitPriceExclTaxValue = orderItem.UnitPriceExclTax;
            orderItemModel.UnitPriceInclTax =
                _priceFormatter.FormatPrice(orderItem.UnitPriceInclTax, orderCurrency);
            orderItemModel.UnitPriceExclTax =
                _priceFormatter.FormatPrice(orderItem.UnitPriceExclTax, orderCurrency);
            //discounts
            orderItemModel.DiscountInclTaxValue = orderItem.DiscountAmountInclTax;
            orderItemModel.DiscountExclTaxValue = orderItem.DiscountAmountExclTax;
            orderItemModel.DiscountInclTax =
                _priceFormatter.FormatPrice(orderItem.DiscountAmountInclTax, orderCurrency);
            orderItemModel.DiscountExclTax =
                _priceFormatter.FormatPrice(orderItem.DiscountAmountExclTax, orderCurrency);
            //subtotal
            orderItemModel.SubTotalInclTaxValue = orderItem.PriceInclTax;
            orderItemModel.SubTotalExclTaxValue = orderItem.PriceExclTax;
            orderItemModel.SubTotalInclTax = _priceFormatter.FormatPrice(orderItem.PriceInclTax, orderCurrency);
            orderItemModel.SubTotalExclTax = _priceFormatter.FormatPrice(orderItem.PriceExclTax, orderCurrency);

            if (order.PrimaryCurrencyCode != order.CustomerCurrencyCode)
            {
                orderItemModel.UnitPriceInclTax +=
                    $" ({_priceFormatter.FormatPrice(orderItem.UnitPriceInclTax / order.CurrencyRate, primaryStoreCurrency)})";
                orderItemModel.UnitPriceExclTax +=
                    $" ({_priceFormatter.FormatPrice(orderItem.UnitPriceExclTax / order.CurrencyRate, primaryStoreCurrency)})";
                orderItemModel.DiscountInclTax +=
                    $" ({_priceFormatter.FormatPrice(orderItem.DiscountAmountInclTax / order.CurrencyRate, primaryStoreCurrency)})";
                orderItemModel.DiscountExclTax +=
                    $" ({_priceFormatter.FormatPrice(orderItem.DiscountAmountExclTax / order.CurrencyRate, primaryStoreCurrency)})";
                orderItemModel.SubTotalInclTax +=
                    $" ({_priceFormatter.FormatPrice(orderItem.PriceInclTax / order.CurrencyRate, primaryStoreCurrency)})";
                orderItemModel.SubTotalExclTax +=
                    $" ({_priceFormatter.FormatPrice(orderItem.PriceExclTax / order.CurrencyRate, primaryStoreCurrency)})";
            }

            // commission
            orderItemModel.CommissionValue = orderItem.Commission;
            orderItemModel.Commission = _priceFormatter.FormatPrice(orderItem.Commission, orderCurrency);

            orderItemModel.AttributeInfo = orderItem.AttributeDescription;
            if (product.IsRecurring)
                orderItemModel.RecurringInfo = string.Format(
                    _translationService.GetResource("Admin.Orders.Products.RecurringPeriod"),
                    product.RecurringCycleLength,
                    _enumTranslationService.GetTranslationEnum(product.RecurringCyclePeriodId),
                    product.RecurringTotalCycles);

            //gift vouchers
            orderItemModel.PurchasedGiftVoucherIds =
                (await _giftVoucherService.GetGiftVouchersByPurchasedWithOrderItemId(orderItem.Id))
                .Select(gc => gc.Id).ToList();

            model.Items.Add(orderItemModel);
        }

        model.HasDownloadableProducts = hasDownloadableItems;

        #endregion
    }

    public virtual async Task<IList<Order>> PrepareOrders(OrderListModel model)
    {
        DateTime? startDateValue = model.StartDate == null
            ? null
            : _dateTimeService.ConvertToUtcTime(model.StartDate.Value, _dateTimeService.CurrentTimeZone);

        DateTime? endDateValue = model.EndDate == null
            ? null
            : _dateTimeService.ConvertToUtcTime(model.EndDate.Value, _dateTimeService.CurrentTimeZone).AddDays(1);

        int? orderStatus = model.OrderStatusId > 0 ? model.OrderStatusId : null;
        var paymentStatus = model.PaymentStatusId > 0 ? (PaymentStatus?)model.PaymentStatusId : null;
        var shippingStatus =
            model.ShippingStatusId > 0 ? (ShippingStatus?)model.ShippingStatusId : null;

        var filterByProductId = "";
        var product = await _productService.GetProductById(model.ProductId);
        if (product != null)
            filterByProductId = model.ProductId;

        var salesEmployeeId = _contextAccessor.WorkContext.CurrentCustomer.SeId;

        //load orders
        var orders = await _orderService.SearchOrders(model.StoreId,
            model.VendorId,
            productId: filterByProductId,
            salesEmployeeId: salesEmployeeId,
            warehouseId: model.WarehouseId,
            paymentMethodSystemName: model.PaymentMethodSystemName,
            createdFromUtc: startDateValue,
            createdToUtc: endDateValue,
            os: orderStatus,
            ps: paymentStatus,
            ss: shippingStatus,
            billingEmail: model.BillingEmail,
            billingLastName: model.BillingLastName,
            billingCountryId: model.BillingCountryId,
            orderGuid: model.OrderGuid,
            purchaseOrderNumber: model.PurchaseOrderNumber,
            overdueOnly: model.OverdueOnly);

        return orders;
    }

    /// <summary>
    ///     Save order's tag by id
    /// </summary>
    /// <param name="order">Order identifier</param>
    /// <param name="orderTags">Order's tag identifier</param>
    /// <returns>Order's tag</returns>
    public virtual async Task SaveOrderTags(Order order, string? orderTags)
    {
        ArgumentNullException.ThrowIfNull(order);

        //order's tags
        var existingOrderTags = new List<string>();
        foreach (var item in order.OrderTags)
        {
            var tag = await _orderTagService.GetOrderTagById(item);
            if (tag is { Name: not null })
                existingOrderTags.Add(tag.Name);
        }

        var newOrderTags = ParseOrderTagsToList(orderTags);

        // compare 
        var orderTagsToRemove = existingOrderTags.Except(newOrderTags);

        foreach (var orderTag in orderTagsToRemove)
        {
            var ot = await _orderTagService.GetOrderTagByName(orderTag);
            if (ot != null) await _orderTagService.DetachOrderTag(ot.Id, order.Id);
        }

        var allOrderTags = await _orderTagService.GetAllOrderTags();
        foreach (var newOrderTag in newOrderTags)
        {
            OrderTag orderTag;
            var orderTag2 = allOrderTags.FirstOrDefault(o => o.Name == newOrderTag);

            if (orderTag2 == null)
            {
                orderTag = new OrderTag { Name = newOrderTag, Count = 0 };
                await _orderTagService.InsertOrderTag(orderTag);
            }
            else
            {
                orderTag = orderTag2;
            }

            if (!order.OrderTagExists(orderTag)) await _orderTagService.AttachOrderTag(orderTag.Id, order.Id);
        }
    }

    private static IList<string> ParseOrderTagsToList(string? orderTags)
    {
        var result = new List<string>();
        if (!string.IsNullOrWhiteSpace(orderTags))
        {
            var values = orderTags.Split([','], StringSplitOptions.RemoveEmptyEntries);
            foreach (var val1 in values)
                if (!string.IsNullOrEmpty(val1.Trim()))
                    result.Add(val1.Trim());
        }

        return result;
    }

    private async Task<Picture?> GetProductPicture(Product product, IList<CustomAttribute> attributes)
    {
        ArgumentNullException.ThrowIfNull(product);

        Picture? picture = null;

        if (attributes != null && attributes.Any())
        {
            var comb = product.FindProductAttributeCombination(attributes);
            if (comb != null)
                if (!string.IsNullOrEmpty(comb.PictureId))
                {
                    var combPicture = await _pictureService.GetPictureById(comb.PictureId);
                    if (combPicture != null) picture = combPicture;
                }

            if (picture == null)
            {
                var attributeValues = product.ParseProductAttributeValues(attributes);
                foreach (var attributeValue in attributeValues)
                {
                    var attributePicture = await _pictureService.GetPictureById(attributeValue.PictureId);
                    if (attributePicture != null)
                    {
                        picture = attributePicture;
                        break;
                    }
                }
            }
        }
        if (picture == null)
        {
            var pp = product.ProductPictures.OrderByDescending(p => p.IsDefault)
                .ThenBy(p => p.DisplayOrder)
                .FirstOrDefault();
            if (pp != null)
                picture = await _pictureService.GetPictureById(pp.PictureId);
        }
        return picture;
    }

    /// <summary>
    ///     A line a shipment: its number, the serial numbers or batches it shipped, and the warranty of its units
    /// </summary>
    private string UnitsInfo(IList<ShippedUnit> units)
    {
        return string.Join(" | ", units.Select(unit =>
        {
            var shipped = string.Join(", ",
                unit.SerialNumbers.Concat(unit.Batches.Select(x => $"{x.Number} × {x.Quantity}")));
            var info = $"#{unit.ShipmentNumber} {_dateTimeService.ConvertToUserTime(unit.ShippedOnUtc, DateTimeKind.Utc):d}: {shipped}";
            if (!unit.WarrantyUntilUtc.HasValue)
                return info;

            var status = _translationService.GetResource(unit.InWarranty(DateTime.UtcNow)
                ? "Admin.Inventory.Units.InWarranty"
                : "Admin.Inventory.Units.WarrantyEnded");
            return $"{info}; {_translationService.GetResource("Admin.Inventory.Units.WarrantyUntil")} " +
                   $"{_dateTimeService.ConvertToUserTime(unit.WarrantyUntilUtc.Value, DateTimeKind.Utc):d} ({status})";
        }));
    }
}
