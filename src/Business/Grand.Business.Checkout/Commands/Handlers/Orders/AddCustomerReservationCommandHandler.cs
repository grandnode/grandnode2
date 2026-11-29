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
        //a cart item holds only the slots of its current choice; an edited item frees its old ones first
        foreach (var held in await _productReservationService.GetCustomerReservationsHelperBySciId(
                     request.ShoppingCartItem.Id))
            await _productReservationService.DeleteCustomerReservationsHelper(held);

        if (request.RentalStartDate.HasValue && request.RentalEndDate.HasValue)
        {
            var reservations =
                await _productReservationService.GetProductReservationsByProductId(request.Product.Id, true, null);
            var reserved = await _productReservationService.GetCustomerReservationsHelpers(request.Customer.Id);
            foreach (var item in reserved)
            {
                var match = reservations.FirstOrDefault(x => x.Id == item.ReservationId);
                if (match != null) reservations.Remove(match);
            }

            var groupToBook = reservations.FindGroupToBook(request.Product, request.RentalStartDate.Value,
                request.RentalEndDate.Value);

            if (groupToBook != null)
                foreach (var item in groupToBook.InRentalPeriod(request.Product, request.RentalStartDate.Value,
                             request.RentalEndDate.Value))
                    await _productReservationService.InsertCustomerReservationsHelper(new CustomerReservationsHelper {
                        CustomerId = request.Customer.Id,
                        ReservationId = item.Id,
                        ShoppingCartItemId = request.ShoppingCartItem.Id
                    });
        }

        if (!string.IsNullOrEmpty(request.ReservationId))
            await _productReservationService.InsertCustomerReservationsHelper(new CustomerReservationsHelper {
                CustomerId = request.Customer.Id,
                ReservationId = request.ReservationId,
                ShoppingCartItemId = request.ShoppingCartItem.Id
            });
        return true;
    }
}