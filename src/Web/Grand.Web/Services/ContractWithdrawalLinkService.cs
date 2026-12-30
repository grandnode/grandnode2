using Grand.Domain.Orders;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Grand.Web.Services;

public class ContractWithdrawalLinkService(IDataProtectionProvider dataProtectionProvider)
    : IContractWithdrawalLinkService
{
    public const string Purpose = "Grand.Web.ContractWithdrawal.Link";

    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    public string Token(Order order, string name, string email)
    {
        //an order of no store never matches the store the token is read in
        var payload = JsonSerializer.Serialize(new Payload(order.Id, order.StoreId ?? string.Empty, name, email));
        return Protector().Protect(payload, DateTimeOffset.UtcNow + Lifetime);
    }

    public ContractWithdrawalLink? Read(string? token, string storeId)
    {
        if (string.IsNullOrEmpty(token))
            return null;

        Payload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<Payload>(Protector().Unprotect(token));
        }
        catch (CryptographicException)
        {
            //expired, changed, or protected for another purpose
            return null;
        }

        return payload != null && payload.StoreId == storeId && !string.IsNullOrEmpty(payload.OrderId)
            ? new ContractWithdrawalLink(payload.OrderId, payload.Name, payload.Email)
            : null;
    }

    private ITimeLimitedDataProtector Protector()
    {
        return dataProtectionProvider.CreateProtector(Purpose).ToTimeLimitedDataProtector();
    }

    private sealed record Payload(string OrderId, string StoreId, string Name, string Email);
}
