using FluentValidation;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Settings;

namespace Grand.Web.AdminShared.Validators.Settings;

/// <summary>
///     Validates the sales settings as posted, each part by its own validator: the validation filter validates the
///     action's model, not its parts
/// </summary>
public class SalesSettingsValidator : BaseGrandValidator<SalesSettingsModel>
{
    public SalesSettingsValidator(
        IEnumerable<IValidatorConsumer<SalesSettingsModel>> validators,
        IValidator<SalesSettingsModel.OrderSettingsModel> orderSettingsValidator,
        IValidator<SalesSettingsModel.ShoppingCartSettingsModel> shoppingCartSettingsValidator,
        IValidator<SalesSettingsModel.LoyaltyPointsSettingsModel> loyaltyPointsSettingsValidator)
        : base(validators)
    {
        RuleFor(x => x.OrderSettings).SetValidator(orderSettingsValidator);
        RuleFor(x => x.ShoppingCartSettings).SetValidator(shoppingCartSettingsValidator);
        RuleFor(x => x.LoyaltyPointsSettings).SetValidator(loyaltyPointsSettingsValidator);
    }
}
