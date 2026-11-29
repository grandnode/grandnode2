using FluentValidation;
using Grand.Domain.Catalog;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.Common.Localization;

namespace Grand.Web.AdminShared.Validators.Catalog;

public class GenerateCalendarModelValidator : BaseGrandValidator<ProductModel.GenerateCalendarModel>
{
    public GenerateCalendarModelValidator(
        IEnumerable<IValidatorConsumer<ProductModel.GenerateCalendarModel>> validators,
        IRequestTranslationService translationService)
        : base(validators)
    {
        RuleFor(x => x.StartDate).NotNull()
            .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.StartDate.Required"));
        RuleFor(x => x.EndDate).Cascade(CascadeMode.Stop)
            .NotNull()
            .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.EndDate.Required"))
            .GreaterThanOrEqualTo(x => x.StartDate).When(x => x.StartDate.HasValue, ApplyConditionTo.CurrentValidator)
            .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.EndDate.BeforeStartDate"));
        RuleFor(x => x.Interval).GreaterThan(0)
            .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.Interval.Positive"));
        RuleFor(x => x.IntervalUnit).Must(x => Enum.IsDefined((IntervalUnit)x))
            .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.IntervalUnit.Invalid"));
        //reported on the first day of the week
        RuleFor(x => x.Monday)
            .Must((x, _) => x.Monday || x.Tuesday || x.Wednesday || x.Thursday || x.Friday || x.Saturday || x.Sunday)
            .WithMessage(translationService.GetResource("Admin.Catalog.Products.Calendar.WeekDay.Required"));

        //a calendar by days has a slot a day per resource, with no times and no quantity
        When(x => x.IntervalUnit != (int)IntervalUnit.Day, () =>
        {
            //the slots fill the hours of each day, so a step of a day or more is a calendar by days
            RuleFor(x => x.Interval)
                .Must((x, interval) => x.IntervalUnit == (int)IntervalUnit.Hour ? interval < 24 : interval < 24 * 60)
                .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.Interval.ShorterThanADay"));
            //the end time is the last slot of a day
            RuleFor(x => x.EndTime).Must((x, endTime) => endTime.TimeOfDay >= x.StartTime.TimeOfDay)
                .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.EndTime.BeforeStartTime"));
            RuleFor(x => x.Quantity).GreaterThan(0)
                .WithMessage(translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.Quantity.Positive"));
        });
    }
}
