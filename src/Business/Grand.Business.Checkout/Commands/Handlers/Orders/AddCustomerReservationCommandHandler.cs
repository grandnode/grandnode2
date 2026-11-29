using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Domain.Catalog;
using Grand.Mediator;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class AddCustomerReservationCommandHandler : IRequestHandler<AddCustomerReservationCommand, bool>
{
    private readonly IProductReservationService _productReservationService;

    public AddCustomerReservationCommandHandler(IProductReservationService productReservationService)
    {
        _productReservationService = productReservationService;
    }

    public async Task<bool> Handle(AddCustomerReservationCommand request, CancellationToken cancellationToken)
    {
        var toHold = new List<string>();
        if (request.RentalStartDate.HasValue && request.RentalEndDate.HasValue)
        {
            var (from, to) = ProductReservationExtensions.SlotRangeOfRentalPeriod(request.RentalStartDate.Value,
                request.RentalEndDate.Value);
            var reservations =
                await _productReservationService.GetProductReservationsByProductId(request.Product.Id, true, from, to);
            //the item's own holds are about to be replaced, so its old slots are free for its new range
            var reserved = await _productReservationService.GetCustomerReservationsHelpers(request.Customer.Id);
            foreach (var item in reserved.Where(x => x.ShoppingCartItemId != request.ShoppingCartItem.Id))
            {
                var match = reservations.FirstOrDefault(x => x.Id == item.ReservationId);
                if (match != null) reservations.Remove(match);
            }

            var groupToBook = reservations.FindGroupToBook(request.Product, request.RentalStartDate.Value,
                request.RentalEndDate.Value);
            if (groupToBook == null)
                return false;

            toHold.AddRange(groupToBook
                .InRentalPeriod(request.Product, request.RentalStartDate.Value, request.RentalEndDate.Value)
                .Select(x => x.Id));
        }

        if (!string.IsNullOrEmpty(request.ReservationId))
            toHold.Add(request.ReservationId);

        //a cart item holds only the slots of its current choice; the old ones go once the new ones are known
        foreach (var held in await _productReservationService.GetCustomerReservationsHelperBySciId(
                     request.ShoppingCartItem.Id))
            await _productReservationService.DeleteCustomerReservationsHelper(held);

        foreach (var reservationId in toHold)
            await _productReservationService.InsertCustomerReservationsHelper(new CustomerReservationsHelper {
                CustomerId = request.Customer.Id,
                ReservationId = reservationId,
                ShoppingCartItemId = request.ShoppingCartItem.Id
            });
        return true;
    }
}