using Grand.Data;
using Grand.Domain.Messages;
using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Caching.Constants;
using Grand.Infrastructure.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static Grand.Module.Migration.Migrations._2._5.MigrationOrderApproval;

namespace Grand.Module.Migration.Migrations._2._5;

/// <summary>
///     Adds the e-mails of the withdrawal from the contract: the link that opens the summary to confirm, and the
///     acknowledgement with the items the withdrawal covers. The installer creates the same for new installations (it
///     is not referenced from here, so the bodies are repeated below - a test keeps them equal). Idempotent: a template
///     that exists (the operator may have created or edited one) is never touched.
/// </summary>
public class MigrationContractWithdrawalTemplates : IMigration
{
    public int Priority => 2;
    public DbVersion Version => new(2, 5);
    public Guid Identity => new("48902bef-0b8a-49c2-81b1-2bfb0e4db2cb");
    public string Name => "Withdrawal from contract e-mails 2.5";

    public async Task<bool> UpgradeProcess(IServiceProvider serviceProvider)
    {
        var logService = serviceProvider.GetRequiredService<ILogger<MigrationContractWithdrawalTemplates>>();

        try
        {
            var repository = serviceProvider.GetRequiredService<IRepository<MessageTemplate>>();
            var emailAccountId = await GetEmailAccountId(serviceProvider);
            foreach (var template in Templates(emailAccountId))
            {
                var existing =
                    await repository.FirstOrDefaultAsync(repository.Table.Where(x => x.Name == template.Name));
                if (existing == null)
                    await repository.InsertAsync(template);
            }

            //a lookup made before the upgrade may have cached "no such template"
            var cache = serviceProvider.GetService<ICacheBase>();
            if (cache != null)
                await cache.RemoveByPrefix(CacheKey.MESSAGETEMPLATES_PATTERN_KEY);
        }
        catch (Exception ex)
        {
            logService.LogError(ex, "UpgradeProcess - ContractWithdrawalTemplates (2.5)");
            return false;
        }

        return true;
    }

    /// <summary>
    ///     The templates, as the installer seeds them: same names, subjects and tokens
    /// </summary>
    public static IList<MessageTemplate> Templates(string emailAccountId)
    {
        return new List<MessageTemplate> {
            new() {
                Name = "ContractWithdrawalLink.CustomerNotification",
                Subject = "{{Store.Name}} — Confirm your withdrawal from order #{{ContractWithdrawalLink.OrderNumber}}",
                Body =
                    Layout(
                        "Confirm your withdrawal from the contract.",
                        "Confirm your withdrawal",
                        @"<p>We received a request to withdraw from the contract of order #{{ContractWithdrawalLink.OrderNumber}}. Open the link to see what the withdrawal covers and confirm it.</p>
                " + Button("{{ContractWithdrawalLink.Url}}", "Confirm withdrawal") + @"
                <p>The link is valid for 24 hours. If you did not ask for it, ignore this e-mail: nothing changes on your order.</p>"),
                IsActive = true,
                EmailAccountId = emailAccountId
            },
            new() {
                Name = "ContractWithdrawal.CustomerNotification",
                Subject = "{{Store.Name}} — Withdrawal from order #{{MerchandiseReturn.OrderNumber}} received",
                Body =
                    Layout(
                        "We've received your withdrawal from the contract.",
                        "Withdrawal received",
                        @"<p>We've received your withdrawal from the contract of order #{{MerchandiseReturn.OrderNumber}}, declared on {{MerchandiseReturn.CreatedOnUtc}} (UTC).</p>
                <table role='presentation' style='width: 100%; border-collapse: collapse; font-size: 14px; margin: 8px 0 16px 0;'>
                <tr><td style='padding: 4px 0; color: #71717a;'>Product</td><td style='padding: 4px 0; color: #71717a; text-align: right;'>Quantity</td></tr>
                {% for item in MerchandiseReturn.Items %}
                <tr><td style='padding: 4px 0;'>{{item.ProductName}}{% if item.AttributeDescription != null and item.AttributeDescription != '' %}<br />{{item.AttributeDescription}}{% endif %}</td><td style='padding: 4px 0; text-align: right;'>{{item.Quantity}}</td></tr>
                {% endfor %}
                </table>
                {% if MerchandiseReturn.CustomerComment != null and MerchandiseReturn.CustomerComment != '' %}
                <p><strong>Your declaration</strong><br />
                {{MerchandiseReturn.CustomerComment}}</p>
                {% endif %}
                <p>Return number: {{MerchandiseReturn.ReturnNumber}}. We'll tell you how to send the items back.</p>"),
                IsActive = true,
                EmailAccountId = emailAccountId
            }
        };
    }
}
