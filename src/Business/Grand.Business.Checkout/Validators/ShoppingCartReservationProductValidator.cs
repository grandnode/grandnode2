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
    Language Language,
    bool HoldSlots = true);

public class ShoppingCartReservationProductValidator : AbstractValidator<ShoppingCartReservationProductValidatorRecord>
{
    public ShoppingCartReservationProductValidator(ITranslationService translationService,
        IProductReservationService productReservationService)
    {
        RuleFor(x => x).CustomAsync(async (value, context, _) =>
        {
            var item = value.ShoppingCartItem;
            var byDays = value.Product.IntervalUnitId == IntervalUnit.Day;

            //a day product is booked by its dates and an hour/minute product by its slot only;
            //a slot id on a day product or an end date on a slot product would book more than is paid for
            if (byDays ? !string.IsNullOrEmpty(item.ReservationId) : item.RentalEndDateUtc.HasValue)
            {
                context.AddFailure(translationService.GetResource("ShoppingCart.Reservation.NoReservationFound", value.Language.Id));
                return;
            }

            //a cart item books one slot or one resource for its period, whatever its quantity is paid for
            if (item.Quantity != 1)
            {
                context.AddFailure(translationService.GetResource("ShoppingCart.Reservation.QuantityMustBeOne", value.Language.Id));
                return;
            }

            var storeTimeZone = await productReservationService.GetTimeZone(value.Product);
            DateTime startUtc;
            DateTime? endUtc = null;
            if (!byDays)
            {
                if (string.IsNullOrEmpty(item.ReservationId))
                {
                    context.AddFailure(translationService.GetResource("ShoppingCart.Reservation.NoReservationFound", value.Language.Id));
                    return;
                }

                var reservation = await productReservationService.GetProductReservation(item.ReservationId);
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

                //a slot kept in the cart while its time went by
                if (reservation.Date.ToUniversalTime() < DateTime.UtcNow)
                {
                    context.AddFailure(translationService.GetResource(
                        "ShoppingCart.Reservation.ReservationDatesMustBeLaterThanToday", value.Language.Id));
                    return;
                }

                //an edited item may keep its slot but not take another item's
                if (value.Customer.ShoppingCartItems.Any(x => x.ReservationId == item.ReservationId && x.Id != item.Id))
                {
                    context.AddFailure(translationService.GetResource("ShoppingCart.AlreadyReservation", value.Language.Id));
                    return;
                }

                startUtc = reservation.Date.ToUniversalTime();
            }
            else
            {
                if (!(item.RentalStartDateUtc.HasValue && item.RentalEndDateUtc.HasValue))
                {
                    context.AddFailure(translationService.GetResource("ShoppingCart.Reservation.ChooseBothDates", value.Language.Id));
                    return;
                }

                if (value.Product.IncBothDate
                        ? item.RentalStartDateUtc.Value > item.RentalEndDateUtc.Value
                        : item.RentalStartDateUtc.Value >= item.RentalEndDateUtc.Value)
                {
                    context.AddFailure(translationService.GetResource(
                        "ShoppingCart.Reservation.EndDateMustBeLaterThanStartDate", value.Language.Id));
                    return;
                }

                //the days are the store's: a range may start on the store's today
                var today = DateTime.UtcNow.ToStoreTime(storeTimeZone).Date;
                if (item.RentalStartDateUtc.Value.ToStoreTime(storeTimeZone).Date < today ||
                    item.RentalEndDateUtc.Value.ToStoreTime(storeTimeZone).Date < today)
                {
                    context.AddFailure(translationService.GetResource(
                        "ShoppingCart.Reservation.ReservationDatesMustBeLaterThanToday", value.Language.Id));
                    return;
                }

                startUtc = item.RentalStartDateUtc.Value.ToUniversalTime();
                endUtc = item.RentalEndDateUtc.Value.ToUniversalTime();
            }

            //the product's lead time, horizon and length, as its calendar on the storefront offers them
            if (value.Product.FindBrokenBookingRule(startUtc, endUtc, DateTime.UtcNow, storeTimeZone) is { } rule)
            {
                context.AddFailure(string.Format(translationService.GetResource(rule.Resource, value.Language.Id),
                    rule.Limit));
                return;
            }

            //a caller that holds the slots itself after all checks pass checks their availability by that hold
            if (!value.HoldSlots)
                return;

            //an item in the cart holds its slots again, so a hold that ran out is renewed while they are still free;
            //a wishlist item holds nothing
            var holds = item.ShoppingCartTypeId == ShoppingCartType.ShoppingCart &&
                        value.Customer.ShoppingCartItems.Any(x => x.Id == item.Id);
            var free = holds
                ? await productReservationService.TryHold(value.Product, item, value.Customer.Id)
                : await productReservationService.CanBook(value.Product, item);
            if (!free)
                context.AddFailure(translationService.GetResource(item.SlotsTakenResource(), value.Language.Id));
        });
    }
}
