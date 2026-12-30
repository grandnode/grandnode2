using Grand.Infrastructure.Models;

namespace Payments.BrainTree.Models;

/// <summary>
///     Card data is collected by Braintree Hosted Fields only: the storefront posts the nonce
///     Braintree returns after 3D Secure verification, never the card number, code or expiry.
/// </summary>
public class PaymentInfoModel : BaseModel
{
    public string? CardNonce { get; set; }
    public string? Errors { get; set; }
}