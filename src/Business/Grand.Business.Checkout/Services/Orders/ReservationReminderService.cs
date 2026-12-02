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
    ICustomerService customerService,
    IOrderService orderService,
    IOrderMessageProviderService orderMessageProviderService,
    ILogger<ReservationReminderService> logger) : IReservationReminderService
{
    public async Task SendReservationReminders(DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var hoursBefore = new Dictionary<string, int>();
        foreach (var store in await storeService.GetAllStores())
            hoursBefore[store.Id] =
                (await settingService.LoadSetting<ShoppingCartSettings>(store.Id)).ReservationReminderHoursBefore;
        var longest = hoursBefore.Values.DefaultIfEmpty().Max();
        if (longest <= 0)
            return;

        //the booked slots beginning within the longest window of all stores, not handled yet; a slot carries no store,
        //so each store's own window is applied to the order. Only the slots of the next hours are read
        var until = utcNow.AddHours(longest);
        var slots = await productReservationRepository.ToListAsync(productReservationRepository.Table
            .Where(x => x.OrderId != null && x.OrderId != "" && x.ReminderSentOnUtc == null &&
                        x.Date >= utcNow && x.Date <= until), cancellationToken);

        //one reminder per order item: a day range books a slot per day
        foreach (var booking in slots.GroupBy(x => (x.OrderId, x.OrderItemId, x.ProductId)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Remind(booking.MinBy(x => x.Date.ToUniversalTime())!, hoursBefore, utcNow);
        }
    }

    private async Task Remind(ProductReservation first, IReadOnlyDictionary<string, int> hoursBefore,
        DateTime utcNow)
    {
        try
        {
            var order = await orderRepository.GetByIdAsync(first.OrderId);
            if (order == null || order.Deleted || order.OrderStatusId == (int)OrderStatusSystem.Cancelled)
            {
                await MarkHandled(first, utcNow);
                return;
            }

            //slots booked before the order item was kept on them belong to the order's item of their product
            var orderItem = order.OrderItems.FirstOrDefault(x => x.Id == first.OrderItemId) ??
                            order.OrderItems.FirstOrDefault(x => x.ProductId == first.ProductId);
            //a stored date is read back in UTC (MongoDB) or local time (LiteDB)
            var start = (orderItem?.RentalStartDateUtc ?? first.Date).ToUniversalTime();
            //the store's reminders are off, or the reservation is not within its window yet
            var hours = hoursBefore.GetValueOrDefault(order.StoreId ?? "");
            if (hours <= 0 || start > utcNow.AddHours(hours))
                return;

            var product = orderItem == null ? null : await productService.GetProductById(first.ProductId);
            //not reminded, and not looked at again: begun already (a later day of a range is in the window), booked
            //when its reminder was due already (the order e-mail has just told the customer), or gone
            if (product == null || start < utcNow || order.CreatedOnUtc.ToUniversalTime() > start.AddHours(-hours))
            {
                await MarkHandled(first, utcNow);
                return;
            }

            var customer = await customerService.GetCustomerById(order.CustomerId);
            var queued = await orderMessageProviderService.SendReservationReminderCustomerMessage(order, orderItem!,
                product, first, customer, order.CustomerLanguageId);

            //marked also when an inactive template, or one not meant for this store, queued nothing: switching it on
            //later does not mail every reservation booked meanwhile
            await MarkHandled(first, utcNow);

            if (queued > 0)
                await orderService.InsertOrderNote(new OrderNote {
                    Note = "Reservation reminder e-mail sent",
                    DisplayToCustomer = false,
                    OrderId = order.Id
                });
        }
        catch (Exception ex)
        {
            //not marked when the e-mail could not be queued: the next run tries again
            logger.LogError(ex, "Reservation reminder for order {OrderId} failed", first.OrderId);
        }
    }

    //all the slots of the order item, also the later days of a range not in the window yet: they are not reminded again
    private Task MarkHandled(ProductReservation first, DateTime utcNow)
    {
        return productReservationRepository.UpdateManyAsync(
            x => x.OrderId == first.OrderId && x.OrderItemId == first.OrderItemId && x.ProductId == first.ProductId,
            UpdateBuilder<ProductReservation>.Create().Set(x => x.ReminderSentOnUtc, utcNow));
    }
}
