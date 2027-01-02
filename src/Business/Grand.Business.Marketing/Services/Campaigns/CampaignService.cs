using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Marketing.Campaigns;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Utilities.Messages;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Messages;
using Grand.Domain.Stores;
using Grand.Domain.Tax;
using Grand.Infrastructure.Extensions;
using Grand.Mediator;
using Grand.SharedKernel;

namespace Grand.Business.Marketing.Services.Campaigns;

public class CampaignService(
    IRepository<Campaign> campaignRepository,
    IRepository<CampaignHistory> campaignHistoryRepository,
    IRepository<NewsLetterSubscription> newsLetterSubscriptionRepository,
    IRepository<Customer> customerRepository,
    IEmailSender emailSender,
    IQueuedEmailService queuedEmailService,
    IStoreService storeService,
    IMediator mediator,
    ILanguageService languageService,
    ICampaignMessageRenderer campaignMessageRenderer)
    : ICampaignService
{
    //how many recipients have their accounts read at once
    private const int RecipientBatchSize = 500;

    /// <summary>
    ///     Inserts a campaign
    /// </summary>
    /// <param name="campaign">Campaign</param>
    public virtual async Task InsertCampaign(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        await campaignRepository.InsertAsync(campaign);

        //event notification
        await mediator.EntityInserted(campaign);
    }

    /// <summary>
    ///     Inserts a campaign history
    /// </summary>
    /// <param name="campaignHistory">Campaign</param>
    public virtual async Task InsertCampaignHistory(CampaignHistory campaignHistory)
    {
        ArgumentNullException.ThrowIfNull(campaignHistory);

        await campaignHistoryRepository.InsertAsync(campaignHistory);
    }

    /// <summary>
    ///     Updates a campaign
    /// </summary>
    /// <param name="campaign">Campaign</param>
    public virtual async Task UpdateCampaign(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        await campaignRepository.UpdateAsync(campaign);

        //event notification
        await mediator.EntityUpdated(campaign);
    }

    /// <summary>
    ///     Deleted a queued email
    /// </summary>
    /// <param name="campaign">Campaign</param>
    public virtual async Task DeleteCampaign(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        await campaignRepository.DeleteAsync(campaign);

        //event notification
        await mediator.EntityDeleted(campaign);
    }

    /// <summary>
    ///     Gets a campaign by identifier
    /// </summary>
    /// <param name="campaignId">Campaign identifier</param>
    /// <returns>Campaign</returns>
    public virtual Task<Campaign?> GetCampaignById(string? campaignId)
    {
        return campaignRepository.GetByIdAsync(campaignId);
    }

    /// <summary>
    ///     Gets all campaigns
    /// </summary>
    /// <returns>Campaigns</returns>
    public virtual async Task<IList<Campaign>> GetAllCampaigns()
    {
        var query = from c in campaignRepository.Table
            orderby c.CreatedOnUtc
            select c;
        return await campaignRepository.ToListAsync(query);
    }

    public virtual async Task<IPagedList<CampaignHistory>> GetCampaignHistory(Campaign campaign, int pageIndex = 0,
        int pageSize = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        var query = from c in campaignHistoryRepository.Table
            where c.CampaignId == campaign.Id
            orderby c.CreatedDateUtc descending
            select c;
        return await campaignHistoryRepository.PagedAsync(query, pageIndex, pageSize);
    }

    public virtual async Task<IPagedList<NewsLetterSubscription>> CustomerSubscriptions(Campaign campaign,
        int pageIndex = 0, int pageSize = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        IPagedList<NewsLetterSubscription> model;
        if (campaign.CustomerCreatedDateFrom.HasValue || campaign.CustomerCreatedDateTo.HasValue ||
            campaign.CustomerHasShoppingCart is not (CampaignCondition.All and CampaignCondition.All) ||
            campaign.CustomerHasOrders != CampaignCondition.All ||
            campaign.CustomerLastActivityDateFrom.HasValue || campaign.CustomerLastActivityDateTo.HasValue ||
            campaign.CustomerLastPurchaseDateFrom.HasValue || campaign.CustomerLastPurchaseDateTo.HasValue ||
            campaign.CustomerTags.Count > 0 || campaign.CustomerGroups.Count > 0)
        {
            var query = from o in newsLetterSubscriptionRepository.Table
                where o.Active && o.CustomerId != "" &&
                      (o.StoreId == campaign.StoreId || string.IsNullOrEmpty(campaign.StoreId))
                join c in customerRepository.Table on o.CustomerId equals c.Id into joined
                from customers in joined
                select new CampaignCustomerHelp {
                    CustomerEmail = customers.Email,
                    Email = o.Email,
                    CustomerId = customers.Id,
                    CreatedOnUtc = customers.CreatedOnUtc,
                    CustomerTags = customers.CustomerTags,
                    CustomerGroups = customers.Groups,
                    NewsletterCategories = o.Categories,
                    HasShoppingCartItems = customers.ShoppingCartItems.Any(),
                    LastActivityDateUtc = customers.LastActivityDateUtc,
                    LastPurchaseDateUtc = customers.LastPurchaseDateUtc,
                    NewsLetterSubscriptionGuid = o.NewsLetterSubscriptionGuid
                };

            //create date
            if (campaign.CustomerCreatedDateFrom.HasValue)
                query = query.Where(x => x.CreatedOnUtc >= campaign.CustomerCreatedDateFrom.Value);
            if (campaign.CustomerCreatedDateTo.HasValue)
                query = query.Where(x => x.CreatedOnUtc <= campaign.CustomerCreatedDateTo.Value);

            //last activity
            if (campaign.CustomerLastActivityDateFrom.HasValue)
                query = query.Where(x => x.LastActivityDateUtc >= campaign.CustomerLastActivityDateFrom.Value);
            if (campaign.CustomerLastActivityDateTo.HasValue)
                query = query.Where(x => x.LastActivityDateUtc <= campaign.CustomerLastActivityDateTo.Value);

            //last purchase
            if (campaign.CustomerLastPurchaseDateFrom.HasValue)
                query = query.Where(x => x.LastPurchaseDateUtc >= campaign.CustomerLastPurchaseDateFrom.Value);
            if (campaign.CustomerLastPurchaseDateTo.HasValue)
                query = query.Where(x => x.LastPurchaseDateUtc <= campaign.CustomerLastPurchaseDateTo.Value);

            switch (campaign.CustomerHasShoppingCart)
            {
                //customer has shopping carts
                case CampaignCondition.True:
                    query = query.Where(x => x.HasShoppingCartItems);
                    break;
                case CampaignCondition.False:
                    query = query.Where(x => !x.HasShoppingCartItems);
                    break;
            }

            //every order placed sets the customer's last purchase date
            switch (campaign.CustomerHasOrders)
            {
                //customer has order
                case CampaignCondition.True:
                    query = query.Where(x => x.LastPurchaseDateUtc != null);
                    break;
                case CampaignCondition.False:
                    query = query.Where(x => x.LastPurchaseDateUtc == null);
                    break;
            }

            //tags
            if (campaign.CustomerTags.Count > 0)
                foreach (var item in campaign.CustomerTags)
                    query = query.Where(x => x.CustomerTags != null && x.CustomerTags.Contains(item));
            //roles
            if (campaign.CustomerGroups.Count > 0)
                foreach (var item in campaign.CustomerGroups)
                    query = query.Where(x => x.CustomerGroups.Any(z => z == item));
            //categories news
            if (campaign.NewsletterCategories.Count > 0)
                foreach (var item in campaign.NewsletterCategories)
                    query = query.Where(x => x.NewsletterCategories != null && x.NewsletterCategories.Contains(item));
            model = await newsLetterSubscriptionRepository.PagedAsync(
                query.Select(x => new NewsLetterSubscription {
                    CustomerId = x.CustomerId, Email = x.Email,
                    NewsLetterSubscriptionGuid = x.NewsLetterSubscriptionGuid
                }), pageIndex, pageSize);
        }
        else
        {
            var query = from o in newsLetterSubscriptionRepository.Table
                where o.Active && (o.StoreId == campaign.StoreId || string.IsNullOrEmpty(campaign.StoreId))
                select o;

            if (campaign.NewsletterCategories.Count > 0)
                foreach (var item in campaign.NewsletterCategories)
                    query = query.Where(x => x.Categories.Contains(item));
            model = await newsLetterSubscriptionRepository.PagedAsync(query, pageIndex, pageSize);
        }

        return await Task.FromResult(model);
    }

    /// <summary>
    ///     Sends a campaign to specified emails
    /// </summary>
    /// <param name="campaign">Campaign</param>
    /// <param name="emailAccount">Email account</param>
    /// <param name="subscriptions">Subscriptions</param>
    /// <param name="currency">Currency the shopping cart prices are rendered in</param>
    /// <param name="taxDisplayType">Whether the shopping cart prices include tax</param>
    /// <param name="host">Store address used for the links in the email</param>
    /// <returns>Total emails sent</returns>
    public virtual async Task<int> SendCampaign(Campaign campaign, EmailAccount emailAccount,
        IEnumerable<NewsLetterSubscription> subscriptions, Currency currency, TaxDisplayType taxDisplayType,
        DomainHost host)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        ArgumentNullException.ThrowIfNull(emailAccount);

        var totalEmailsSent = 0;
        var language = await languageService.GetLanguageById(campaign.LanguageId) ??
                       (await languageService.GetAllLanguages()).FirstOrDefault() ??
                       throw new GrandException("No language is configured to send the campaign in");

        var store = await storeService.GetStoreById(campaign.StoreId) ??
                    (await storeService.GetAllStores()).FirstOrDefault() ??
                    throw new GrandException("No store is configured to send the campaign from");

        await foreach (var (subscription, customer) in WithCustomers(subscriptions))
        {
            //ignore deleted or inactive customers when sending newsletter campaigns
            if (customer != null && (!customer.Active || customer.Deleted))
                continue;

            var email = new QueuedEmail();

            var (subject, body) = await campaignMessageRenderer.Render(campaign, new CampaignRecipient {
                Store = store, Language = language, EmailAccount = emailAccount, Host = host, Customer = customer,
                Currency = currency, TaxDisplayType = taxDisplayType, Subscription = subscription,
                QueuedEmailId = email.Id
            });

            email.PriorityId = QueuedEmailPriority.Low;
            email.From = emailAccount.Email;
            email.FromName = emailAccount.DisplayName;
            email.To = subscription.Email;
            email.Subject = subject;
            email.Body = body;
            email.EmailAccountId = emailAccount.Id;
            email.Reference = Reference.Campaign;
            email.ObjectId = campaign.Id;

            await queuedEmailService.InsertQueuedEmail(email);
            await InsertCampaignHistory(new CampaignHistory {
                CampaignId = campaign.Id, CustomerId = subscription.CustomerId, Email = subscription.Email,
                CreatedDateUtc = DateTime.UtcNow, StoreId = campaign.StoreId
            });

            totalEmailsSent++;
        }

        return totalEmailsSent;
    }

    /// <summary>
    ///     Pairs each subscription with the account it names, otherwise with an account of its e-mail; the accounts are
    ///     read for a batch of subscriptions at once
    /// </summary>
    private async IAsyncEnumerable<(NewsLetterSubscription, Customer?)> WithCustomers(
        IEnumerable<NewsLetterSubscription> subscriptions)
    {
        foreach (var batch in subscriptions.Chunk(RecipientBatchSize))
        {
            var ids = batch.Select(x => x.CustomerId).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            var idQuery = customerRepository.Table.Where(x => ids.Contains(x.Id));
            var customersById = (await customerRepository.ToListAsync(idQuery)).ToDictionary(x => x.Id);

            var emails = batch.Where(x => x.Email != null && !customersById.ContainsKey(x.CustomerId ?? ""))
                .Select(x => x.Email.ToLowerInvariant()).Distinct().ToList();
            var emailQuery = customerRepository.Table.Where(x => emails.Contains(x.Email!));
            //the database may compare e-mails regardless of case
            var customersByEmail = (await customerRepository.ToListAsync(emailQuery))
                .ToLookup(x => x.Email!, StringComparer.OrdinalIgnoreCase);

            foreach (var subscription in batch)
            {
                if (!customersById.TryGetValue(subscription.CustomerId ?? "", out var customer) &&
                    subscription.Email != null)
                {
                    var email = subscription.Email.ToLowerInvariant();
                    var matches = customersByEmail[email].Take(2).ToList();
                    if (matches.Count == 1)
                        customer = matches[0];
                    else if (matches.Count > 1)
                    {
                        //accounts of several stores can share an e-mail: the database picks, as for a single lookup
                        var query = customerRepository.Table.Where(x => x.Email == email);
                        customer = await customerRepository.FirstOrDefaultAsync(query);
                    }
                }

                yield return (subscription, customer);
            }
        }
    }

    /// <summary>
    ///     Sends a campaign to specified email
    /// </summary>
    /// <param name="campaign">Campaign</param>
    /// <param name="emailAccount">Email account</param>
    /// <param name="email">Email</param>
    /// <param name="currency">Currency the shopping cart prices are rendered in</param>
    /// <param name="taxDisplayType">Whether the shopping cart prices include tax</param>
    /// <param name="host">Store address used for the links in the email</param>
    public virtual async Task SendCampaign(Campaign campaign, EmailAccount emailAccount, string email,
        Currency currency, TaxDisplayType taxDisplayType, DomainHost host)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        ArgumentNullException.ThrowIfNull(emailAccount);

        var language = await languageService.GetLanguageById(campaign.LanguageId) ??
                       (await languageService.GetAllLanguages()).FirstOrDefault() ??
                       throw new GrandException("No language is configured to send the campaign in");

        var store = await storeService.GetStoreById(campaign.StoreId) ??
                    (await storeService.GetAllStores()).FirstOrDefault() ??
                    throw new GrandException("No store is configured to send the campaign from");

        var customer = customerRepository.Table.FirstOrDefault(x => x.Email == email.ToLowerInvariant());
        var (subject, body) = await campaignMessageRenderer.Render(campaign, new CampaignRecipient {
            Store = store, Language = language, EmailAccount = emailAccount, Host = host, Customer = customer,
            Currency = currency, TaxDisplayType = taxDisplayType
        });

        await emailSender.SendEmail(emailAccount, subject, body, emailAccount.Email, emailAccount.DisplayName, email,
            null);
    }

    private class CampaignCustomerHelp
    {
        public string? CustomerId { get; set; }
        public string? CustomerEmail { get; set; }
        //projected from NewsLetterSubscription.Email, which every subscription has
        public string Email { get; set; } = null!;
        public DateTime CreatedOnUtc { get; set; }
        public DateTime LastActivityDateUtc { get; set; }
        public DateTime? LastPurchaseDateUtc { get; set; }
        public bool HasShoppingCartItems { get; set; }
        public ICollection<string>? CustomerTags { get; set; }
        public ICollection<string>? NewsletterCategories { get; set; }
        public ICollection<string> CustomerGroups { get; set; } = new List<string>();
        public Guid NewsLetterSubscriptionGuid { get; set; }
    }
}