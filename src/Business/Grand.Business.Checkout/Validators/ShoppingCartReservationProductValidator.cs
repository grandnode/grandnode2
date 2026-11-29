using FluentValidation;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;

namespace Grand.Business.Checkout.Validators;

public record ShoppingCartReservationProductValidatorRecord(
    Customer Customer,
    Product Product,
    ShoppingCartItem ShoppingCartItem,
    Language Language);

public class ShoppingCartReservationProductValidator : AbstractValidator<ShoppingCartReservationProductValidatorRecord>
{
    public ShoppingCartReservationProductValidator(ITranslationService translationService,
        IProductReservationService productReservationService)
    {
        RuleFor(x => x).CustomAsync(async (value, context, _) =>
        {
            //a day product is booked by its dates and an hour/minute product by its slot only;
            //a slot id on a day product or an end date on a slot product would book more than is paid for
            if (value.Product.IntervalUnitId == IntervalUnit.Day
                    ? !string.IsNullOrEmpty(value.ShoppingCartItem.ReservationId)
                    : value.ShoppingCartItem.RentalEndDateUtc.HasValue)
            {
                context.AddFailure(translationService.GetResource("ShoppingCart.Reservation.NoReservationFound", value.Language.Id));
                return;
            }

            //a cart item books one slot or one resource for its period, whatever its quantity is paid for
            if (value.ShoppingCartItem.Quantity != 1)
            {
                context.AddFailure(translationService.GetResource("ShoppingCart.Reservation.QuantityMustBeOne", value.Language.Id));
                return;
            }

            ProductReservation? reservation = null;
            if (!string.IsNullOrEmpty(value.ShoppingCartItem.ReservationId))
            {
                reservation = await productReservationService.GetProductReservation(value.ShoppingCartItem.ReservationId);
                if (reservation == null)
                {
                    context.AddFailure(translationService.GetResource("ShoppingCart.Reservation.ReservationDeleted", value.Language.Id));
                    return;
                }

                //the slot is booked by its id, so a slot of another product would be sold at this product's price
                if (reservation.ProductId != value.Product.Id)
                {
                    context.AddFailure(translationService.GetResource("ShoppingCart.Reservation.NoReservationFound", value.Language.Id));
                    return;
                }

                //the item's own hold does not count, so an edited item may keep its slot but not take another item's
                var reservations = await productReservationService.GetCustomerReservationsHelpers(value.Customer.Id);
                if (reservations.Any(x => x.ReservationId == value.ShoppingCartItem.ReservationId &&
                                          x.ShoppingCartItemId != value.ShoppingCartItem.Id))
                    context.AddFailure(translationService.GetResource("ShoppingCart.AlreadyReservation", value.Language.Id));
            }

            if (value.ShoppingCartItem.RentalStartDateUtc.HasValue && value.ShoppingCartItem.RentalEndDateUtc.HasValue)
            {
                var reservations =
                    await productReservationService.GetProductReservationsByProductId(value.Product.Id, true, null);
                var reserved = await productReservationService.GetCustomerReservationsHelpers(value.Customer.Id);
                foreach (var item in reserved.Where(x => x.ShoppingCartItemId != value.ShoppingCartItem.Id))
                {
                    var match = reservations.FirstOrDefault(x => x.Id == item.ReservationId);
                    if (match != null) reservations.Remove(match);
                }

                var canBeBook = reservations.FindGroupToBook(value.Product,
                    value.ShoppingCartItem.RentalStartDateUtc.Value,
                    value.ShoppingCartItem.RentalEndDateUtc.Value) != null;

                if (!canBeBook)
                {
                    context.AddFailure(
                        translationService.GetResource("ShoppingCart.Reservation.NoFreeReservationsInThisPeriod", value.Language.Id));
                    return;
                }
            }

            if (string.IsNullOrEmpty(value.ShoppingCartItem.ReservationId) &&
                value.Product.IntervalUnitId != IntervalUnit.Day)
            {
                context.AddFailure(translationService.GetResource("ShoppingCart.Reservation.NoReservationFound", value.Language.Id));
                return;
            }

            if (value.Product.IntervalUnitId != IntervalUnit.Day)
            {
                if (!string.IsNullOrEmpty(reservation?.OrderId))
                    context.AddFailure(translationService.GetResource("ShoppingCart.Reservation.AlreadyReserved", value.Language.Id));
            }
            else
            {
                if (!(value.ShoppingCartItem.RentalStartDateUtc.HasValue &&
                      value.ShoppingCartItem.RentalEndDateUtc.HasValue))
                {
                    context.AddFailure(translationService.GetResource("ShoppingCart.Reservation.ChooseBothDates", value.Language.Id));
                }
                else
                {
                    if (!value.Product.IncBothDate)
                    {
                        if (value.ShoppingCartItem.RentalStartDateUtc.Value >=
                            value.ShoppingCartItem.RentalEndDateUtc.Value)
                            context.AddFailure(
                                translationService.GetResource(
                                    "ShoppingCart.Reservation.EndDateMustBeLaterThanStartDate", value.Language.Id));
                    }
                    else
                    {
                        if (value.ShoppingCartItem.RentalStartDateUtc.Value >
                            value.ShoppingCartItem.RentalEndDateUtc.Value)
                            context.AddFailure(
                                translationService.GetResource(
                                    "ShoppingCart.Reservation.EndDateMustBeLaterThanStartDate", value.Language.Id));
                    }

                    if (value.ShoppingCartItem.RentalStartDateUtc.Value < DateTime.UtcNow ||
                        value.ShoppingCartItem.RentalEndDateUtc.Value < DateTime.UtcNow)
                        context.AddFailure(
                            translationService.GetResource(
                                "ShoppingCart.Reservation.ReservationDatesMustBeLaterThanToday", value.Language.Id));

                    if (value.Customer.ShoppingCartItems.Any(x => x.Id == value.ShoppingCartItem.Id))
                    {
                        var reserved =
                            await productReservationService.GetCustomerReservationsHelperBySciId(value.ShoppingCartItem
                                .Id);
                        if (!reserved.Any())
                            context.AddFailure(
                                translationService.GetResource("ShoppingCart.Reservation.ReservationNotExists", value.Language.Id));
                        else
                            foreach (var item in reserved)
                            {
                                var reservedSlot =
                                    await productReservationService.GetProductReservation(item.ReservationId);
                                if (reservedSlot == null)
                                {
                                    context.AddFailure(
                                        translationService.GetResource("ShoppingCart.Reservation.ReservationDeleted", value.Language.Id));
                                    break;
                                }

                                if (string.IsNullOrEmpty(reservedSlot.OrderId)) continue;
                                context.AddFailure(
                                    translationService.GetResource("ShoppingCart.Reservation.AlreadyReserved", value.Language.Id));
                                break;
                            }
                    }
                }
            }
        });
    }
}