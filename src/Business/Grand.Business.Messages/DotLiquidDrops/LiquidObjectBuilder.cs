using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Inventory;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Business.Messages.Commands.Tokens;
using Grand.Domain.Blogs;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Knowledgebase;
using Grand.Domain.Localization;
using Grand.Domain.Messages;
using Grand.Domain.News;
using Grand.Domain.Orders;
using Grand.Domain.Shipping;
using Grand.Domain.Stores;
using Grand.Domain.Vendors;
using Grand.Mediator;

namespace Grand.Business.Messages.DotLiquidDrops;

public class LiquidObjectBuilder
{
    private readonly List<Func<LiquidObject, Task>> _chain;
    private readonly IMediator _mediator;
    private readonly LiquidObject _object;

    public LiquidObjectBuilder(IMediator mediator)
    {
        _object = new LiquidObject();
        _chain = new List<Func<LiquidObject, Task>>();
        _mediator = mediator;
    }

    public LiquidObjectBuilder(IMediator mediator, LiquidObject liquidObject)
    {
        _object = liquidObject;
        _chain = new List<Func<LiquidObject, Task>>();
        _mediator = mediator;
    }

    public LiquidObjectBuilder AddInventoryTokens(IEnumerable<ExpiringBatch> batches)
    {
        _chain.Add(liquidObject =>
        {
            liquidObject.Inventory = new LiquidInventory(batches);
            return Task.CompletedTask;
        });
        return this;
    }

