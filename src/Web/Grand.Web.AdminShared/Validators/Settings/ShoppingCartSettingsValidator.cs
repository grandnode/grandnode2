using FluentValidation;
using Grand.Domain.Orders;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Settings;
using Grand.Web.Common.Localization;

namespace Grand.Web.AdminShared.Validators.Settings;

public class ShoppingCartSettingsValidator : BaseGrandValidator<SalesSettingsModel.ShoppingCartSettingsModel>
{
    public ShoppingCartSettingsValidator(
        IEnumerable<IValidatorConsumer<SalesSettingsModel.ShoppingCartSettingsModel>> validators,
        IRequestTranslationService translationService)
        : base(validators)
    {
        RuleFor(x => x.ReservationReminderHoursBefore)
            .InclusiveBetween(0, ShoppingCartSettings.MaxReservationReminderHoursBefore)
            .WithMessage(translationService.GetResource(
                "Admin.Settings.ShoppingCart.ReservationReminderHoursBefore.Invalid"));
    }
}
