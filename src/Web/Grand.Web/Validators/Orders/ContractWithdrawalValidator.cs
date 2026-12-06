using FluentValidation;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Infrastructure;
using Grand.Infrastructure.Validators;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Features.Models.Orders;
using Grand.Web.Models.Orders;

namespace Grand.Web.Validators.Orders;

/// <summary>
///     A withdrawal names an order of the current store by its number and the e-mail address it was placed with. A
///     wrong number, a wrong address and another store's order all get the same answer: the form never tells whether
///     an order exists
/// </summary>
public class ContractWithdrawalValidator : BaseGrandValidator<ContractWithdrawalModel>
{
    public const int MaxNameLength = 100;
    public const int MaxEmailLength = 255;

    public ContractWithdrawalValidator(
        IEnumerable<IValidatorConsumer<ContractWithdrawalModel>> validators,
        IMediator mediator,
        IContextAccessor contextAccessor,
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

        RuleFor(x => x).CustomAsync(async (x, context, cancellationToken) =>
        {
            //the fields' own rules answer an empty field
            if (string.IsNullOrWhiteSpace(x.OrderNumber) || string.IsNullOrWhiteSpace(x.Email))
                return;

            var order = await mediator.Send(new GetContractWithdrawalOrder {
                OrderNumber = x.OrderNumber,
                Email = x.Email,
                StoreId = contextAccessor.StoreContext.CurrentStore.Id
            }, cancellationToken);
            if (order == null)
            {
                context.AddFailure(translationService.GetResource("MerchandiseReturns.Withdrawal.NotFound"));
                return;
            }

            //only one who knows the order's number and address learns that nothing is left to withdraw from
            if (!await mediator.Send(new IsMerchandiseReturnAllowedQuery { Order = order }, cancellationToken))
                context.AddFailure(translationService.GetResource("MerchandiseReturns.Withdrawal.NotAvailable"));
        });
    }
}
