using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Domain.Orders;
using Grand.Mediator;
using Grand.Web.Features.Models.Orders;
using System.Globalization;

namespace Grand.Web.Features.Handlers.Orders;

public class GetContractWithdrawalOrderHandler(IOrderService orderService)
    : IRequestHandler<GetContractWithdrawalOrder, Order?>
{
    public async Task<Order?> Handle(GetContractWithdrawalOrder request, CancellationToken cancellationToken)
    {
        if (!int.TryParse(request.OrderNumber?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture,
                out var number) || number <= 0 || string.IsNullOrWhiteSpace(request.Email))
            return null;

        var order = await orderService.GetOrderByNumber(number);
        //another store's order, or one deleted, is not found either: the visitor never learns it exists
        if (order == null || order.Deleted || order.StoreId != request.StoreId)
            return null;

        return EmailMatches(order, request.Email) ? order : null;
    }

    /// <summary>
    ///     Whether the address is one the order was placed with: the billing address's, where a guest's is kept, or the
    ///     account's of a customer who was signed in
    /// </summary>
    private static bool EmailMatches(Order order, string email)
    {
        return Same(order.BillingAddress?.Email, email) || Same(order.CustomerEmail, email);
    }

    private static bool Same(string? orderEmail, string email)
    {
        return !string.IsNullOrWhiteSpace(orderEmail) &&
               string.Equals(orderEmail.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
