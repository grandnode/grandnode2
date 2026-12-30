using FluentValidation;
using Grand.Business.Core.Extensions;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.Common.Localization;
using System.Linq.Expressions;

namespace Grand.Web.AdminShared.Validators.Catalog;

public class ProductValidator : BaseGrandValidator<ProductModel>
{
    public ProductValidator(
        IEnumerable<IValidatorConsumer<ProductModel>> validators,
        IRequestTranslationService translationService, CommonSettings commonSettings)
        : base(validators)
    {
        RuleFor(x => x.Name).NotEmpty()
            .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Name.Required"));
        if (!commonSettings.AllowEditProductEndedAuction)
            RuleFor(x => x.AuctionEnded && x.ProductTypeId == (int)ProductType.Auction).Equal(false)
                .WithMessage(translationService.GetResource("Admin.Catalog.Products.Cannoteditauction"));

        RuleFor(x => x.ProductTypeId == (int)ProductType.Auction && !x.AvailableEndDateTime.HasValue).Equal(false)
            .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.AvailableEndDateTime.Required"));

        When(x => x.ProductTypeId == (int)ProductType.Reservation, () =>
        {
            RuleFor(x => x.Interval).GreaterThan(0)
                .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.Interval.Positive"));
            RuleFor(x => x.IntervalUnitId).Must(x => Enum.IsDefined((IntervalUnit)x))
                .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.IntervalUnit.Invalid"));
            //the slots fill the hours of each day, so a step of a day or more is a calendar by days
            RuleFor(x => x.Interval)
                .Must((x, interval) => x.IntervalUnitId == (int)IntervalUnit.Hour ? interval < 24 : interval < 24 * 60)
                .When(x => x.IntervalUnitId != (int)IntervalUnit.Day)
                .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.Interval.ShorterThanADay"));
            //0 is no rule
            var bookingRules = new (Expression<Func<ProductModel, int>> Field, int Max)[] {
                (x => x.ReservationMinimumDays, ProductReservationExtensions.MaxReservationDays),
                (x => x.ReservationMaximumDays, ProductReservationExtensions.MaxReservationDays),
                (x => x.ReservationLeadTimeHours, ProductReservationExtensions.MaxReservationLeadTimeHours),
                (x => x.ReservationHorizonDays, ProductReservationExtensions.MaxReservationHorizonDays)
            };
            foreach (var (field, max) in bookingRules)
                RuleFor(field).InclusiveBetween(0, max).WithMessage(string.Format(
                    translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.BookingRule.OutOfRange"), max));
            RuleFor(x => x.ReservationMaximumDays).GreaterThanOrEqualTo(x => x.ReservationMinimumDays)
                .When(x => x.ReservationMaximumDays > 0)
                .WithMessage(translationService.GetResource(
                    "Admin.Catalog.Products.Fields.Calendar.ReservationMaximumDays.BelowMinimum"));
        });
    }
}