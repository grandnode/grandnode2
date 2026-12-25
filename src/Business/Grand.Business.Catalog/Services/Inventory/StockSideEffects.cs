using Grand.Business.Core.Commands.Catalog;
using Grand.Business.Core.Events.Catalog;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Data;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace Grand.Business.Catalog.Services.Inventory;

/// <summary>
///     The available stock of one bucket, or of a product or combination total, before and after a stock change
/// </summary>
/// <param name="CombinationId">the combination; empty for the product</param>
/// <param name="Attributes">the combination's attributes</param>
/// <param name="WarehouseId">the warehouse row; empty for a total or a product kept in one warehouse</param>
/// <param name="AvailableBefore">stock minus reserved before the change</param>
/// <param name="AvailableAfter">stock minus reserved after the change</param>
/// <param name="MovementType">what changed it</param>
public sealed record BucketChange(
    string CombinationId,
    IList<CustomAttribute> Attributes,
    string WarehouseId,
    int AvailableBefore,
    int AvailableAfter,
    InventoryMovementType MovementType);

/// <summary>
///     What follows a stock change: the low-stock activity, the e-mail to the store owner and the back-in-stock
///     notifications to subscribers. Which of them a movement triggers keeps what each source did before the journal:
///     a back-office or API edit notifies subscribers only, a shipment or an import triggers nothing.
///     The back-in-stock notifications are only queued while the product's stock lock is held, and sent by
///     <see cref="SendNotifications" /> once it is released.
/// </summary>
public class StockSideEffects(
    IRepository<Product> productRepository,
    IOutOfStockSubscriptionService outOfStockSubscriptionService,
    IMediator mediator,
    CatalogSettings catalogSettings,
    IResourceLock resourceLock,
    ILogger<StockSideEffects> logger)
{
    //they load every subscription of the product and mail each subscriber: sent under the lock, a restock of a
    //popular product would keep lock waiters, a checkout among them, past their wait
    private readonly ConcurrentQueue<(Product Product, IList<CustomAttribute>? Attributes, string WarehouseId)>
        _notifications = new();

    private static bool NotifiesSubscribers(InventoryMovementType movementType)
    {
        return movementType is InventoryMovementType.ManualEdit or InventoryMovementType.Api
            or InventoryMovementType.Receipt or InventoryMovementType.TransferIn
            or InventoryMovementType.ReturnReceipt or InventoryMovementType.Adjustment
            or InventoryMovementType.StockCount;
    }

    private static bool ReactsToLowStock(InventoryMovementType movementType)
    {
        return movementType is InventoryMovementType.Receipt or InventoryMovementType.TransferIn
            or InventoryMovementType.TransferOut or InventoryMovementType.ReturnReceipt
            or InventoryMovementType.Adjustment or InventoryMovementType.StockCount;
    }

    public async Task Run(Product product, IReadOnlyList<BucketChange> changes)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(changes);

        //the low-stock activity first: a product its minimum stock unpublished is published again by the restock,
        //and only then are its subscribers queued, as a notification is queued for a published product only
        foreach (var change in changes.Where(x => ReactsToLowStock(x.MovementType)))
            await LowStock(product, change);

        foreach (var change in changes.Where(x =>
                     NotifiesSubscribers(x.MovementType) && x.AvailableBefore <= 0 && x.AvailableAfter > 0))
            QueueNotification(product, change);
    }

    private void QueueNotification(Product product, BucketChange change)
    {
        if (product.BackorderModeId != BackorderMode.NoBackorders || !product.AllowOutOfStockSubscriptions ||
            !product.Published)
            return;

        if (string.IsNullOrEmpty(change.CombinationId))
        {
            if (product.ManageInventoryMethodId == ManageInventoryMethod.ManageStock)
                _notifications.Enqueue((product, null, change.WarehouseId));
        }
        else
        {
            _notifications.Enqueue((product, change.Attributes, change.WarehouseId));
        }
    }

    /// <summary>
    ///     The resource lock key of sending a product's back-in-stock notifications
    /// </summary>
    public static string NotificationLockKey(string productId)
    {
        return $"BackInStock:{productId}";
    }

    /// <summary>
    ///     Sends the back-in-stock notifications queued by the stock changes run so far, each once; called after the
    ///     product's stock lock is released. A notification that fails is logged, and the others are still sent: the
    ///     stock they follow is booked already
    /// </summary>
    public async Task SendNotifications()
    {
        while (_notifications.TryDequeue(out var notification))
        {
            try
            {
                //two restocks of one product sending together would both mail the subscriptions neither has
                //deleted yet: one product sends one at a time, and a send that cannot get the key in time is
                //logged and dropped, as the one holding it is mailing those subscribers
                await using (await resourceLock.Acquire([NotificationLockKey(notification.Product.Id)]))
                {
                    if (notification.Attributes == null)
                        await outOfStockSubscriptionService.SendNotificationsToSubscribers(notification.Product,
                            notification.WarehouseId);
                    else
                        await outOfStockSubscriptionService.SendNotificationsToSubscribers(notification.Product,
                            notification.Attributes, notification.WarehouseId);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "The back-in-stock notifications of product {ProductId} were not sent",
                    notification.Product.Id);
            }
        }
    }

    private async Task LowStock(Product product, BucketChange change)
    {
        if (!string.IsNullOrEmpty(change.WarehouseId))
            return;

        if (!string.IsNullOrEmpty(change.CombinationId))
        {
            var combination = product.ProductAttributeCombinations.FirstOrDefault(x => x.Id == change.CombinationId);
            if (combination != null && change.AvailableAfter < change.AvailableBefore &&
                change.AvailableAfter < combination.NotifyAdminForQuantityBelow)
                await QuantityBelow(product, combination);
            return;
        }

        if (product.ManageInventoryMethodId != ManageInventoryMethod.ManageStock)
            return;

        if (change.AvailableAfter < change.AvailableBefore)
        {
            if (product.MinStockQuantity >= change.AvailableAfter)
                await LowStockReached(product);
            if (change.AvailableAfter < product.NotifyAdminForQuantityBelow)
                await QuantityBelow(product);
        }
        else if (catalogSettings.PublishBackProductWhenCancellingOrders &&
                 product.MinStockQuantity >= change.AvailableBefore &&
                 product.MinStockQuantity < change.AvailableAfter)
        {
            await LowStockLifted(product, change.AvailableBefore);
        }
    }

    /// <summary>
    ///     The product reached its minimum stock: its low-stock activity disables the buy button or unpublishes it
    /// </summary>
    public async Task LowStockReached(Product product)
    {
        switch (product.LowStockActivityId)
        {
            case LowStockActivity.DisableBuyButton:
                product.DisableBuyButton = true;
                product.LowStock = true;

                await productRepository.UpdateOneAsync(x => x.Id == product.Id,
                    UpdateBuilder<Product>.Create()
                        .Set(x => x.DisableBuyButton, product.DisableBuyButton)
                        .Set(x => x.LowStock, product.LowStock));

                await mediator.Publish(new ProductChangedEvent(product.Id));

                //event notification
                await mediator.EntityUpdated(product);

                break;
            case LowStockActivity.Unpublish:
                product.Published = false;
                product.LowStock = true;

                await productRepository.UpdateOneAsync(x => x.Id == product.Id,
                    UpdateBuilder<Product>.Create()
                        .Set(x => x.Published, product.Published)
                        .Set(x => x.LowStock, product.LowStock));

                await mediator.Publish(new ProductChangedEvent(product.Id, listsChanged: true));

                //event
                await mediator.Publish(new ProductUnPublishEvent(product));

                //event notification
                await mediator.EntityUpdated(product);

                break;
        }
    }

    /// <summary>
    ///     The product is above its minimum stock again: its low-stock activity is undone
    /// </summary>
    /// <param name="product">Product</param>
    /// <param name="prevStockQuantity">the stock that had reached the minimum</param>
    public async Task LowStockLifted(Product product, int prevStockQuantity)
    {
        switch (product.LowStockActivityId)
        {
            case LowStockActivity.DisableBuyButton:
                product.DisableBuyButton = false;
                product.LowStock = product.MinStockQuantity <= prevStockQuantity;

                await productRepository.UpdateOneAsync(x => x.Id == product.Id,
                    UpdateBuilder<Product>.Create()
                        .Set(x => x.DisableBuyButton, product.DisableBuyButton)
                        .Set(x => x.LowStock, product.LowStock));

                await mediator.Publish(new ProductChangedEvent(product.Id));

                //event notification
                await mediator.EntityUpdated(product);

                break;
            case LowStockActivity.Unpublish:
                product.Published = true;
                product.LowStock = product.MinStockQuantity < prevStockQuantity;

                await productRepository.UpdateOneAsync(x => x.Id == product.Id,
                    UpdateBuilder<Product>.Create()
                        .Set(x => x.Published, product.Published)
                        .Set(x => x.LowStock, product.LowStock));

                await mediator.Publish(new ProductChangedEvent(product.Id, listsChanged: true));

                //event
                await mediator.Publish(new ProductPublishEvent(product));

                //event notification
                await mediator.EntityUpdated(product);

                break;
        }
    }

    /// <summary>
    ///     Tells the store owner the stock of the product, or of its combination, fell below the quantity to notify at
    /// </summary>
    public Task QuantityBelow(Product product, ProductAttributeCombination? combination = null)
    {
        return mediator.Send(new SendQuantityBelowStoreOwnerCommand {
            Product = product,
            ProductAttributeCombination = combination
        });
    }
}
