using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.System.Reports;
using Grand.Business.Core.Utilities.System;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using System.Globalization;

namespace Grand.Business.Checkout.Services.Orders;

/// <summary>
///     Order report service
/// </summary>
public class OrderReportService : IOrderReportService
{
    #region Ctor

    /// <summary>
    ///     Ctor
    /// </summary>
    /// <param name="orderRepository">Order repository</param>
    /// <param name="productAlsoPurchasedRepository">Product also purchased repository</param>
    /// <param name="productRepository">Product repository</param>
    /// <param name="merchandiseReturnRepository">Merchandise return repository</param>
    /// <param name="dateTimeService">Datetime helper</param>
    public OrderReportService(IRepository<Order> orderRepository,
        IRepository<ProductAlsoPurchased> productAlsoPurchasedRepository,
        IRepository<Product> productRepository,
        IRepository<MerchandiseReturn> merchandiseReturnRepository,
        IDateTimeService dateTimeService)
    {
        _orderRepository = orderRepository;
        _productAlsoPurchasedRepository = productAlsoPurchasedRepository;
        _productRepository = productRepository;
        _merchandiseReturnRepository = merchandiseReturnRepository;
        _dateTimeService = dateTimeService;
    }

    #endregion

    #region Fields

    private readonly IRepository<Order> _orderRepository;
    private readonly IRepository<ProductAlsoPurchased> _productAlsoPurchasedRepository;
    private readonly IRepository<Product> _productRepository;
    private readonly IRepository<MerchandiseReturn> _merchandiseReturnRepository;
    private readonly IDateTimeService _dateTimeService;

    #endregion

    #region Methods

    /// <summary>
    ///     Get "order by country" report
    /// </summary>
    /// <param name="storeId">Store identifier</param>
    /// <param name="vendorId">Vendor identifier</param>
    /// <param name="os">Order status</param>
    /// <param name="ps">Payment status</param>
    /// <param name="ss">Shipping status</param>
    /// <param name="startTimeUtc">Start date</param>
    /// <param name="endTimeUtc">End date</param>
    /// <returns>Result</returns>
    public virtual async Task<IList<OrderByCountryReportLine>> GetCountryReport(string? storeId = "", string vendorId = "",
        int? os = null, PaymentStatus? ps = null, ShippingStatus? ss = null, DateTime? startTimeUtc = null, DateTime? endTimeUtc = null)
    {
        var query = from p in _orderRepository.Table
            select p;

        query = query.Where(o => !o.Deleted);
        if (!string.IsNullOrEmpty(storeId))
            query = query.Where(o => o.StoreId == storeId);
        if (os.HasValue)
            query = query.Where(o => o.OrderStatusId == os.Value);
        if (ps.HasValue)
            query = query.Where(o => o.PaymentStatusId == ps.Value);
        if (ss.HasValue)
            query = query.Where(o => o.ShippingStatusId == ss.Value);
        if (startTimeUtc.HasValue)
            query = query.Where(o => startTimeUtc.Value <= o.CreatedOnUtc);
        if (endTimeUtc.HasValue)
            query = query.Where(o => endTimeUtc.Value >= o.CreatedOnUtc);

        if (!string.IsNullOrEmpty(vendorId))
            query = query
                .Where(o => o.OrderItems
                    .Any(orderItem => orderItem.VendorId == vendorId));

        if (string.IsNullOrEmpty(vendorId))
        {
            var report = (from oq in query
                    group oq by oq.BillingAddress != null ? oq.BillingAddress.CountryId : null
                    into result
                    select new {
                        CountryId = result.Key,
                        TotalOrders = result.Count(),
                        SumOrders = result.Sum(o => o.CurrencyRate > 0 ? o.OrderTotal / o.CurrencyRate : 0)
                    }
                )
                .OrderByDescending(x => x.SumOrders)
                .Select(r => new OrderByCountryReportLine {
                    CountryId = r.CountryId,
                    TotalOrders = r.TotalOrders,
                    SumOrders = r.SumOrders
                });

            return await _orderRepository.ToListAsync(report);
        }

        var vendorQuery = from p in query
            from item in p.OrderItems
            select new {
                item.VendorId, OrderId = p.Id,
                CountryId = p.BillingAddress != null ? p.BillingAddress.CountryId : null,
                item.PriceInclTax,
                p.CurrencyRate
            };

        vendorQuery = vendorQuery.Where(x => x.VendorId == vendorId);

        //one row per order first, so an order with several vendor items is counted once
        var vendorOrders = from oq in vendorQuery
            group oq by new { oq.OrderId, oq.CountryId }
            into result
            select new {
                result.Key.CountryId,
                Amount = result.Sum(y => y.CurrencyRate > 0 ? y.PriceInclTax / y.CurrencyRate : 0)
            };

        var vendorReport = (from vo in vendorOrders
                group vo by vo.CountryId
                into result
                select new {
                    CountryId = result.Key,
                    TotalOrders = result.Count(),
                    SumOrders = result.Sum(y => y.Amount)
                }
            )
            .OrderByDescending(x => x.SumOrders)
            .Select(r => new OrderByCountryReportLine {
                CountryId = r.CountryId,
                TotalOrders = r.TotalOrders,
                SumOrders = r.SumOrders
            });
        return await _orderRepository.ToListAsync(vendorReport);
    }


