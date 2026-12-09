using FluentValidation;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Orders;
using Grand.Web.Common.Localization;

namespace Grand.Web.AdminShared.Validators.Orders;

public class OrderValidator : BaseGrandValidator<OrderModel>
{
    public OrderValidator(
        IEnumerable<IValidatorConsumer<OrderModel>> validators,
        IRequestTranslationService translationService)
        : base(validators)
    {
        //order reports divide by the currency rate; an empty field binds as 0
        RuleFor(x => x.CurrencyRate).GreaterThan(0)
            .WithMessage(translationService.GetResource("Admin.Configuration.Currencies.Fields.Rate.Range"));
    }
}
