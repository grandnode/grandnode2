using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Data;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Checkout.Services.Orders;

/// <summary>
///     Reservation reminder service
/// </summary>
public class ReservationReminderService(
    IRepository<ProductReservation> productReservationRepository,
    IRepository<Order> orderRepository,
    IStoreService storeService,
    ISettingService settingService,
    IProductService productService,
    IProductReservationService productReservationService,
    ICustomerService customerService,
    IOrderService orderService,
    IOrderMessageProviderService orderMessageProviderService,
    ILogger<ReservationReminderService> logger) : IReservationReminderService
{
    public async Task SendReservationReminders(DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var hoursBefore = new Dictionary<string, int>();
        foreach (var store in await storeService.GetAllStores())
            hoursBefore[store.Id] = Math.Clamp(
                (await settingService.LoadSetting<ShoppingCartSettings>(store.Id)).ReservationReminderHoursBefore, 0,
                ShoppingCartSettings.MaxReservationReminderHoursBefore);
        var longest = hoursBefore.Values.DefaultIfEmpty().Max();
        if (longest <= 0)
            return;

        //the booked slots beginning within the longest window of all stores, not handled yet; a slot carries no store,
        //so each store's own window is applied to the order. Only the slots of the next hours are read
        var until = utcNow.AddHours(longest);
        var query = productReservationRepository.Table.Where(x =>
            x.OrderId != null && x.OrderId != "" && x.ReminderSentOnUtc == null && x.Date >= utcNow && x.Date <= until);
        var slots = await productReservationRepository.ToListAsync(query, cancellationToken);

        //one reminder per order item: a day range books a slot per day
        foreach (var booking in slots.GroupBy(x => (x.OrderId, x.OrderItemId, x.ProductId)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Remind(booking.ToList(), hoursBefore, utcNow);
        }
    }

    private async Task Remind(IList<ProductReservation> slots, IReadOnlyDictionary<string, int> hoursBefore,
        DateTime utcNow)
    {
        var first = slots[0];
        try
        {
            var order = await orderRepository.GetByIdAsync(first.OrderId);
            //not saved yet: a checkout books the slots before it saves the order
            if (order == null)
                return;
            if (order.Deleted || order.OrderStatusId == (int)OrderStatusSystem.Cancelled)
            {
                await MarkHandled(slots, utcNow);
                return;
            }

            //not approved yet: reminded once approved, if still before its reminder is due
            if (order.OrderStatusId == (int)OrderStatusSystem.AwaitingApproval)
                return;

            var product = await productService.GetProductById(first.ProductId);
            if (!string.IsNullOrEmpty(first.OrderItemId))
            {
                await Remind(order, order.OrderItems.FirstOrDefault(x => x.Id == first.OrderItemId), product, slots,
                    hoursBefore, utcNow);
                return;
            }

            foreach (var (orderItem, itemSlots) in await ByOrderItem(order, product, slots))
                await Remind(order, orderItem, product, itemSlots, hoursBefore, utcNow);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Reservation reminder for order {OrderId} failed", first.OrderId);
        }
    }

    private async Task Remind(Order order, OrderItem? orderItem, Product? product, IList<ProductReservation> slots,
        IReadOnlyDictionary<string, int> hoursBefore, DateTime utcNow)
    {
        var first = slots.MinBy(x => x.Date.ToUniversalTime())!;
        //a stored date is read back in UTC (MongoDB) or local time (LiteDB)
        var start = (orderItem?.RentalStartDateUtc ?? first.Date).ToUniversalTime();
        //the store's reminders are off, or the reservation is not within its window yet
        var hours = hoursBefore.GetValueOrDefault(order.StoreId ?? "");
        if (hours <= 0 || start > utcNow.AddHours(hours))
            return;

        //not reminded, and not looked at again: begun already (a later day of a range is in the window), booked
        //when its reminder was due already (the order e-mail has just told the customer), or gone
        if (orderItem == null || product == null || start < utcNow ||
            order.CreatedOnUtc.ToUniversalTime() > start.AddHours(-hours))
        {
            await MarkHandled(slots, utcNow);
            return;
        }

        //marked before the e-mail is queued: a mark failing after it would mail the customer again every run. Marked
        //also when an inactive template, or one not meant for this store, queued nothing: switching it on later does
        //not mail every reservation booked meanwhile
        await MarkHandled(slots, utcNow);
        int queued;
        try
        {
            var customer = await customerService.GetCustomerById(order.CustomerId);
            queued = await orderMessageProviderService.SendReservationReminderCustomerMessage(order, orderItem,
                product, first, customer, order.CustomerLanguageId);
        }
        catch
        {
            //not queued: the next run tries again
            await MarkHandled(slots, null);
            throw;
        }

        if (queued > 0)
            await orderService.InsertOrderNote(new OrderNote {
                Note = "Reservation reminder e-mail sent",
                DisplayToCustomer = false,
                OrderId = order.Id
            });
    }

    //slots booked before the order item was kept on them: each belongs to the order's item of its product that books
    //its date, to the first such item when none does
    private async Task<IEnumerable<(OrderItem? OrderItem, IList<ProductReservation> Slots)>> ByOrderItem(Order order,
        Product? product, IList<ProductReservation> slots)
    {
        var orderItems = order.OrderItems.Where(x => x.ProductId == slots[0].ProductId).ToList();
        if (orderItems.Count <= 1 || product == null)
            return [(orderItems.FirstOrDefault(), slots)];

        var timeZone = await productReservationService.GetTimeZone(product);
        return slots.GroupBy(slot => orderItems.FirstOrDefault(x => Books(x, slot, product, timeZone)) ?? orderItems[0])
            .Select(x => ((OrderItem?)x.Key, (IList<ProductReservation>)x.ToList()));
    }

    private static bool Books(OrderItem orderItem, ProductReservation slot, Product product, TimeZoneInfo timeZone)
    {
        if (!orderItem.RentalStartDateUtc.HasValue)
            return false;
        var end = orderItem.RentalEndDateUtc;
        return end.HasValue && end.Value != default
            ? new[] { slot }.InRentalPeriod(product, orderItem.RentalStartDateUtc.Value, end.Value, timeZone).Any()
            : orderItem.RentalStartDateUtc.Value.ToUniversalTime() == slot.Date.ToUniversalTime();
    }

    //all the slots of the order item, also the later days of a range not in the window yet: they are not reminded
    //again. Slots without their order item only by themselves: the later days have begun when they come up
    private Task MarkHandled(IList<ProductReservation> slots, DateTime? handledOnUtc)
    {
        var first = slots[0];
        var update = UpdateBuilder<ProductReservation>.Create().Set(x => x.ReminderSentOnUtc, handledOnUtc);
        if (!string.IsNullOrEmpty(first.OrderItemId))
            return productReservationRepository.UpdateManyAsync(
                x => x.OrderId == first.OrderId && x.OrderItemId == first.OrderItemId &&
                     x.ProductId == first.ProductId, update);

        var ids = slots.Select(x => x.Id).ToList();
        return productReservationRepository.UpdateManyAsync(x => ids.Contains(x.Id), update);
    }
}
