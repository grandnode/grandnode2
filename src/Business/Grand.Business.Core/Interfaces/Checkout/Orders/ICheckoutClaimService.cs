using Grand.Business.Core.Utilities.Checkout;

namespace Grand.Business.Core.Interfaces.Checkout.Orders;

/// <summary>
///     Takes what an order spends - stock, reservation slots, limited discounts and single-use coupons, gift voucher
///     balances, loyalty points - before the payment, and gives it back when no order comes of it
/// </summary>
public interface ICheckoutClaimService
{
    /// <summary>
    ///     Takes everything the order spends, or nothing: on the first refusal what was taken is given back
    /// </summary>
    /// <param name="details">Place order container; its OrderId identifies the claim</param>
    /// <param name="orderCode">Order code, for the loyalty points history</param>
    /// <param name="orderItemIds">Order item identifier of each cart item, by the cart item identifier</param>
    Task<CheckoutClaim> Claim(PlaceOrderContainer details, string orderCode,
        IReadOnlyDictionary<string, string> orderItemIds);

    /// <summary>
    ///     Gives back everything the claim holds; a step that fails is logged and the others still run
    /// </summary>
    Task Release(CheckoutClaim claim);
}
