using Grand.Business.Checkout.Extensions;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Commands.Messages.Common;
using Grand.Business.Core.Events.Checkout.Orders;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Checkout.CheckoutAttributes;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Data;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Domain.Tax;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Diagnostics;
using Grand.SharedKernel;
using Grand.SharedKernel.Extensions;
using Grand.Mediator;
using Microsoft.Extensions.Logging;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class PlaceOrderCommandHandler : IRequestHandler<PlaceOrderCommand, PlaceOrderResult>
{
    private readonly IAffiliateService _affiliateService;
    private readonly IAuctionService _auctionService;
    private readonly ICheckoutAttributeFormatter _checkoutAttributeFormatter;
    private readonly ICountryService _countryService;
    private readonly ICurrencyService _currencyService;
    private readonly ICustomerService _customerService;
    private readonly IGiftVoucherService _giftVoucherService;
    private readonly IGroupService _groupService;
    private readonly IInventoryManageService _inventoryManageService;
    private readonly ILanguageService _languageService;
    private readonly ILogger<PlaceOrderCommandHandler> _logger;
    private readonly IMediator _mediator;
    private readonly IOrderApprovalService _orderApprovalService;
    private readonly IOrderPlacementService _orderPlacementService;
    private readonly ICheckoutClaimService _checkoutClaimService;
    private readonly IResourceLock _resourceLock;
    private readonly ITranslationService _translationService;
    private readonly ICatalogMessageProviderService _catalogMessageProviderService;
    private readonly IOrderService _orderService;
    private readonly OrderSettings _orderSettings;
    private readonly OidcLoginConfig _oidcLoginConfig;
    private readonly IOrderCalculationService _orderTotalCalculationService;
    private readonly IShoppingCartSubTotalService _shoppingCartSubTotalService;
    private readonly IShoppingCartShippingService _shoppingCartShippingService;
    private readonly IShoppingCartTaxService _shoppingCartTaxService;
    private readonly IPaymentService _paymentService;
    private readonly PaymentSettings _paymentSettings;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly IPaymentTransactionHistoryService _paymentTransactionHistoryService;
    private readonly IPricingService _pricingService;
    private readonly IProductAttributeFormatter _productAttributeFormatter;
    private readonly IProductReservationService _productReservationService;
    private readonly IProductService _productService;
    private readonly IRecurringPaymentService _recurringPaymentService;
    private readonly ISalesEmployeeService _salesEmployeeService;
    private readonly ShippingSettings _shippingSettings;
    private readonly ShoppingCartSettings _shoppingCartSettings;
    private readonly IShoppingCartValidator _shoppingCartValidator;
    private readonly ITaxService _taxService;
    private readonly TaxSettings _taxSettings;
    private readonly IVendorService _vendorService;

    public PlaceOrderCommandHandler(
        IOrderService orderService,
        ILanguageService languageService,
        IProductService productService,
        IInventoryManageService inventoryManageService,
        IPaymentService paymentService,
        IPaymentTransactionService paymentTransactionService,
        IPaymentTransactionHistoryService paymentTransactionHistoryService,
        ILogger<PlaceOrderCommandHandler> logger,
        IOrderCalculationService orderTotalCalculationService,
        IShoppingCartSubTotalService shoppingCartSubTotalService,
        IShoppingCartShippingService shoppingCartShippingService,
        IShoppingCartTaxService shoppingCartTaxService,
        IPricingService priceCalculationService,
        IProductAttributeFormatter productAttributeFormatter,
        IGiftVoucherService giftVoucherService,
        ICheckoutAttributeFormatter checkoutAttributeFormatter,
        ITaxService taxService,
        ICustomerService customerService,
        IGroupService groupService,
        ICatalogMessageProviderService catalogMessageProviderService,
        IVendorService vendorService,
        ISalesEmployeeService salesEmployeeService,
        ICurrencyService currencyService,
        IAffiliateService affiliateService,
        IMediator mediator,
        IProductReservationService productReservationService,
        IAuctionService auctionService,
        ICountryService countryService,
        IShoppingCartValidator shoppingCartValidator,
        IOrderApprovalService orderApprovalService,
        IOrderPlacementService orderPlacementService,
        ICheckoutClaimService checkoutClaimService,
        IResourceLock resourceLock,
        IRecurringPaymentService recurringPaymentService,
        ITranslationService translationService,
        ShippingSettings shippingSettings,
        ShoppingCartSettings shoppingCartSettings,
        PaymentSettings paymentSettings,
        OrderSettings orderSettings,
        OidcLoginConfig oidcLoginConfig,
        TaxSettings taxSettings)
    {
        _orderService = orderService;
        _languageService = languageService;
        _productService = productService;
        _inventoryManageService = inventoryManageService;
        _paymentService = paymentService;
        _paymentTransactionService = paymentTransactionService;
        _paymentTransactionHistoryService = paymentTransactionHistoryService;
        _logger = logger;
        _orderTotalCalculationService = orderTotalCalculationService;
        _shoppingCartSubTotalService = shoppingCartSubTotalService;
        _shoppingCartShippingService = shoppingCartShippingService;
        _shoppingCartTaxService = shoppingCartTaxService;
        _pricingService = priceCalculationService;
        _productAttributeFormatter = productAttributeFormatter;
        _giftVoucherService = giftVoucherService;
        _checkoutAttributeFormatter = checkoutAttributeFormatter;
        _taxService = taxService;
        _customerService = customerService;
        _groupService = groupService;
        _catalogMessageProviderService = catalogMessageProviderService;
        _vendorService = vendorService;
        _salesEmployeeService = salesEmployeeService;
        _currencyService = currencyService;
        _affiliateService = affiliateService;
        _mediator = mediator;
        _productReservationService = productReservationService;
        _auctionService = auctionService;
        _countryService = countryService;
        _shoppingCartValidator = shoppingCartValidator;
        _orderApprovalService = orderApprovalService;
        _orderPlacementService = orderPlacementService;
        _checkoutClaimService = checkoutClaimService;
        _resourceLock = resourceLock;
        _recurringPaymentService = recurringPaymentService;
        _translationService = translationService;
        _shippingSettings = shippingSettings;
        _shoppingCartSettings = shoppingCartSettings;
        _paymentSettings = paymentSettings;
        _orderSettings = orderSettings;
        _oidcLoginConfig = oidcLoginConfig;
        _taxSettings = taxSettings;
    }

    public async Task<PlaceOrderResult> Handle(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        var result = new PlaceOrderResult();
        try
        {
            ArgumentNullException.ThrowIfNull(command.Context);
            ArgumentNullException.ThrowIfNull(command.Language);
            ArgumentNullException.ThrowIfNull(command.Host);

            var customer = command.Context.Customer ?? throw new ArgumentException("Customer is not set");

            //two requests for one cart (a double submit, a script) would both find it full and each place an order.
            //Held until the cart is cleared, and the customer is read again under it
            IAsyncDisposable lockHandle;
            try
            {
                lockHandle = await _resourceLock.Acquire(await PlacementLockKeys(customer), cancellationToken);
            }
            catch (ResourceLockTimeoutException exc)
            {
                //another request of this buyer, or of the buyer's company, is still placing its order
                _logger.LogWarning(exc, "An order of the customer {CustomerId} was already being placed", customer.Id);
                result.AddError(_translationService.GetResource("Checkout.MinOrderPlacementInterval",
                    command.Language.Id));
                return result;
            }

            await using var placementLock = new PlacementLock(lockHandle, _logger);

            //prepare order details
            var details = await PreparePlaceOrderDetails(command);

            //event notification
            await _mediator.PlaceOrderDetailsEvent(result, details);

            //return if exist errors
            if (result.Errors.Any())
                return result;

            //the buyer's purchase order number is checked before any payment is taken; the chosen method decides
            //whether it is asked for
            var purchaseOrderNumberMode =
                _paymentService.LoadPaymentMethodBySystemName(details.PaymentMethodSystemName)?.PurchaseOrderNumberMode
                ?? PurchaseOrderNumberMode.Disabled;
            details.PurchaseOrderNumber = PurchaseOrderNumberRules.Normalize(command.PurchaseOrderNumber,
                purchaseOrderNumberMode);
            var purchaseOrderNumberError = PurchaseOrderNumberRules.Validate(details.PurchaseOrderNumber,
                purchaseOrderNumberMode);
            if (purchaseOrderNumberError != null)
            {
                result.AddError(_translationService.GetResource(purchaseOrderNumberError, command.Language.Id));
                return result;
            }

            //the rules are asked before any payment is taken: this answer is the authoritative one
            var evaluation = await _orderPlacementService.Evaluate(details.Cart, details.Context, command.Language,
                details.PaymentMethodSystemName, cancellationToken);
            if (evaluation.Decision == OrderPlacementDecision.Block)
            {
                foreach (var reason in evaluation.Reasons)
                    result.AddError(reason);
                return result;
            }

            //an order that needs an approval is placed awaiting it, with an allowed payment method only
            details.ApprovalRequired = evaluation.Decision == OrderPlacementDecision.RequireApproval;
            details.ApprovalReasons = evaluation.Reasons.ToList();
            details.ApprovalStoreDecides = evaluation.StoreDecides;
            //with nothing to pay the checkout skips the payment step and clears the method, so there is nothing to check
            if (details.ApprovalRequired && details.OrderTotal != 0 &&
                !_orderApprovalService.IsPaymentMethodAllowed(details.PaymentMethodSystemName))
            {
                result.AddError(_translationService.GetResource("Checkout.OrderApproval.PaymentMethodNotAllowed",
                    command.Language.Id));
                return result;
            }

            details.OrderId = UniqueIdentifier.New;
            //priced before anything is claimed: a limited discount or a single-use coupon claimed by this order would
            //no longer apply to its own items
            var orderItems = await PrepareOrderItems(details);

            #region Payment workflow

            var paymentTransaction = await PreparePaymentTransaction(details);

            //what the order spends is taken before the payment, so no payment is taken for what is already gone
            var orderCode = paymentTransaction.OrderCode ??
                            throw new GrandException("The order code was not prepared");
            var claim = await _checkoutClaimService.Claim(details, orderCode,
                orderItems.ToDictionary(x => x.ShoppingCartItem.Id, x => x.OrderItem.Id));
            if (!claim.Succeeded)
            {
                var changed = _translationService.GetResource(claim.Refusal ?? "ShoppingCart.ChangedDuringCheckout",
                    command.Language.Id);
                await _paymentTransactionService.SetError(paymentTransaction.Id, [changed]);
                result.AddError(changed);
                return result;
            }

            #endregion

            var orderInserted = false;
            try
            {
                var paymentResult = await ProcessPayment(details, paymentTransaction);
                if (paymentResult.Success)
                {
                    #region Save order details

                    Order? orderHeader = null;
                    try
                    {
                        orderHeader = PrepareOrderHeader(paymentTransaction, paymentResult, details);

                        //the payment is recorded before the order is written: if saving the order fails, the
                        //transaction still shows what the gateway did and is no longer taken for an abandoned checkout
                        await UpdatePaymentTransaction(paymentTransaction, orderHeader, paymentResult);

                        result.PlacedOrder = await SaveOrderDetails(details, orderHeader, orderItems);
                    }
                    catch (Exception exc)
                    {
                        if (orderHeader != null && await OrderSaved(details.OrderId))
                        {
                            //an order can be written and still end in an exception, thrown by a handler of its
                            //inserted event: it is placed all the same
                            _logger.LogError(exc, "Order {OrderNumber} ({OrderId}) was saved, but saving it ended with an error",
                                orderHeader.OrderNumber, orderHeader.Id);
                            result.PlacedOrder = orderHeader;
                        }
                        else if (PaymentTaken(details, paymentResult))
                        {
                            //the buyer's money is taken and the order is not saved: the store has to settle it by hand
                            await RecordPaidWithoutOrder(paymentTransaction, paymentResult, exc);
                            result.AddError(PaidWithoutOrderMessage(paymentTransaction, command.Language));
                            return result;
                        }
                        else
                        {
                            throw;
                        }
                    }

                    //from here on what was claimed belongs to the order, and a failed step is only logged: an order
                    //reported as failed would be placed again
                    orderInserted = true;
                    var order = result.PlacedOrder;
                    GrandDiagnostics.OrderPlaced(order.StoreId, order.PaymentMethodSystemName);
                    await CompleteOrderDetails(details, order);
                    //the cart is cleared, so a request waiting for the same cart now finds it empty
                    await placementLock.DisposeAsync();
                    //before the provider's post-process step, which starts the gateway's schedule for it: without the
                    //record the buyer is not sent to the gateway, which would charge once and never again
                    if (!details.IsRecurring || await TryInsertRecurringPayment(order, details.Customer.Id))
                        result.PaymentTransaction = paymentTransaction;

                    #endregion

                    #region Events & notes

                    await Guard(order, "notifications", () => _mediator.Send(new OrderNotificationCommand {
                        Order = order,
                        Customer = details.Customer,
                        OriginalCustomerIfImpersonated = command.OriginalCustomerIfImpersonated,
                        Host = command.Host,
                        NotifyStoreOwnerAndVendors = !details.ApprovalRequired
                    }, cancellationToken));

                    //check order status
                    await Guard(order, "order status check",
                        () => _mediator.Send(new CheckOrderStatusCommand { Order = order }, cancellationToken));

                    //raise event       
                    await Guard(order, "order placed event", () => _mediator.Publish(new OrderPlacedEvent(order) {
                        ApprovalReasons = details.ApprovalReasons.ToList(),
                        ApprovalStoreDecides = details.ApprovalStoreDecides
                    }, cancellationToken));

                    //an order awaiting approval is processed as paid once it is approved (store owner and vendors hear of it then)
                    if (!details.ApprovalRequired && order.PaymentStatusId == PaymentStatus.Paid)
                        await Guard(order, "paid processing",
                            () => _mediator.Send(new ProcessOrderPaidCommand { Order = order }, cancellationToken));

                    #endregion
                }
                else
                {
                    await _paymentTransactionService.SetError(paymentTransaction.Id, paymentResult.Errors.ToList());
                    foreach (var paymentError in paymentResult.Errors)
                        result.AddError(paymentError);
                }
            }
            finally
            {
                try
                {
                    //without an inserted order nothing holds what was claimed; an order can be written and still end
                    //in an exception, thrown by a handler of its inserted event
                    if (!orderInserted && await _orderService.GetOrderById(details.OrderId) == null)
                    {
                        await _checkoutClaimService.Release(claim);
                        await DeleteGiftVouchers(orderItems);
                    }
                }
                catch (Exception exc)
                {
                    //a failed release must not replace what the customer is told
                    _logger.LogError(exc, "Could not release what the checkout {OrderCode} claimed", orderCode);
                }
            }
        }
        catch (Exception exc)
        {
            _logger.LogError(exc, exc.Message);
            result.AddError(exc.Message);
        }

        #region Process errors

        var error = "";
        for (var i = 0; i < result.Errors.Count; i++)
        {
            error += $"Error {i + 1}: {result.Errors[i]}";
            if (i != result.Errors.Count - 1)
                error += ". ";
        }

        if (string.IsNullOrEmpty(error)) return result;
        //log it
        _logger.LogError("Error while placing order. {Error}", error);

        #endregion

        return result;
    }

    //the buyers of a company share its credit limit: they are serialized as a whole, so they do not all read what it
    //owes before any of their orders is saved. Other buyers of a company share nothing at checkout
    private async Task<string[]> PlacementLockKeys(Customer customer)
    {
        var customerKey = $"PlaceOrder:{customer.Id}";
        if (string.IsNullOrEmpty(customer.OwnerId))
            return [customerKey];

        var owner = await _customerService.GetCustomerById(customer.OwnerId);
        return owner is { CreditLimit: not null } ? [customerKey, $"PlaceOrder:{customer.OwnerId}"] : [customerKey];
    }

    //lets go of the placement lock once; a failed release is only logged, as the order it guarded may already be placed
    private sealed class PlacementLock(IAsyncDisposable handle, ILogger logger) : IAsyncDisposable
    {
        private IAsyncDisposable? _handle = handle;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _handle, null) is not { } held)
                return;
            try
            {
                await held.DisposeAsync();
            }
            catch (Exception exc)
            {
                logger.LogError(exc, "Could not release the order placement lock");
            }
        }
    }

    //a failed follow-up step must not make a saved order look failed
    private async Task Guard(Order order, string step, Func<Task> run)
    {
        try
        {
            await run();
        }
        catch (Exception exc)
        {
            _logger.LogError(exc, "Order {OrderNumber} ({OrderId}): {Step} failed after the order was saved",
                order.OrderNumber, order.Id, step);
        }
    }

    private async Task<bool> TryInsertRecurringPayment(Order order, string customerId)
    {
        try
        {
            await _recurringPaymentService.InsertRecurringPayment(new RecurringPayment {
                StoreId = order.StoreId,
                CustomerId = customerId,
                InitialOrderId = order.Id,
                PaymentMethodSystemName = order.PaymentMethodSystemName,
                CycleLength = order.RecurringCycleLength,
                CyclePeriodId = order.RecurringCyclePeriodId,
                TotalCycles = order.RecurringTotalCycles,
                Status = RecurringPaymentStatus.Pending
            });
            return true;
        }
        catch (Exception exc)
        {
            _logger.LogCritical(exc,
                "Order {OrderNumber} ({OrderId}) was placed, but its recurring payment could not be saved: the store has to settle it by hand",
                order.OrderNumber, order.Id);
            return false;
        }
    }

    protected virtual async Task<ProcessPaymentResult> ProcessPayment(PlaceOrderContainer details,
        PaymentTransaction paymentTransaction)
    {
        //process payment
        ProcessPaymentResult processPaymentResult;
        //skip payment workflow if order total equals zero
        var skipPaymentWorkflow = details.OrderTotal == 0;
        if (!skipPaymentWorkflow)
        {
            var paymentMethod = _paymentService.LoadPaymentMethodBySystemName(details.PaymentMethodSystemName);
            if (paymentMethod == null)
                throw new GrandException("Payment method couldn't be loaded");

            //ensure that payment method is active
            if (!paymentMethod.IsPaymentMethodActive(_paymentSettings))
                throw new GrandException("Payment method is not active");

            //standard cart
            try
            {
                processPaymentResult = await _paymentService.ProcessPayment(paymentTransaction);
            }
            catch
            {
                GrandDiagnostics.PaymentFailed(details.Store.Id, details.PaymentMethodSystemName);
                throw;
            }

            if (processPaymentResult is { Success: false })
                GrandDiagnostics.PaymentFailed(details.Store.Id, details.PaymentMethodSystemName);
        }
        else
        {
            //payment is not required
            processPaymentResult = new ProcessPaymentResult {
                NewPaymentTransactionStatus = TransactionStatus.Paid
            };
        }

        if (processPaymentResult == null)
            throw new GrandException("processPaymentResult is not available");

        return processPaymentResult;
    }

    protected virtual async Task<PaymentTransaction> PreparePaymentTransaction(PlaceOrderContainer details)
    {
        var update = false;
        var paymentTransaction = new PaymentTransaction();
        var paymentTransactionId =
            details.Customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.PaymentTransaction,
                details.Store.Id);
        if (!string.IsNullOrEmpty(paymentTransactionId))
        {
            paymentTransaction = await _paymentTransactionService.GetById(paymentTransactionId);
            //only a transaction no payment was taken on is taken again; one that was paid, authorized, voided or
            //refunded keeps its record, and the checkout gets a new one
            if (paymentTransaction is { TransactionStatus: TransactionStatus.Pending, PaidAmount: 0 })
                update = true;
            else
                paymentTransaction = new PaymentTransaction();
        }

        paymentTransaction.TransactionStatus = TransactionStatus.Pending;
        paymentTransaction.IPAddress = details.Customer.LastIpAddress;
        paymentTransaction.OrderCode = string.IsNullOrEmpty(paymentTransaction.OrderCode)
            ? await _mediator.Send(new PrepareOrderCodeCommand())
            : paymentTransaction.OrderCode;
        paymentTransaction.OrderGuid =
            paymentTransaction.OrderGuid == Guid.Empty ? Guid.NewGuid() : paymentTransaction.OrderGuid;
        paymentTransaction.PaymentMethodSystemName = details.PaymentMethodSystemName;
        paymentTransaction.StoreId = details.Store.Id;
        paymentTransaction.CustomerId = details.Customer.Id;
        paymentTransaction.TransactionAmount = details.OrderTotal;
        paymentTransaction.CurrencyRate = details.CurrencyRate;
        paymentTransaction.CurrencyCode = details.Currency.CurrencyCode;
        paymentTransaction.CustomerEmail = details.Customer.BillingAddress?.Email;
        paymentTransaction.Temp = true;

        if (update)
            await _paymentTransactionService.UpdatePaymentTransaction(paymentTransaction);
        else
            await _paymentTransactionService.InsertPaymentTransaction(paymentTransaction);

        return paymentTransaction;
    }

    //a free order is marked as paid with no money taken
    private static bool PaymentTaken(PlaceOrderContainer details, ProcessPaymentResult paymentResult)
    {
        return details.OrderTotal > 0 &&
               (paymentResult.PaidAmount > 0 ||
                paymentResult.NewPaymentTransactionStatus is TransactionStatus.Paid or TransactionStatus.Authorized);
    }

    private async Task<bool> OrderSaved(string? orderId)
    {
        try
        {
            return await _orderService.GetOrderById(orderId) != null;
        }
        catch (Exception exc)
        {
            //with the database unreachable the order is taken as not saved, so the customer is told to contact the store
            _logger.LogError(exc, "Could not check whether the order {OrderId} was saved", orderId);
            return false;
        }
    }

    private async Task RecordPaidWithoutOrder(PaymentTransaction paymentTransaction,
        ProcessPaymentResult paymentResult, Exception exception)
    {
        _logger.LogCritical(exception,
            "The payment transaction {PaymentTransactionId} (order code {OrderCode}) was paid, but the order could not be saved",
            paymentTransaction.Id, paymentTransaction.OrderCode);
        try
        {
            //the payment is written with the error: a transaction left pending would be taken and charged again
            paymentTransaction.PaidAmount = paymentResult.PaidAmount;
            paymentTransaction.TransactionStatus = paymentResult.NewPaymentTransactionStatus;
            paymentTransaction.Temp = false;
            paymentTransaction.Errors = [exception.Message];
            await _paymentTransactionService.UpdatePaymentTransaction(paymentTransaction);
        }
        catch (Exception exc)
        {
            //the critical entry above is what the store owner settles it from
            _logger.LogError(exc, "Could not record the error on the payment transaction {PaymentTransactionId}",
                paymentTransaction.Id);
        }
    }

    private string PaidWithoutOrderMessage(PaymentTransaction paymentTransaction, Language language)
    {
        return string.Format(_translationService.GetResource("Checkout.PaidWithoutOrder", language.Id),
            paymentTransaction.OrderCode);
    }

    private async Task UpdatePaymentTransaction(PaymentTransaction paymentTransaction, Order order,
        ProcessPaymentResult processPaymentResult)
    {
        paymentTransaction.TransactionAmount = order.OrderTotal;
        paymentTransaction.PaidAmount = order.PaidAmount;
        paymentTransaction.Temp = false;
        paymentTransaction.TransactionStatus = processPaymentResult.NewPaymentTransactionStatus;
        paymentTransaction.Errors.Clear();
        await _paymentTransactionService.UpdatePaymentTransaction(paymentTransaction);

        //what the payment method did at checkout, kept off the order notes; a pending payment is recorded once it
        //is paid
        if (paymentTransaction.PaidAmount > 0)
            await _paymentTransactionHistoryService.Record(paymentTransaction, null,
                PaymentTransactionEntryType.Payment, paymentTransaction.PaidAmount,
                paymentTransaction.PaymentMethodSystemName);
        else if (paymentTransaction.TransactionStatus == TransactionStatus.Authorized)
            await _paymentTransactionHistoryService.Record(paymentTransaction, null,
                PaymentTransactionEntryType.Authorization, paymentTransaction.TransactionAmount,
                paymentTransaction.PaymentMethodSystemName);
    }

    private async Task<double?> PrepareCommissionRate(Product product, PlaceOrderContainer details)
    {
        var commissionRate = default(double?);
        if (!string.IsNullOrEmpty(product.VendorId))
        {
            var vendor = await _vendorService.GetVendorById(product.VendorId);
            if (vendor is { Commission: not null })
                commissionRate = vendor.Commission.Value;
        }

        if (commissionRate.HasValue) return commissionRate;
        if (string.IsNullOrEmpty(details.Customer.SeId)) return null;
        var salesEmployee = await _salesEmployeeService.GetSalesEmployeeById(details.Customer.SeId);
        if (salesEmployee is { Active: true, Commission: not null })
            commissionRate = salesEmployee.Commission.Value;

        return commissionRate;
    }

    /// <summary>
    ///     Gets shopping cart item weight (of one item)
    /// </summary>
    /// <param name="shoppingCartItem">Shopping cart item</param>
    /// <returns>Shopping cart item weight</returns>
    private async Task<double> GetShoppingCartItemWeight(ShoppingCartItem shoppingCartItem)
    {
        ArgumentNullException.ThrowIfNull(shoppingCartItem);

        var product = await _productService.GetProductById(shoppingCartItem.ProductId);
        if (product == null)
            return 0;

        //attribute weight
        double attributesTotalWeight = 0;
        if (shoppingCartItem.Attributes != null && shoppingCartItem.Attributes.Any())
        {
            var attributeValues = product.ParseProductAttributeValues(shoppingCartItem.Attributes);
            foreach (var attributeValue in attributeValues)
                switch (attributeValue.AttributeValueTypeId)
                {
                    case AttributeValueType.Simple:
                        {
                            //simple attribute
                            attributesTotalWeight += attributeValue.WeightAdjustment;
                        }
                        break;
                    case AttributeValueType.AssociatedToProduct:
                        {
                            //bundled product
                            var associatedProduct =
                                await _productService.GetProductById(attributeValue.AssociatedProductId);
                            if (associatedProduct is { IsShipEnabled: true })
                                attributesTotalWeight += associatedProduct.Weight * attributeValue.Quantity;
                        }
                        break;
                }
        }

        var weight = product.Weight + attributesTotalWeight;
        return weight;
    }

    protected virtual async Task<PlaceOrderContainer> PreparePlaceOrderDetails(PlaceOrderCommand command)
    {
        //read again under the placement lock: the customer of the request may have been loaded before an earlier
        //request for the same cart placed its order, cleared the cart and reset the checkout data
        var customer = await _customerService.GetCustomerById(command.Context.Customer.Id) ??
                       throw new ArgumentException("Customer is not set");
        var details = new PlaceOrderContainer {
            Context = command.Context with { Customer = customer },
            Customer = customer,
            Store = command.Context.Store,
            WorkingLanguage = command.Language,
            Host = command.Host
        };

        //check whether customer is guest
        if (await _groupService.IsGuest(details.Customer) && !_orderSettings.AnonymousCheckoutAllowed(_oidcLoginConfig))
            throw new GrandException("Anonymous checkout is not allowed");

        //billing address
        var billingAddress = details.Customer.BillingAddress ??
                             throw new GrandException("Billing address is not provided");

        if (!CommonHelper.IsValidEmail(billingAddress.Email))
            throw new GrandException("Email is not valid");

        //affiliate
        if (!string.IsNullOrEmpty(details.Customer.AffiliateId))
        {
            var affiliate = await _affiliateService.GetAffiliateById(details.Customer.AffiliateId);
            if (affiliate is { Active: true })
                details.AffiliateId = affiliate.Id;
        }

        //customer currency
        var currencyTmp = await _currencyService.GetCurrencyById(
            details.Customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.CurrencyId,
                details.Store.Id));
        var customerCurrency = currencyTmp is { Published: true } ? currencyTmp : details.Context.Currency;
        details.Currency = customerCurrency;
        var primaryStoreCurrency = await _currencyService.GetPrimaryStoreCurrency() ??
                                   throw new GrandException("The primary store currency is not set");
        var currencyRate = customerCurrency.Rate / primaryStoreCurrency.Rate;
        //rounding a very small rate to 6 decimals would store 0, which order reports cannot divide by
        var roundedCurrencyRate = Math.Round(currencyRate, 6);
        details.CurrencyRate = roundedCurrencyRate > 0 ? roundedCurrencyRate : currencyRate;
        details.PrimaryCurrencyCode = primaryStoreCurrency.CurrencyCode;

        //customer language
        var language = await _languageService.GetLanguageById(
            details.Customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.LanguageId,
                details.Store.Id));
        details.Language = language is { Published: true } ? language : command.Language;

        details.BillingAddress = billingAddress;
        if (!string.IsNullOrEmpty(billingAddress.CountryId))
        {
            var country = await _countryService.GetCountryById(billingAddress.CountryId);
            if (country is { AllowsBilling: false })
                throw new GrandException($"Country '{country.Name}' is not allowed for billing");
        }

        //checkout attributes
        details.CheckoutAttributes =
            details.Customer.GetUserFieldFromEntity<List<CustomAttribute>>(SystemCustomerFieldNames.CheckoutAttributes,
                details.Store.Id) ?? [];
        details.CheckoutAttributeDescription =
            await _checkoutAttributeFormatter.FormatAttributes(details.CheckoutAttributes, details.Context,
                details.WorkingLanguage, details.Host);

        //load and validate customer shopping cart
        details.Cart = details.Customer.ShoppingCartItems
            .Where(sci => sci.ShoppingCartTypeId is ShoppingCartType.ShoppingCart or ShoppingCartType.Auctions)
            .LimitPerStore(_shoppingCartSettings.SharedCartBetweenStores, details.Store.Id)
            .ToList();

        if (!details.Cart.Any())
            throw new GrandException("Cart is empty");

        //validate the entire shopping cart
        var warnings =
            await _shoppingCartValidator.GetShoppingCartWarnings(details.Cart, details.CheckoutAttributes, details.Context,
                details.WorkingLanguage, true, true);
        if (warnings.Any()) throw new GrandException(string.Join(", ", warnings));

        //validate individual cart items
        foreach (var sci in details.Cart)
        {
            var product = await _productService.GetProductById(sci.ProductId) ??
                          throw new GrandException($"The product {sci.ProductId} of the cart does not exist");
            var sciWarnings = await _shoppingCartValidator.GetShoppingCartItemWarnings(details.Customer, sci, product,
                new ShoppingCartValidatorOptions(), details.WorkingLanguage);
            if (sciWarnings.Any())
            {
                var warningsSb = new StringBuilder();
                foreach (var warning in sciWarnings)
                {
                    warningsSb.Append(warning);
                    warningsSb.Append(';');
                }

                throw new GrandException(warningsSb.ToString());
            }

            if (!product.IsRecurring) continue;
            details.IsRecurring = true;
            details.RecurringCycleLength = product.RecurringCycleLength;
            details.RecurringCyclePeriodId = product.RecurringCyclePeriodId;
            details.RecurringTotalCycles = product.RecurringTotalCycles;
        }

        //tax display type
        if (_taxSettings.AllowCustomersToSelectTaxDisplayType)
            details.TaxDisplayType =
                (TaxDisplayType)details.Customer.GetUserFieldFromEntity<int>(SystemCustomerFieldNames.TaxDisplayTypeId,
                    details.Store.Id);
        else
            details.TaxDisplayType = _taxSettings.TaxDisplayType;

        //sub total
        //sub total (incl tax)
        var shoppingCartSubTotal = await _shoppingCartSubTotalService.GetShoppingCartSubTotal(details.Cart, details.Context, true);
        var orderSubTotalDiscountAmount = shoppingCartSubTotal.DiscountAmount;
        var orderSubTotalAppliedDiscounts = shoppingCartSubTotal.AppliedDiscounts;
        var subTotalWithoutDiscountBase = shoppingCartSubTotal.SubTotalWithoutDiscount;

        details.OrderSubTotalInclTax = subTotalWithoutDiscountBase;
        details.OrderSubTotalDiscountInclTax = orderSubTotalDiscountAmount;

        foreach (var disc in orderSubTotalAppliedDiscounts.Where(disc =>
                     details.AppliedDiscounts.All(x => x.DiscountId != disc.DiscountId)))
            details.AppliedDiscounts.Add(disc);

        //sub total (excl tax)
        shoppingCartSubTotal = await _shoppingCartSubTotalService.GetShoppingCartSubTotal(details.Cart, details.Context, false);
        orderSubTotalDiscountAmount = shoppingCartSubTotal.DiscountAmount;
        subTotalWithoutDiscountBase = shoppingCartSubTotal.SubTotalWithoutDiscount;

        details.OrderSubTotalExclTax = subTotalWithoutDiscountBase;
        details.OrderSubTotalDiscountExclTax = orderSubTotalDiscountAmount;

        //shipping info
        var shoppingCartRequiresShipping = details.Cart.RequiresShipping();

        if (shoppingCartRequiresShipping)
        {
            var pickupPoint =
                details.Customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.SelectedPickupPoint,
                    details.Store.Id);
            if (_shippingSettings.AllowPickUpInStore && pickupPoint != null)
            {
                details.PickUpInStore = true;
                details.PickupPoint = await _mediator.Send(new GetPickupPointById { Id = pickupPoint });
            }
            else
            {
                if (details.Customer.ShippingAddress == null)
                    throw new GrandException("Shipping address is not provided");

                if (!CommonHelper.IsValidEmail(details.Customer.ShippingAddress.Email))
                    throw new GrandException("Email is not valid");

                //clone shipping address
                details.ShippingAddress = details.Customer.ShippingAddress;
                if (!string.IsNullOrEmpty(details.ShippingAddress.CountryId))
                {
                    var country = await _countryService.GetCountryById(details.ShippingAddress.CountryId);
                    if (country is { AllowsShipping: false })
                        throw new GrandException($"Country '{country.Name}' is not allowed for shipping");
                }
            }

            var shippingOption =
                details.Customer.GetUserFieldFromEntity<ShippingOption>(SystemCustomerFieldNames.SelectedShippingOption,
                    details.Store.Id);
            if (shippingOption != null)
            {
                details.ShippingMethodName = shippingOption.Name;
                details.ShippingRateProviderSystemName = shippingOption.ShippingRateProviderSystemName;
            }
        }

        details.ShippingStatus = shoppingCartRequiresShipping
            ? ShippingStatus.Pending
            : ShippingStatus.ShippingNotRequired;

        //shipping total

        var shippingTotalInclTax =
            await _shoppingCartShippingService.GetShoppingCartShippingTotal(details.Cart, details.Context, true);
        var orderShippingTotalInclTax = shippingTotalInclTax.ShippingTotal;
        var orderShippingTotalExclTax =
            (await _shoppingCartShippingService.GetShoppingCartShippingTotal(details.Cart, details.Context, false))
            .ShippingTotal;
        if (!orderShippingTotalInclTax.HasValue || !orderShippingTotalExclTax.HasValue)
            throw new GrandException("Shipping total couldn't be calculated");

        foreach (var disc in shippingTotalInclTax.AppliedDiscounts.Where(disc =>
                     details.AppliedDiscounts.All(x => x.DiscountId != disc.DiscountId)))
            details.AppliedDiscounts.Add(disc);
        details.OrderShippingTotalInclTax = orderShippingTotalInclTax.Value;
        details.OrderShippingTotalExclTax = orderShippingTotalExclTax.Value;

        //payment 
        var paymentMethodSystemName =
            details.Customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.SelectedPaymentMethod,
                details.Store.Id);
        details.PaymentMethodSystemName = paymentMethodSystemName;
        var paymentAdditionalFee =
            await _paymentService.GetAdditionalHandlingFee(details.Cart, paymentMethodSystemName);
        details.PaymentAdditionalFeeInclTax =
            (await _taxService.GetPaymentMethodAdditionalFee(paymentAdditionalFee, true, details.Customer, details.Store))
            .paymentPrice;
        details.PaymentAdditionalFeeExclTax =
            (await _taxService.GetPaymentMethodAdditionalFee(paymentAdditionalFee, false, details.Customer, details.Store))
            .paymentPrice;

        //tax total
        //tax amount
        var taxTotal = await _shoppingCartTaxService.GetTaxTotal(details.Cart, details.Context);
        details.OrderTaxTotal = taxTotal.TaxTotal;

        //tax rates
        foreach (var kvp in taxTotal.TaxRates)
            details.Taxes.Add(new OrderTax {
                Percent = Math.Round(kvp.Key, 2),
                Amount = kvp.Value
            });

        //order total (and applied discounts, gift vouchers, loyalty points)
        var orderTotal = await _orderTotalCalculationService.GetShoppingCartTotal(details.Cart, details.Context);
        if (!orderTotal.Total.HasValue)
            throw new GrandException("Order total couldn't be calculated");

        details.OrderDiscountAmount = orderTotal.DiscountAmount;
        details.RedeemedLoyaltyPoints = orderTotal.RedeemedLoyaltyPoints;
        details.RedeemedLoyaltyPointsAmount = orderTotal.RedeemedLoyaltyPointsAmount;
        details.AppliedGiftVouchers = orderTotal.AppliedGiftVouchers;
        details.OrderTotal = orderTotal.Total.Value;

        //discount history
        foreach (var disc in orderTotal.AppliedDiscounts.Where(disc =>
                     details.AppliedDiscounts.All(x => x.DiscountId != disc.DiscountId)))
            details.AppliedDiscounts.Add(disc);

        return details;
    }

    /// <summary>
    ///     A cart line priced as an order item
    /// </summary>
    protected record PreparedOrderItem(ShoppingCartItem ShoppingCartItem, Product Product, OrderItem OrderItem);

    protected virtual async Task<IList<PreparedOrderItem>> PrepareOrderItems(PlaceOrderContainer details)
    {
        var orderItems = new List<PreparedOrderItem>();
        foreach (var sc in details.Cart)
        {
            var product = await _productService.GetProductById(sc.ProductId) ??
                          throw new GrandException($"The product {sc.ProductId} of the cart does not exist");
            orderItems.Add(new PreparedOrderItem(sc, product, await PrepareOrderItem(sc, product, details)));
        }

        return orderItems;
    }

    protected virtual async Task<OrderItem> PrepareOrderItem(ShoppingCartItem sc, Product product,
        PlaceOrderContainer details)
    {
        var scUnitPrice = (await _pricingService.GetUnitPrice(sc, product,
            details.Customer, details.Store,
            details.Context.Currency)).unitprice;
        var scUnitPriceWithoutDisc = (await _pricingService.GetUnitPrice(sc, product,
            details.Customer, details.Store,
            details.Context.Currency, false)).unitprice;

        var (scSubTotal, discountAmount, scDiscounts) = await _pricingService.GetSubTotal(sc, product,
            details.Customer, details.Store,
            details.Context.Currency);

        var prices = await _taxService.GetTaxProductPrice(product, details.Customer,
            details.Store, scUnitPrice,
            scUnitPriceWithoutDisc, sc.Quantity, scSubTotal, discountAmount, _taxSettings.PricesIncludeTax);
        var scUnitPriceWithoutDiscInclTax = prices.UnitPriceWithoutDiscInclTax;
        var scUnitPriceWithoutDiscExclTax = prices.UnitPriceWithoutDiscExclTax;
        var scUnitPriceInclTax = prices.UnitPriceInclTax;
        var scUnitPriceExclTax = prices.UnitPriceExclTax;
        var scSubTotalInclTax = prices.SubTotalInclTax;
        var scSubTotalExclTax = prices.SubTotalExclTax;
        var discountAmountInclTax = prices.DiscountAmountInclTax;
        var discountAmountExclTax = prices.DiscountAmountExclTax;

        foreach (var disc in scDiscounts.Where(disc =>
                     details.AppliedDiscounts.All(x => x.DiscountId != disc.DiscountId)))
            details.AppliedDiscounts.Add(disc);
        var attributeDescription =
            await _productAttributeFormatter.FormatAttributes(product, sc.Attributes, details.Context,
                details.WorkingLanguage, details.Host);
        var itemWeight = await GetShoppingCartItemWeight(sc);
        var warehouseId = OrderItemWarehouse.Resolve(sc, product, details.Store.DefaultWarehouseId);

        var commissionRate = await PrepareCommissionRate(product, details);
        var commission = commissionRate.HasValue ? Math.Round(commissionRate.Value * scSubTotal / 100, 2) : 0;

        //save order item
        var orderItem = new OrderItem {
            OrderItemGuid = Guid.NewGuid(),
            ProductId = sc.ProductId,
            Sku = product.FormatSku(sc.Attributes),
            VendorId = product.VendorId,
            WarehouseId = warehouseId,
            SeId = details.Customer.SeId,
            TaxRate = Math.Round(prices.TaxRate, 2),
            UnitPriceWithoutDiscInclTax = Math.Round(scUnitPriceWithoutDiscInclTax, 6),
            UnitPriceWithoutDiscExclTax = Math.Round(scUnitPriceWithoutDiscExclTax, 6),
            UnitPriceInclTax = Math.Round(scUnitPriceInclTax, 6),
            UnitPriceExclTax = Math.Round(scUnitPriceExclTax, 6),
            PriceInclTax = Math.Round(scSubTotalInclTax, 6),
            PriceExclTax = Math.Round(scSubTotalExclTax, 6),
            OriginalProductCost = await _pricingService.GetProductCost(product, sc.Attributes),
            AttributeDescription = attributeDescription,
            Attributes = sc.Attributes,
            Quantity = sc.Quantity,
            OpenQty = sc.Quantity,
            IsShipEnabled = product.IsShipEnabled,
            DiscountAmountInclTax = Math.Round(discountAmountInclTax, 6),
            DiscountAmountExclTax = Math.Round(discountAmountExclTax, 6),
            DownloadCount = 0,
            IsDownloadActivated = false,
            LicenseDownloadId = "",
            ItemWeight = itemWeight,
            RentalStartDateUtc = sc.RentalStartDateUtc,
            RentalEndDateUtc = sc.RentalEndDateUtc,
            CreatedOnUtc = DateTime.UtcNow,
            Commission = commission,
            cId = sc.cId
        };

        var reservationInfo = await ReservationInfo(sc, product);

        if (string.IsNullOrEmpty(reservationInfo)) return orderItem;
        if (!string.IsNullOrEmpty(orderItem.AttributeDescription))
            orderItem.AttributeDescription += "<br>" + reservationInfo;
        else
            orderItem.AttributeDescription = reservationInfo;
        return orderItem;
    }

    private async Task<string?> ReservationInfo(ShoppingCartItem sc, Product product)
    {
        if (product.ProductTypeId != ProductType.Reservation)
            return "";

        //as the cart shows the dates: in the store's time, in the reservation date format
        var storeTimeZone = await _productReservationService.GetTimeZone(product);
        return sc.FormatReservationInfo(storeTimeZone, _shoppingCartSettings.ReservationDateFormat);
    }

    protected virtual async Task GenerateGiftVoucher(PlaceOrderContainer details, ShoppingCartItem sc, Order order,
        OrderItem orderItem, Product product)
    {
        GiftVoucherExtensions.GetGiftVoucherAttribute(sc.Attributes,
            out var giftVoucherRecipientName, out var giftVoucherRecipientEmail,
            out var giftVoucherSenderName, out var giftVoucherSenderEmail, out var giftVoucherMessage);

        for (var i = 0; i < sc.Quantity; i++)
        {
            var amount = orderItem.UnitPriceInclTax;
            if (product.OverGiftAmount.HasValue)
                amount = await _currencyService.ConvertFromPrimaryStoreCurrency(product.OverGiftAmount.Value,
                    details.Currency);

            var gc = new GiftVoucher {
                GiftVoucherTypeId = product.GiftVoucherTypeId,
                PurchasedWithOrderItem = orderItem,
                Amount = amount,
                CurrencyCode = order.CustomerCurrencyCode,
                IsGiftVoucherActivated = false,
                Code = _giftVoucherService.GenerateGiftVoucherCode(),
                RecipientName = giftVoucherRecipientName,
                RecipientEmail = giftVoucherRecipientEmail,
                SenderName = giftVoucherSenderName,
                SenderEmail = giftVoucherSenderEmail,
                Message = giftVoucherMessage,
                IsRecipientNotified = false,
                StoreId = _orderSettings.GiftVouchers_Assign_StoreId ? details.Store.Id : string.Empty
            };
            await _giftVoucherService.InsertGiftVoucher(gc);
        }
    }

    //the vouchers are written with the order items, before the order: without it nothing would ever activate them
    private async Task DeleteGiftVouchers(IList<PreparedOrderItem> orderItems)
    {
        foreach (var (_, _, orderItem) in orderItems.Where(x => x.Product is { IsGiftVoucher: true }))
        {
            var giftVouchers = await _giftVoucherService.GetGiftVouchersByPurchasedWithOrderItemId(orderItem.Id);
            foreach (var giftVoucher in giftVouchers)
                await _giftVoucherService.DeleteGiftVoucher(giftVoucher);
        }
    }

    protected virtual async Task UpdateAuctionEnded(ShoppingCartItem sc, Product product, Order order)
    {
        if (product.ProductTypeId == ProductType.Auction && sc.ShoppingCartTypeId == ShoppingCartType.ShoppingCart)
        {
            await _auctionService.UpdateAuctionEnded(product, true, true);
            await _auctionService.UpdateHighestBid(product, product.Price, order.CustomerId);
            await _catalogMessageProviderService.SendAuctionEndedBinCustomerMessage(product, order.CustomerId,
                order.CustomerLanguageId, order.StoreId);
            await _auctionService.InsertBid(new Bid {
                CustomerId = order.CustomerId,
                OrderId = order.Id,
                Amount = product.Price,
                Date = DateTime.UtcNow,
                ProductId = product.Id,
                StoreId = order.StoreId,
                Win = true,
                Bin = true
            });
        }

        if (product.ProductTypeId == ProductType.Auction && _orderSettings.UnpublishAuctionProduct)
            await _productService.UnPublishProduct(product);
    }

    protected virtual async Task UpdateBids(Order order, PlaceOrderContainer details)
    {
        foreach (var sc in details.Cart.Where(x => x.ShoppingCartTypeId == ShoppingCartType.Auctions))
        {
            var bid = (await _auctionService.GetBidsByProductId(sc.ProductId)).FirstOrDefault(x =>
                x.Win && x.CustomerId == details.Customer.Id && string.IsNullOrEmpty(x.OrderId));
            if (bid == null) continue;
            bid.OrderId = order.Id;
            await _auctionService.UpdateBid(bid);
        }
    }

    /// <summary>
    ///     Prepare order header
    /// </summary>
    /// <returns>Order</returns>
    protected virtual Order PrepareOrderHeader(PaymentTransaction paymentTransaction,
        ProcessPaymentResult processPaymentResult, PlaceOrderContainer details)
    {
        var paymentStatus = PaymentStatus.Pending;

        if (processPaymentResult.NewPaymentTransactionStatus == TransactionStatus.Paid &&
            processPaymentResult.PaidAmount == details.OrderTotal)
            paymentStatus = PaymentStatus.Paid;

        if (processPaymentResult.NewPaymentTransactionStatus == TransactionStatus.Paid &&
            processPaymentResult.PaidAmount > 0 &&
            processPaymentResult.PaidAmount < details.OrderTotal)
            paymentStatus = PaymentStatus.PartiallyPaid;


        var order = new Order {
            Id = details.OrderId,
            StoreId = paymentTransaction.StoreId,
            OrderGuid = paymentTransaction.OrderGuid,
            Code = paymentTransaction.OrderCode,
            PurchaseOrderNumber = details.PurchaseOrderNumber,
            CustomerId = details.Customer.Id,
            OwnerId = string.IsNullOrEmpty(details.Customer.OwnerId) ? details.Customer.Id : details.Customer.OwnerId,
            SeId = details.Customer.SeId,
            CustomerLanguageId = details.Language.Id,
            CustomerTaxDisplayTypeId = details.TaxDisplayType,
            CustomerIp = details.Customer.LastIpAddress,
            OrderSubtotalInclTax = Math.Round(details.OrderSubTotalInclTax, 6),
            OrderSubtotalExclTax = Math.Round(details.OrderSubTotalExclTax, 6),
            OrderSubTotalDiscountInclTax = Math.Round(details.OrderSubTotalDiscountInclTax, 6),
            OrderSubTotalDiscountExclTax = Math.Round(details.OrderSubTotalDiscountExclTax, 6),
            OrderShippingInclTax = Math.Round(details.OrderShippingTotalInclTax, 6),
            OrderShippingExclTax = Math.Round(details.OrderShippingTotalExclTax, 6),
            PaymentMethodAdditionalFeeInclTax = Math.Round(details.PaymentAdditionalFeeInclTax, 6),
            PaymentMethodAdditionalFeeExclTax = Math.Round(details.PaymentAdditionalFeeExclTax, 6),
            OrderTax = Math.Round(details.OrderTaxTotal, 6),
            OrderTotal = Math.Round(details.OrderTotal, 6),
            RefundedAmount = 0,
            OrderDiscount = Math.Round(details.OrderDiscountAmount, 6),
            CheckoutAttributeDescription = details.CheckoutAttributeDescription,
            CheckoutAttributes = details.CheckoutAttributes,
            CustomerCurrencyCode = details.Currency.CurrencyCode,
            PrimaryCurrencyCode = details.PrimaryCurrencyCode,
            CurrencyRate = details.CurrencyRate,
            Rate = details.Currency.Rate,
            AffiliateId = details.AffiliateId,
            OrderStatusId = details.ApprovalRequired
                ? (int)OrderStatusSystem.AwaitingApproval
                : (int)OrderStatusSystem.Pending,
            PaymentMethodSystemName = paymentTransaction.PaymentMethodSystemName,
            PaymentOptionAttribute =
                details.Customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.PaymentOptionAttribute,
                    details.Store.Id),
            PaymentStatusId = paymentStatus,
            PaidAmount = processPaymentResult.PaidAmount,
            PaidDateUtc = processPaymentResult.PaidAmount > 0 ? DateTime.UtcNow : null,
            PaymentDueDateUtc = processPaymentResult.PaymentDueDateUtc,
            BillingAddress = details.BillingAddress,
            ShippingAddress = details.ShippingAddress,
            ShippingStatusId = details.ShippingStatus,
            ShippingMethod = details.ShippingMethodName,
            PickUpInStore = details.PickUpInStore,
            PickupPoint = details.PickupPoint,
            ShippingRateProviderSystemName = details.ShippingRateProviderSystemName,
            VatNumber = details.Customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.VatNumber),
            VatNumberStatusId =
                details.Customer.GetUserFieldFromEntity<int>(SystemCustomerFieldNames.VatNumberStatusId),
            CompanyName = details.Customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.Company),
            FirstName = details.Customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.FirstName),
            LastName = details.Customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.LastName),
            CustomerEmail = details.Customer.Email,
            ShippingOptionAttributeDescription =
                details.Customer.GetUserFieldFromEntity<string>(
                    SystemCustomerFieldNames.ShippingOptionAttributeDescription, details.Store.Id),
            ShippingOptionAttribute =
                details.Customer.GetUserFieldFromEntity<string>(SystemCustomerFieldNames.ShippingOptionAttribute,
                    details.Store.Id),
            RedeemedLoyaltyPoints = details.RedeemedLoyaltyPoints,
            RedeemedLoyaltyPointsAmount = details.RedeemedLoyaltyPointsAmount,
            LoyaltyPointsWereAdded = details.RedeemedLoyaltyPoints > 0,
            IsRecurring = details.IsRecurring,
            RecurringCycleLength = details.RecurringCycleLength,
            RecurringCyclePeriodId = details.RecurringCyclePeriodId,
            RecurringTotalCycles = details.RecurringTotalCycles,
            RecurringCycleNumber = details.IsRecurring ? 1 : 0
        };

        foreach (var item in details.Taxes) order.OrderTaxes.Add(item);
        return order;
    }

    /// <summary>
    ///     Save order details
    /// </summary>
    /// <param name="details">Place order container</param>
    /// <param name="order">Order</param>
    /// <param name="orderItems">Order items, priced before the claim</param>
    /// <returns>Order</returns>
    protected virtual async Task<Order> SaveOrderDetails(PlaceOrderContainer details, Order order,
        IList<PreparedOrderItem> orderItems)
    {
        //move shopping cart items to order items
        foreach (var (sc, product, orderItem) in orderItems)
        {
            order.OrderItems.Add(orderItem);

            //gift vouchers
            if (product is { IsGiftVoucher: true }) await GenerateGiftVoucher(details, sc, order, orderItem, product);

            //update auction ended
            await UpdateAuctionEnded(sc, product, order);

            //update sold - statistics only: the payment is already processed, so a failed write must not stop the order
            try
            {
                await _productService.IncrementProductField(product, x => x.Sold, sc.Quantity);
            }
            catch (Exception exc)
            {
                _logger.LogWarning(exc, "Could not update the sold count of product {ProductId}", product.Id);
            }
        }

        //insert order
        await _orderService.InsertOrder(order);

        return order;
    }

    /// <summary>
    ///     What follows the inserted order
    /// </summary>
    /// <param name="details">Place order container</param>
    /// <param name="order">Order</param>
    protected virtual async Task CompleteOrderDetails(PlaceOrderContainer details, Order order)
    {
        //update bids
        await Guard(order, "bid update", () => UpdateBids(order, details));

        //clear shopping cart
        await Guard(order, "cart clearing",
            () => _customerService.ClearShoppingCartItem(details.Customer.Id, details.Cart));

        //reset checkout data
        await Guard(order, "checkout data reset",
            () => _customerService.ResetCheckoutData(details.Customer, details.Store.Id, true, true));
    }
}