    /// <summary>
    ///     Get "order by time" report
    /// </summary>
    /// <param name="storeId">Store identifier; "" to load all records</param>
    /// <param name="startTimeUtc">Start date</param>
    /// <param name="endTimeUtc">End date</param>
    /// <returns>Result</returns>
    public virtual async Task<IList<OrderByTimeReportLine>> GetOrderByTimeReport(string? storeId,
        DateTime? startTimeUtc = null,
        DateTime? endTimeUtc = null)
    {
        var report = new List<OrderByTimeReportLine>();
        var startTime = startTimeUtc ?? DateTime.MinValue;
        var endDate = endTimeUtc ?? DateTime.UtcNow;

        var endTime = endDate.Date.AddDays(1);

        var builderquery = from p in _orderRepository.Table
            select p;

        builderquery = builderquery.Where(o => !o.Deleted);
        builderquery = builderquery.Where(o => o.CreatedOnUtc >= startTime && o.CreatedOnUtc < endTime);

        if (!string.IsNullOrEmpty(storeId))
            builderquery = builderquery.Where(o => o.StoreId == storeId);

        var daydiff = (endDate - startTime).TotalDays;
        if (daydiff > 31)
        {
            var query = await _orderRepository.ToListAsync(builderquery.GroupBy(x =>
                    new { x.CreatedOnUtc.Year, x.CreatedOnUtc.Month })
                .Select(g => new OrderStats {
                    Year = g.Key.Year,
                    Month = g.Key.Month,
                    Count = g.Count(),
                    Amount = g.Sum(x => x.CurrencyRate > 0 ? x.OrderTotal / x.CurrencyRate : 0)
                }));

            foreach (var item in query)
                report.Add(new OrderByTimeReportLine {
                    Time = item.Year.ToString().PadLeft(2, '0') + "-" + item.Month.ToString().PadLeft(2, '0'),
                    SumOrders = Math.Round(item.Amount, 2),
                    TotalOrders = item.Count
                });
        }
        else
        {
            var query = await _orderRepository.ToListAsync(builderquery.GroupBy(x =>
                    new { x.CreatedOnUtc.Year, x.CreatedOnUtc.Month, x.CreatedOnUtc.Day })
                .Select(g => new OrderStats {
                    Year = g.Key.Year,
                    Month = g.Key.Month,
                    Day = g.Key.Day,
                    Count = g.Count(),
                    Amount = g.Sum(x => x.CurrencyRate > 0 ? x.OrderTotal / x.CurrencyRate : 0)
                }));

            foreach (var item in query)
                report.Add(new OrderByTimeReportLine {
                    Time = item.Year.ToString().PadLeft(2, '0') + "-" + item.Month.ToString().PadLeft(2, '0') + "-" +
                           item.Day.ToString().PadLeft(2, '0'),
                    SumOrders = Math.Round(item.Amount, 2),
                    TotalOrders = item.Count
                });
        }

        return report.OrderBy(x => x.Time).ToList();
    }

