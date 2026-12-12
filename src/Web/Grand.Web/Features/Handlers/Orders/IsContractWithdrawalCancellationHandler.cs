using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Domain.Orders;
using Grand.Domain.Shipping;
using Grand.Mediator;
using Grand.Web.Features.Models.Orders;

namespace Grand.Web.Features.Handlers.Orders;

public class IsContractWithdrawalCancellationHandler(IShipmentService shipmentService)
    : IRequestHandler<IsContractWithdrawalCancellation, bool>
{
    public async Task<bool> Handle(IsContractWithdrawalCancellation request, CancellationToken cancellationToken)
    {
        var order = request.Order;
        //an order without shipping has nothing to wait for: its withdrawal is not a cancellation
        if (order.OrderStatusId is (int)OrderStatusSystem.Cancelled or (int)OrderStatusSystem.Complete ||
            order.ShippingStatusId != ShippingStatus.Pending)
            return false;

        //a shipment made and not sent yet stops the cancellation as well
        return !(await shipmentService.GetShipmentsByOrder(order.Id)).Any();
    }
}
