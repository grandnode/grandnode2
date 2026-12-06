using FluentValidation;
using Payments.BrainTree.Models;
using Grand.Web.Common.Localization;

namespace Payments.BrainTree.Validators;

public class PaymentInfoValidator : AbstractValidator<PaymentInfoModel>
{
    public PaymentInfoValidator(IRequestTranslationService translationService)
    {
        //the card is entered in Braintree Hosted Fields, so the nonce is the only card value the form posts
        RuleFor(x => x.CardNonce).NotEmpty()
            .WithMessage(translationService.GetResource("Payment.CardNumber.Required"));
    }
}