    /// <summary>
    ///     Get order average report
    /// </summary>
    /// <param name="storeId">Store identifier</param>
    /// <param name="customerId">Customer identifier</param>
    /// <param name="vendorId">Vendor identifier</param>
    /// <param name="salesEmployeeId">Sales employee identifier</param>
    /// <param name="billingCountryId">Billing country identifier</param>
    /// <param name="orderId">Order identifier</param>
    /// <param name="paymentMethodSystemName">Payment method system name; null to load all records</param>
    /// <param name="os">Order status</param>
    /// <param name="ps">Payment status</param>
    /// <param name="ss">Shipping status</param>
    /// <param name="startTimeUtc">Start date</param>
    /// <param name="endTimeUtc">End date</param>
    /// <param name="billingEmail">Billing email. Leave empty to load all records.</param>
    /// <param name="billingLastName"></param>
    /// <param name="ignoreCancelledOrders">A value indicating whether to ignore cancelled orders</param>
    /// <param name="tagId">Tag ident.</param>
    /// <returns>Result</returns>
    public virtual async Task<OrderAverageReportLine> GetOrderAverageReportLine(string? storeId = "",
        string customerId = "",
        string vendorId = "", string salesEmployeeId = "", string billingCountryId = "",
        string orderId = "", string? paymentMethodSystemName = null,
        int? os = null, PaymentStatus? ps = null, ShippingStatus? ss = null,
        DateTime? startTimeUtc = null, DateTime? endTimeUtc = null,
        string? billingEmail = null, string billingLastName = "", bool ignoreCancelledOrders = false,
        string? tagId = null)
    {
        var builderquery = from p in _orderRepository.Table
            select p;

        builderquery = builderquery.Where(o => !o.Deleted);
        if (!string.IsNullOrEmpty(storeId))
            builderquery = builderquery.Where(o => o.StoreId == storeId);

        if (!string.IsNullOrEmpty(orderId))
            builderquery = builderquery.Where(o => o.Id == orderId);

        if (!string.IsNullOrEmpty(customerId))
            builderquery = builderquery.Where(o => o.CustomerId == customerId);

        if (!string.IsNullOrEmpty(vendorId))
            builderquery = builderquery
                .Where(o => o.OrderItems
                    .Any(orderItem => orderItem.VendorId == vendorId));
        if (!string.IsNullOrEmpty(salesEmployeeId))
            builderquery = builderquery.Where(o => o.SeId == salesEmployeeId);

        if (!string.IsNullOrEmpty(billingCountryId))
            builderquery = builderquery.Where(o =>
                o.BillingAddress != null && o.BillingAddress.CountryId == billingCountryId);

        if (ignoreCancelledOrders)
            builderquery = builderquery.Where(o => o.OrderStatusId != (int)OrderStatusSystem.Cancelled);
        if (!string.IsNullOrEmpty(paymentMethodSystemName))
            builderquery = builderquery.Where(o => o.PaymentMethodSystemName == paymentMethodSystemName);

        if (os.HasValue)
            builderquery = builderquery.Where(o => o.OrderStatusId == os.Value);

        if (ps.HasValue)
            builderquery = builderquery.Where(o => o.PaymentStatusId == ps.Value);

        if (ss.HasValue)
            builderquery = builderquery.Where(o => o.ShippingStatusId == ss.Value);

        if (startTimeUtc.HasValue)
            builderquery = builderquery.Where(o => startTimeUtc.Value <= o.CreatedOnUtc);

        if (endTimeUtc.HasValue)
            builderquery = builderquery.Where(o => endTimeUtc.Value >= o.CreatedOnUtc);

        if (!string.IsNullOrEmpty(billingEmail))
            builderquery = builderquery.Where(o =>
                o.BillingAddress != null && !string.IsNullOrEmpty(o.BillingAddress.Email) &&
                o.BillingAddress.Email.Contains(billingEmail));

        if (!string.IsNullOrEmpty(billingLastName))
            builderquery = builderquery.Where(o =>
                o.BillingAddress != null && !string.IsNullOrEmpty(o.BillingAddress.LastName) &&
                o.BillingAddress.LastName.Contains(billingLastName));

        //tag filtering 
        if (!string.IsNullOrEmpty(tagId))
            builderquery = builderquery.Where(o => o.OrderTags.Any(y => y == tagId));

        var query = builderquery
            .GroupBy(x => 1).Select(g => new OrderAverageReportLine {
                CountOrders = g.Count(),
                SumShippingExclTax = g.Sum(o => o.CurrencyRate > 0 ? o.OrderShippingExclTax / o.CurrencyRate : 0),
                SumTax = g.Sum(o => o.CurrencyRate > 0 ? o.OrderTax / o.CurrencyRate : 0),
                SumOrders = g.Sum(o => o.CurrencyRate > 0 ? o.OrderTotal / o.CurrencyRate : 0)
            });

        return await _orderRepository.FirstOrDefaultAsync(query) ?? new OrderAverageReportLine {
            CountOrders = 0,
            SumShippingExclTax = 0,
            SumTax = 0,
            SumOrders = 0
        };
    }

