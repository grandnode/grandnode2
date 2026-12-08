using FluentValidation;
using Grand.Infrastructure.Validators;
using Grand.Web.Common.Localization;
using Grand.Web.Models.Orders;

namespace Grand.Web.Validators.Orders;

/// <summary>
///     The fields of a withdrawal. The order they name is looked up once, by the controller: a wrong number, a wrong
///     address and another store's order all get the same answer there
/// </summary>
public class ContractWithdrawalValidator : BaseGrandValidator<ContractWithdrawalModel>
{
    public const int MaxNameLength = 100;
    public const int MaxEmailLength = 255;

    public ContractWithdrawalValidator(
        IEnumerable<IValidatorConsumer<ContractWithdrawalModel>> validators,
        IRequestTranslationService translationService)
        : base(validators)
    {
        RuleFor(x => x.OrderNumber).NotEmpty()
            .WithMessage(translationService.GetResource("MerchandiseReturns.Withdrawal.OrderNumber.Required"));
        RuleFor(x => x.Email).NotEmpty()
            .WithMessage(translationService.GetResource("MerchandiseReturns.Withdrawal.Email.Required"));
        RuleFor(x => x.Email).EmailAddress().MaximumLength(MaxEmailLength)
            .WithMessage(translationService.GetResource("Common.WrongEmail"));
        RuleFor(x => x.Name).NotEmpty()
            .WithMessage(translationService.GetResource("MerchandiseReturns.Withdrawal.Name.Required"));
        RuleFor(x => x.Name).MaximumLength(MaxNameLength)
            .WithMessage(translationService.GetResource("MerchandiseReturns.Withdrawal.Name.TooLong"));
    }
}
