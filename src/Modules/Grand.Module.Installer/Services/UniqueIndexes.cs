using Grand.Data;
using Grand.Domain;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Discounts;
using Grand.Domain.Orders;
using Grand.Domain.Permissions;
using Grand.Domain.Shipping;
using Microsoft.Extensions.DependencyInjection;

#pragma warning disable CS0618 //API users stay supported until removed

namespace Grand.Module.Installer.Services;

/// <summary>
///     The unique indexes of a new installation, created on every provider. Order, shipment and return numbers are the
///     highest one plus one, read without a lock, and the other keys are looked up as one record: the index is what
///     rejects a duplicate saved by a concurrent request
/// </summary>
public static class UniqueIndexes
{
    public static async Task Create(IDatabaseContext dbContext, IServiceProvider serviceProvider)
    {
        //version
        await dbContext.CreateIndex(Repository<GrandNodeVersion>(serviceProvider),
            OrderBuilder<GrandNodeVersion>.Create().Ascending(x => x.DataBaseVersion), "DataBaseVersion", true);

        //customer
        await dbContext.CreateIndex(Repository<Customer>(serviceProvider),
            OrderBuilder<Customer>.Create().Ascending(x => x.CustomerGuid), "CustomerGuid_1", true);

        //customer personalize product
        await dbContext.CreateIndex(Repository<CustomerProduct>(serviceProvider),
            OrderBuilder<CustomerProduct>.Create().Ascending(x => x.CustomerId).Ascending(x => x.ProductId),
            "CustomerProduct_Unique", true);

        //customer product price
        await dbContext.CreateIndex(Repository<CustomerProductPrice>(serviceProvider),
            OrderBuilder<CustomerProductPrice>.Create().Ascending(x => x.CustomerId).Ascending(x => x.ProductId),
            "CustomerProduct", true);

        //user api
        await dbContext.CreateIndex(Repository<UserApi>(serviceProvider),
            OrderBuilder<UserApi>.Create().Ascending(x => x.Email), "Email", true);

        //discount coupon
        await dbContext.CreateIndex(Repository<DiscountCoupon>(serviceProvider),
            OrderBuilder<DiscountCoupon>.Create().Ascending(x => x.CouponCode), "CouponCode", true);

        //shipment
        await dbContext.CreateIndex(Repository<Shipment>(serviceProvider),
            OrderBuilder<Shipment>.Create().Ascending(x => x.ShipmentNumber), "ShipmentNumber", true);

        //order
        await dbContext.CreateIndex(Repository<Order>(serviceProvider),
            OrderBuilder<Order>.Create().Descending(x => x.OrderNumber), "OrderNumber", true);
        await dbContext.CreateIndex(Repository<OrderStatus>(serviceProvider),
            OrderBuilder<OrderStatus>.Create().Ascending(x => x.StatusId), "StatusId", true);

        //the recurring payment of an order, found by the order the customer placed; unique, so an order never has two
        await dbContext.CreateIndex(Repository<RecurringPayment>(serviceProvider),
            OrderBuilder<RecurringPayment>.Create().Ascending(x => x.InitialOrderId), "InitialOrderId", true);

        //permission
        await dbContext.CreateIndex(Repository<Permission>(serviceProvider),
            OrderBuilder<Permission>.Create().Ascending(x => x.SystemName), "SystemName", true);

        //one customer per external identity and store (the store is set only when customers are registered per
        //store) - makes linking an access token subject safe against concurrent requests
        await dbContext.CreateIndex(Repository<ExternalAuthentication>(serviceProvider),
            OrderBuilder<ExternalAuthentication>.Create().Ascending(x => x.ProviderSystemName)
                .Ascending(x => x.ExternalIdentifier).Ascending(x => x.StoreId),
            "ProviderSystemName_ExternalIdentifier_StoreId", true);

        //merchandise return
        await dbContext.CreateIndex(Repository<MerchandiseReturn>(serviceProvider),
            OrderBuilder<MerchandiseReturn>.Create().Ascending(x => x.ReturnNumber), "ReturnNumber", true);
    }

    private static IRepository<T> Repository<T>(IServiceProvider serviceProvider) where T : BaseEntity
    {
        return serviceProvider.GetRequiredService<IRepository<T>>();
    }
}