    /// <summary>
    ///     Get order average report
    /// </summary>
    /// <param name="storeId">Store identifier</param>
    /// <param name="os">Order status</param>
    /// <returns>Result</returns>
    public virtual async Task<OrderAverageReportLineSummary> OrderAverageReport(string? storeId, int os)
    {
        var item = new OrderAverageReportLineSummary {
            OrderStatus = os
        };

        var nowDt = _dateTimeService.ConvertToUserTime(DateTime.Now);
        var timeZone = _dateTimeService.CurrentTimeZone;

        //today
        var t1 = new DateTime(nowDt.Year, nowDt.Month, nowDt.Day);
        if (!timeZone.IsInvalidTime(t1))
        {
            DateTime? startTime1 = _dateTimeService.ConvertToUtcTime(t1, timeZone);
            var todayResult = await GetOrderAverageReportLine(storeId,
                os: os,
                startTimeUtc: startTime1);
            item.SumTodayOrders = todayResult.SumOrders;
            item.CountTodayOrders = todayResult.CountOrders;
        }

        //week
        var fdow = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        var today = new DateTime(nowDt.Year, nowDt.Month, nowDt.Day);
        var t2 = today.AddDays(-(today.DayOfWeek - fdow));
        if (!timeZone.IsInvalidTime(t2))
        {
            DateTime? startTime2 = _dateTimeService.ConvertToUtcTime(t2, timeZone);
            var weekResult = await GetOrderAverageReportLine(storeId,
                os: os,
                startTimeUtc: startTime2);
            item.SumThisWeekOrders = weekResult.SumOrders;
            item.CountThisWeekOrders = weekResult.CountOrders;
        }

        //month
        var t3 = new DateTime(nowDt.Year, nowDt.Month, 1);
        if (!timeZone.IsInvalidTime(t3))
        {
            DateTime? startTime3 = _dateTimeService.ConvertToUtcTime(t3, timeZone);
            var monthResult = await GetOrderAverageReportLine(storeId,
                os: os,
                startTimeUtc: startTime3);
            item.SumThisMonthOrders = monthResult.SumOrders;
            item.CountThisMonthOrders = monthResult.CountOrders;
        }

        //year
        var t4 = new DateTime(nowDt.Year, 1, 1);
        if (!timeZone.IsInvalidTime(t4))
        {
            DateTime? startTime4 = _dateTimeService.ConvertToUtcTime(t4, timeZone);
            var yearResult = await GetOrderAverageReportLine(storeId,
                os: os,
                startTimeUtc: startTime4);
            item.SumThisYearOrders = yearResult.SumOrders;
            item.CountThisYearOrders = yearResult.CountOrders;
        }

        //all time
        var allTimeResult = await GetOrderAverageReportLine(storeId, os: os);
        item.SumAllTimeOrders = allTimeResult.SumOrders;
        item.CountAllTimeOrders = allTimeResult.CountOrders;

        return item;
    }

