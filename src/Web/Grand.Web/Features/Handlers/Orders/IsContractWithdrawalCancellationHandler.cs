using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Domain.Orders;
using Grand.Domain.Shipping;
using Grand.Mediator;
using Grand.Web.Features.Models.Orders;

namespace Grand.Web.Features.Handlers.Orders;

public class IsContractWithdrawalCancellationHandler(IShipmentService shipmentService, IProductService productService)
    : IRequestHandler<IsContractWithdrawalCancellation, bool>
{
    public async Task<bool> Handle(IsContractWithdrawalCancellation request, CancellationToken cancellationToken)
    {
        var order = request.Order;
        //an order without shipping has nothing to wait for: its withdrawal is not a cancellation. An order awaiting
        //approval is withdrawn through its approval request, which a cancellation would leave open
        if (order.OrderStatusId is (int)OrderStatusSystem.Cancelled or (int)OrderStatusSystem.Complete
                or (int)OrderStatusSystem.AwaitingApproval ||
            order.ShippingStatusId != ShippingStatus.Pending)
            return false;

        //what a withdrawal may not take back keeps the whole order: a file downloaded already
        if (order.OrderItems.Any(x => x.DownloadCount > 0))
            return false;

        //a shipment made and not sent yet stops the cancellation as well
        if ((await shipmentService.GetShipmentsByOrder(order.Id)).Any())
            return false;

        //and a product marked not returnable, as for a return; a product deleted since has nothing to say
        foreach (var item in order.OrderItems)
            if (await productService.GetProductByIdIncludeArch(item.ProductId) is { NotReturnable: true })
                return false;

        return true;
    }
}
