using FluentValidation;
using Grand.Domain.Orders;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Settings;
using Grand.Web.Common.Localization;

namespace Grand.Web.AdminShared.Validators.Settings;

/// <summary>
///     Validates the sales settings as posted: the validation filter validates the action's model, not its parts
/// </summary>
public class SalesSettingsValidator : BaseGrandValidator<SalesSettingsModel>
{
    public SalesSettingsValidator(
        IEnumerable<IValidatorConsumer<SalesSettingsModel>> validators,
        IRequestTranslationService translationService)
        : base(validators)
    {
        RuleFor(x => x.ShoppingCartSettings.ReservationReminderHoursBefore)
            .InclusiveBetween(0, ShoppingCartSettings.MaxReservationReminderHoursBefore)
            .WithMessage(translationService.GetResource(
                "Admin.Settings.ShoppingCart.ReservationReminderHoursBefore.Invalid"));
    }
}