    /// <summary>
    ///     Get best sellers report
    /// </summary>
    /// <param name="storeId">Store identifier</param>
    /// <param name="vendorId">Vendor identifier</param>
    /// <param name="createdFromUtc">Order created date from (UTC); null to load all records</param>
    /// <param name="createdToUtc">Order created date to (UTC); null to load all records</param>
    /// <param name="os">Order status; null to load all records</param>
    /// <param name="ps">Order payment status; null to load all records</param>
    /// <param name="ss">Shipping status; null to load all records</param>
    /// <param name="billingCountryId">Billing country identifier; "" to load all records</param>
    /// <param name="orderBy">1 - order by quantity, 2 - order by total amount</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <param name="showHidden">A value indicating whether to show hidden records</param>
    /// <returns>Result</returns>
    public virtual async Task<IPagedList<BestsellersReportLine>> BestSellersReport(
        string? storeId = "", string vendorId = "",
        DateTime? createdFromUtc = null, DateTime? createdToUtc = null,
        int? os = null, PaymentStatus? ps = null, ShippingStatus? ss = null,
        string billingCountryId = "",
        int orderBy = 1,
        int pageIndex = 0, int pageSize = int.MaxValue,
        bool showHidden = false)
    {
        var builderquery = from p in _orderRepository.Table
            select p;

        builderquery = builderquery.Where(o => !o.Deleted);

        if (!string.IsNullOrEmpty(storeId))
            builderquery = builderquery.Where(o => o.StoreId == storeId);

        if (!string.IsNullOrEmpty(vendorId))
            builderquery = builderquery
                .Where(o => o.OrderItems
                    .Any(orderItem => orderItem.VendorId == vendorId));
        if (!string.IsNullOrEmpty(billingCountryId))
            builderquery = builderquery.Where(o =>
                o.BillingAddress != null && o.BillingAddress.CountryId == billingCountryId);


        if (os.HasValue)
            builderquery = builderquery.Where(o => o.OrderStatusId == os.Value);
        if (ps.HasValue)
            builderquery = builderquery.Where(o => o.PaymentStatusId == ps.Value);
        if (ss.HasValue)
            builderquery = builderquery.Where(o => o.ShippingStatusId == ss.Value);
        if (createdFromUtc.HasValue)
            builderquery = builderquery.Where(o => createdFromUtc.Value <= o.CreatedOnUtc);
        if (createdToUtc.HasValue)
            builderquery = builderquery.Where(o => createdToUtc.Value >= o.CreatedOnUtc);

        var query = from p in builderquery
            from item in p.OrderItems
            select new {
                item.VendorId,
                item.ProductId,
                item.Quantity,
                item.PriceInclTax,
                p.CurrencyRate
            };

        if (!string.IsNullOrEmpty(vendorId)) query = query.Where(x => x.VendorId == vendorId);

        var queryItem = query.GroupBy(x => new { x.ProductId }).Select(x => new BestsellersReportLine {
            ProductId = x.Key.ProductId,
            TotalAmount = x.Sum(y => y.CurrencyRate > 0 ? y.PriceInclTax / y.CurrencyRate : 0),
            TotalQuantity = x.Sum(y => y.Quantity)
        });

        var queryItemOrdered = orderBy == 1
            ? queryItem.OrderByDescending(x => x.TotalQuantity).ThenBy(x => x.ProductId)
            : queryItem.OrderByDescending(x => x.TotalAmount).ThenBy(x => x.ProductId);

        return await _orderRepository.PagedAsync(queryItemOrdered, pageIndex, pageSize);
    }

