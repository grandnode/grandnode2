using Grand.Business.Core.Events.Checkout.Orders;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Data;
using Grand.Domain.Catalog;
using Grand.Domain.Orders;
using Grand.Mediator;

namespace Grand.Business.Checkout.Events.Orders;

public class OrderPlacedEventHandler : INotificationHandler<OrderPlacedEvent>
{
    private readonly ICustomerService _customerService;
    private readonly IRepository<ProductAlsoPurchased> _productAlsoPurchasedRepository;

    public OrderPlacedEventHandler(
        IRepository<ProductAlsoPurchased> productAlsoPurchasedRepository,
        ICustomerService customerService)
    {
        _productAlsoPurchasedRepository = productAlsoPurchasedRepository;
        _customerService = customerService;
    }

    public async Task Handle(OrderPlacedEvent notification, CancellationToken cancellationToken)
    {
        //insert product also purchased
        await InsertProductAlsoPurchased(notification.Order);
        //update customer
        await UpdateCustomer(notification.Order);
    }

    private async Task InsertProductAlsoPurchased(Order order)
    {
        foreach (var item in order.OrderItems)
        foreach (var it in order.OrderItems.Where(x => x.ProductId != item.ProductId))
        {
            var productPurchase = new ProductAlsoPurchased {
                ProductId = item.ProductId,
                OrderId = order.Id,
                CreatedOrderOnUtc = order.CreatedOnUtc,
                Quantity = it.Quantity,
                StoreId = order.StoreId,
                ProductId2 = it.ProductId
            };
            await _productAlsoPurchasedRepository.InsertAsync(productPurchase);
        }
    }

    private async Task UpdateCustomer(Order order)
    {
        //Updated field "free shipping" after added a new order
        await _customerService.UpdateCustomerField(order.CustomerId, x => x.FreeShipping, false);

        //Update field Last purchase date after added a new order
        await _customerService.UpdateCustomerField(order.CustomerId, x => x.LastPurchaseDateUtc, order.CreatedOnUtc);

        //Update field Last update cart date after added a new order
        await _customerService.UpdateCustomerField(order.CustomerId, x => x.LastUpdateCartDateUtc, null);

        //Update field has contribution after added a new order
        await _customerService.UpdateCustomerField(order.CustomerId, x => x.HasContributions, true);
    }
}