    public LiquidObjectBuilder AddStoreTokens(Store store, Language language, EmailAccount emailAccount)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidStore = await _mediator.Send(new GetStoreTokensCommand
                { Store = store, Language = language, EmailAccount = emailAccount });
            liquidObject.Store = liquidStore;
            await _mediator.EntityTokensAdded(store, liquidStore, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddOrderTokens(Order order, Customer? customer, Store store, DomainHost host,
        OrderNote? orderNote = null, Vendor? vendor = null, double refundedAmount = 0)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidOrder = await _mediator.Send(new GetOrderTokensCommand {
                Order = order,
                Customer = customer,
                Vendor = vendor,
                Store = store,
                Host = host,
                OrderNote = orderNote,
                RefundedAmount = refundedAmount
            });
            liquidObject.Order = liquidOrder;
            await _mediator.EntityTokensAdded(order, liquidOrder, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddOrderApprovalTokens(OrderApproval approval, Customer buyer, Store store,
        DomainHost host, Language language, string? panelArea = null)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidOrderApproval = await _mediator.Send(new GetOrderApprovalTokensCommand {
                Approval = approval, Buyer = buyer, Store = store, Host = host, Language = language,
                PanelArea = panelArea
            });
            liquidObject.OrderApproval = liquidOrderApproval;
            await _mediator.EntityTokensAdded(approval, liquidOrderApproval, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddReservationTokens(OrderItem orderItem, Product product,
        ProductReservation reservation, Customer? customer, Store store, DomainHost host, Language language)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidReservation = await _mediator.Send(new GetReservationTokensCommand {
                OrderItem = orderItem, Product = product, Reservation = reservation, Customer = customer,
                Store = store, Host = host, Language = language
            });
            liquidObject.Reservation = liquidReservation;
            await _mediator.EntityTokensAdded(reservation, liquidReservation, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddRecurringPaymentTokens(RecurringPayment recurringPayment, Language language)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidRecurringPayment = await _mediator.Send(new GetRecurringPaymentTokensCommand {
                RecurringPayment = recurringPayment, Language = language
            });
            liquidObject.RecurringPayment = liquidRecurringPayment;
            await _mediator.EntityTokensAdded(recurringPayment, liquidRecurringPayment, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddShipmentTokens(Shipment shipment, Order order, Store store, DomainHost host,
        Language language)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidShipment = await _mediator.Send(new GetShipmentTokensCommand
                { Shipment = shipment, Order = order, Store = store, Host = host, Language = language });
            liquidObject.Shipment = liquidShipment;
            await _mediator.EntityTokensAdded(shipment, liquidShipment, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddMerchandiseReturnTokens(MerchandiseReturn merchandiseReturn, Store store,
        DomainHost host, Order order, Language language, MerchandiseReturnNote? merchandiseReturnNote = null,
        string? statusNote = null)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidMerchandiseReturn = await _mediator.Send(new GetMerchandiseReturnTokensCommand {
                Order = order, Language = language, MerchandiseReturn = merchandiseReturn,
                MerchandiseReturnNote = merchandiseReturnNote, Store = store, Host = host, StatusNote = statusNote
            });
            liquidObject.MerchandiseReturn = liquidMerchandiseReturn;
            await _mediator.EntityTokensAdded(merchandiseReturn, liquidMerchandiseReturn, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddGiftVoucherTokens(GiftVoucher giftVoucher, Language language)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidGiftCart = await _mediator.Send(new GetGiftVoucherTokensCommand
                { GiftVoucher = giftVoucher, Language = language });
            liquidObject.GiftVoucher = liquidGiftCart;
            await _mediator.EntityTokensAdded(giftVoucher, liquidGiftCart, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddCustomerTokens(Customer customer, Store store, DomainHost host, Language language,
        CustomerNote? customerNote = null)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidCustomer = new LiquidCustomer(customer, store, host, customerNote);
            liquidObject.Customer = liquidCustomer;

            await _mediator.EntityTokensAdded(customer, liquidCustomer, liquidObject);
            if (customerNote != null)
                await _mediator.EntityTokensAdded(customerNote, liquidCustomer, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddShoppingCartTokens(CalculationContext context, DomainHost host, Language language)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidShoppingCart = await _mediator.Send(new GetShoppingCartTokensCommand {
                Context = context,
                Host = host,
                Language = language
            });
            liquidObject.ShoppingCart = liquidShoppingCart;

            await _mediator.EntityTokensAdded(context.Customer, liquidShoppingCart, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddVendorTokens(Vendor vendor, Language language)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidVendor = await _mediator.Send(new GetVendorTokensCommand
                { Vendor = vendor, Language = language });
            liquidObject.Vendor = liquidVendor;
            await _mediator.EntityTokensAdded(vendor, liquidVendor, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddNewsLetterSubscriptionTokens(NewsLetterSubscription subscription, Store store,
        DomainHost host)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidNewsletterSubscription = new LiquidNewsLetterSubscription(subscription, store, host);
            liquidObject.NewsLetterSubscription = liquidNewsletterSubscription;
            await _mediator.EntityTokensAdded(subscription, liquidNewsletterSubscription, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddProductReviewTokens(Product product, ProductReview productReview)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidProductReview = new LiquidProductReview(product, productReview);
            liquidObject.ProductReview = liquidProductReview;
            await _mediator.EntityTokensAdded(productReview, liquidProductReview, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddVendorReviewTokens(Vendor vendor, VendorReview vendorReview)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidVendorReview = new LiquidVendorReview(vendor, vendorReview);
            liquidObject.VendorReview = liquidVendorReview;
            await _mediator.EntityTokensAdded(vendorReview, liquidVendorReview, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddBlogCommentTokens(BlogPost blogPost, BlogComment blogComment, Store store,
        DomainHost host, Language language)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidBlogComment = new LiquidBlogComment(blogComment, blogPost, store, host, language);
            liquidObject.BlogComment = liquidBlogComment;
            await _mediator.EntityTokensAdded(blogComment, liquidBlogComment, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddArticleCommentTokens(KnowledgebaseArticle article,
        KnowledgebaseArticleComment articleComment, Store store, DomainHost host, Language language)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidKnowledgebase = new LiquidKnowledgebase(article, articleComment, store, host, language);
            liquidObject.Knowledgebase = liquidKnowledgebase;
            await _mediator.EntityTokensAdded(articleComment, liquidKnowledgebase, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddNewsCommentTokens(NewsItem newsItem, NewsComment newsComment, Store store,
        DomainHost host, Language language)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidNewsComment = new LiquidNewsComment(newsItem, newsComment, store, host, language);
            liquidObject.NewsComment = liquidNewsComment;
            await _mediator.EntityTokensAdded(newsComment, liquidNewsComment, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddProductTokens(Product product, Language language, Store store, DomainHost host)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidProduct = new LiquidProduct(product, language, store, host);
            liquidObject.Product = liquidProduct;
            await _mediator.EntityTokensAdded(product, liquidProduct, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddAttributeCombinationTokens(Product product, ProductAttributeCombination combination,
        Language language, DomainHost host)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidAttributeCombination = await _mediator.Send(new GetAttributeCombinationTokensCommand
                { Product = product, Combination = combination, Language = language, Host = host });
            liquidObject.AttributeCombination = liquidAttributeCombination;
            await _mediator.EntityTokensAdded(combination, liquidAttributeCombination, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddOutOfStockTokens(Product product, OutOfStockSubscription subscription, Store store,
        DomainHost host, Language language)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidOutOfStockSubscription =
                new LiquidOutOfStockSubscription(product, subscription, store, host, language);
            liquidObject.OutOfStockSubscription = liquidOutOfStockSubscription;
            await _mediator.EntityTokensAdded(subscription, liquidOutOfStockSubscription, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddAuctionTokens(Product product, Bid bid)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidAuctions = await _mediator.Send(new GetAuctionTokensCommand { Product = product, Bid = bid });
            liquidObject.Auctions = liquidAuctions;
            await _mediator.EntityTokensAdded(bid, liquidAuctions, liquidObject);
        });
        return this;
    }

    public LiquidObjectBuilder AddGuestOrderLinkTokens(Order order, Store store, DomainHost host,
        string token)
    {
        _chain.Add(async liquidObject =>
        {
            liquidObject.GuestOrderLink = new LiquidGuestOrderLink(order, store, host, token);
            await Task.CompletedTask;
        });
        return this;
    }

    public LiquidObjectBuilder AddContractWithdrawalLinkTokens(Order order, Store store, DomainHost host,
        string token)
    {
        _chain.Add(async liquidObject =>
        {
            liquidObject.ContractWithdrawalLink = new LiquidContractWithdrawalLink(order, store, host, token);
            await Task.CompletedTask;
        });
        return this;
    }

    public LiquidObjectBuilder AddEmailAFriendTokens(string personalMessage, string customerEmail, string friendsEmail)
    {
        _chain.Add(async liquidObject =>
        {
            var liquidEmail = new LiquidEmailAFriend(personalMessage, customerEmail, friendsEmail);
            liquidObject.EmailAFriend = liquidEmail;
            await Task.CompletedTask;
        });
        return this;
    }

    public async Task<LiquidObject> BuildAsync()
    {
        foreach (var f in _chain) await f(_object);
        return _object;
    }
}