    public virtual async Task<IPagedList<MerchandiseReturnReportLine>> MerchandiseReturnReport(
        MerchandiseReturnReportGrouping groupBy, DateTime createdFromUtc, DateTime createdToUtc, string storeId = "",
        string vendorId = "", int pageIndex = 0, int pageSize = int.MaxValue)
    {
        //a rejected or cancelled return gives nothing back
        var query = _merchandiseReturnRepository.Table.Where(x =>
            x.CreatedOnUtc >= createdFromUtc && x.CreatedOnUtc <= createdToUtc &&
            x.MerchandiseReturnStatusId != (int)MerchandiseReturnStatus.Rejected &&
            x.MerchandiseReturnStatusId != (int)MerchandiseReturnStatus.Cancelled);
        if (!string.IsNullOrEmpty(storeId))
            query = query.Where(x => x.StoreId == storeId);
        if (!string.IsNullOrEmpty(vendorId))
            query = query.Where(x => x.VendorId == vendorId);
        var returns = await _merchandiseReturnRepository.ToListAsync(query
            .Select(x => new { x.Id, x.OrderId, x.VendorId, x.MerchandiseReturnItems }));

        //each item returned, with the return it belongs to
        var returned = returns.SelectMany(x => x.MerchandiseReturnItems.Select(item =>
            (Return: x.Id, Item: item, Vendor: x.VendorId ?? "", x.OrderId))).ToList();
        IEnumerable<(string Key, string? Name, string Return, int Quantity)> keyed = groupBy switch {
            //a return item from before reasons were kept by identifier is counted by the text the customer chose
            MerchandiseReturnReportGrouping.Reason => returned.Select(x =>
                (string.IsNullOrEmpty(x.Item.ReasonId) ? x.Item.ReasonForReturn?.Trim() ?? "" : x.Item.ReasonId,
                    x.Item.ReasonForReturn?.Trim(), x.Return, x.Item.Quantity)),
            MerchandiseReturnReportGrouping.Vendor => returned.Select(x =>
                (x.Vendor, (string?)null, x.Return, x.Item.Quantity)),
            _ => await ByProduct(returned.Select(x => (x.OrderId, x.Item.OrderItemId, x.Return, x.Item.Quantity))
                .ToList())
        };

        var lines = keyed.GroupBy(x => x.Key)
            .Select(x => new MerchandiseReturnReportLine {
                Key = x.Key,
                Name = x.First().Name,
                ReturnCount = x.Select(y => y.Return).Distinct().Count(),
                Quantity = x.Sum(y => y.Quantity)
            })
            .OrderByDescending(x => x.Quantity).ThenBy(x => x.Key, StringComparer.Ordinal)
            .ToList();
        var page = new PagedList<MerchandiseReturnReportLine>(lines, pageIndex, pageSize);

        if (groupBy == MerchandiseReturnReportGrouping.Product && page.Count > 0)
        {
            var sold = await SoldQuantities(page.Select(x => x.Key).OfType<string>().ToList(), createdFromUtc,
                createdToUtc, storeId, vendorId);
            foreach (var line in page)
                line.SoldQuantity = line.Key != null ? sold.GetValueOrDefault(line.Key) : 0;
        }

        return page;
    }

    /// <summary>
    ///     The product of each item returned, read from the orders of the returns
    /// </summary>
    private async Task<IEnumerable<(string Key, string? Name, string Return, int Quantity)>> ByProduct(
        IList<(string OrderId, string OrderItemId, string Return, int Quantity)> returned)
    {
        var orderIds = returned.Select(x => x.OrderId).Distinct().ToList();
        var orders = await _orderRepository.ToListAsync(_orderRepository.Table
            .Where(x => orderIds.Contains(x.Id))
            .Select(x => new { x.OrderItems }));
        var products = orders.SelectMany(x => x.OrderItems).GroupBy(x => x.Id)
            .ToDictionary(x => x.Key, x => x.First().ProductId);
        var keyed = new List<(string Key, string? Name, string Return, int Quantity)>();
        foreach (var x in returned)
            if (products.TryGetValue(x.OrderItemId, out var productId))
                keyed.Add((productId ?? "", null, x.Return, x.Quantity));
        return keyed;
    }

    /// <summary>
    ///     The units of the products sold by the orders placed in the period, neither deleted nor cancelled
    /// </summary>
    private async Task<Dictionary<string, int>> SoldQuantities(IList<string> productIds, DateTime createdFromUtc,
        DateTime createdToUtc, string storeId, string vendorId)
    {
        var orders = _orderRepository.Table.Where(o =>
            !o.Deleted && o.OrderStatusId != (int)OrderStatusSystem.Cancelled &&
            o.CreatedOnUtc >= createdFromUtc && o.CreatedOnUtc <= createdToUtc);
        if (!string.IsNullOrEmpty(storeId))
            orders = orders.Where(o => o.StoreId == storeId);

        var items = from o in orders
            from item in o.OrderItems
            where productIds.Contains(item.ProductId)
            select new { item.ProductId, item.VendorId, item.Quantity };
        if (!string.IsNullOrEmpty(vendorId))
            items = items.Where(x => x.VendorId == vendorId);

        var sold = await _orderRepository.ToListAsync(items.GroupBy(x => x.ProductId)
            .Select(x => new { ProductId = x.Key, Quantity = x.Sum(y => y.Quantity) }));
        return sold.ToDictionary(x => x.ProductId, x => x.Quantity);
    }


    /// <summary>
    ///     Gets a report of orders in the last days
    /// </summary>
    /// <param name="days">Orders in the last days</param>
    /// <param name="storeId">Store ident</param>
    /// <param name="salesEmployeeId">Sales employee ident</param>
    /// <returns>ReportPeriodOrder</returns>
    public virtual async Task<ReportPeriodOrder> GetOrderPeriodReport(int days, string? storeId = "",
        string? salesEmployeeId = "")
    {
        var currentdate = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, DateTime.UtcNow.Day);
        var date = days != 0
            ? _dateTimeService.ConvertToUtcTime(currentdate, _dateTimeService.CurrentTimeZone).AddDays(-days)
            : _dateTimeService.ConvertToUtcTime(currentdate, _dateTimeService.CurrentTimeZone);

        var query = from o in _orderRepository.Table
            where !o.Deleted && o.CreatedOnUtc >= date
                             && (string.IsNullOrEmpty(storeId) || o.StoreId == storeId)
                             && (string.IsNullOrEmpty(salesEmployeeId) || o.SeId == salesEmployeeId)
            group o by 1
            into g
            select new ReportPeriodOrder { Amount = g.Sum(x => x.CurrencyRate > 0 ? x.OrderTotal / x.CurrencyRate : 0), Count = g.Count() };

        var report = await _orderRepository.FirstOrDefaultAsync(query) ?? new ReportPeriodOrder();
        report.Date = date;
        return report;
    }


    /// <summary>
    ///     Gets a list of products (identifiers) purchased by other customers who purchased a specified product
    /// </summary>
    /// <param name="storeId">Store identifier</param>
    /// <param name="productId">Product identifier</param>
    /// <param name="recordsToReturn">Records to return</param>
    /// <param name="showHidden">A value indicating whether to show hidden records</param>
    /// <returns>Products</returns>
    public virtual async Task<string[]> GetAlsoPurchasedProductsIds(string storeId, string productId,
        int recordsToReturn = 5, bool showHidden = false)
    {
        var product = from p in _productAlsoPurchasedRepository.Table
            where p.ProductId == productId
            group p by p.ProductId2
            into g
            select new {
                ProductId = g.Key,
                ProductsPurchased = g.Sum(x => x.Quantity)
            };
        product = product.OrderByDescending(x => x.ProductsPurchased);
        if (recordsToReturn > 0)
            product = product.Take(recordsToReturn);

        var report = await _productAlsoPurchasedRepository.ToListAsync(product.Select(x => x.ProductId));

        return report.ToArray();
    }

    /// <summary>
    ///     Gets a list of products that were never sold
    /// </summary>
    /// <param name="storeId">Store identifier</param>
    /// <param name="vendorId">Vendor identifier</param>
    /// <param name="createdFromUtc">Order created date from (UTC); null to load all records</param>
    /// <param name="createdToUtc">Order created date to (UTC); null to load all records</param>
    /// <param name="pageIndex">Page index</param>
    /// <param name="pageSize">Page size</param>
    /// <param name="showHidden">A value indicating whether to show hidden records</param>
    /// <returns>Products</returns>
    public virtual async Task<IPagedList<Product>> ProductsNeverSold(string? storeId = "", string vendorId = "",
        DateTime? createdFromUtc = null, DateTime? createdToUtc = null,
        int pageIndex = 0, int pageSize = int.MaxValue, bool showHidden = false)
    {
        createdFromUtc ??= DateTime.MinValue;
        createdToUtc ??= DateTime.MaxValue;

        var query = (from order in _orderRepository.Table
            where
                (string.IsNullOrEmpty(storeId) || order.StoreId == storeId) &&
                createdFromUtc.Value <= order.CreatedOnUtc &&
                createdToUtc.Value >= order.CreatedOnUtc &&
                !order.Deleted
            from orderItem in order.OrderItems
            select orderItem.ProductId).Distinct();
        var soldProductIds = await _orderRepository.ToListAsync(query);

        var qproducts = from p in _productRepository.Table
            orderby p.Name
            where !soldProductIds.Contains(p.Id) &&
                  //include only simple products
                  p.ProductTypeId == ProductType.SimpleProduct &&
                  (vendorId == "" || p.VendorId == vendorId) &&
                  (string.IsNullOrEmpty(storeId) || p.Stores.Contains(storeId) || p.LimitedToStores == false) &&
                  (showHidden || p.Published)
            select p;

        return await _productRepository.PagedAsync(qproducts, pageIndex, pageSize);
    }

    public class OrderStats
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public int Day { get; set; }
        public int Count { get; set; }
        public double Amount { get; set; }
    }

    #endregion
}