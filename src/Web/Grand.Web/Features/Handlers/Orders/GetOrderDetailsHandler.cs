using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Marketing.Courses;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Courses;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Domain.Tax;
using Grand.Infrastructure.Security;
using Grand.Web.Common.Localization;
using Grand.Web.Extensions;
using Grand.Web.Features.Models.Common;
using Grand.Web.Features.Models.Orders;
using Grand.Web.Models.Media;
using Grand.Web.Models.Orders;
using Grand.Mediator;

namespace Grand.Web.Features.Handlers.Orders;

public class GetOrderDetailsHandler : IRequestHandler<GetOrderDetails, OrderDetailsModel>
{
    private readonly CatalogSettings _catalogSettings;
    private readonly IAclService _aclService;
    private readonly CourseSettings _courseSettings;
    private readonly ICourseService _courseService;
    private readonly CustomerSettings _customerSettings;
    private readonly IHtmlSanitizationService _htmlSanitizationService;
    private readonly ICurrencyService _currencyService;
    private readonly IDateTimeService _dateTimeService;
    private readonly IGiftVoucherService _giftVoucherService;
    private readonly IGroupService _groupService;
    private readonly IMediator _mediator;
    private readonly IOrderApprovalService _orderApprovalService;
    private readonly IOrderService _orderService;
    private readonly OrderSettings _orderSettings;
    private readonly IOrderStatusService _orderStatusService;
    private readonly IPaymentService _paymentService;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly PdfSettings _pdfSettings;
    private readonly IPictureService _pictureService;
    private readonly IPriceFormatter _priceFormatter;
    private readonly IProductService _productService;
    private readonly IShipmentService _shipmentService;
    private readonly TaxSettings _taxSettings;
    private readonly IRequestTranslationService _translationService;
    private readonly IEnumTranslationService _enumTranslationService;
    
    private Currency? _orderCurrency;

    public GetOrderDetailsHandler(
        IDateTimeService dateTimeService,
        IProductService productService,
        IRequestTranslationService translationService,
        IShipmentService shipmentService,
        IPaymentService paymentService,
        IPaymentTransactionService paymentTransactionService,
        IPriceFormatter priceFormatter,
        IGiftVoucherService giftVoucherService,
        IOrderService orderService,
        IPictureService pictureService,
        IOrderStatusService orderStatusService,
        ICurrencyService currencyService,
        IMediator mediator,
        CatalogSettings catalogSettings,
        OrderSettings orderSettings,
        PdfSettings pdfSettings,
        TaxSettings taxSettings, 
        IEnumTranslationService enumTranslationService,
        IOrderApprovalService orderApprovalService,
        CustomerSettings customerSettings,
        IHtmlSanitizationService htmlSanitizationService,
        ICourseService courseService,
        IGroupService groupService,
        CourseSettings courseSettings,
        IAclService aclService)
    {
        _aclService = aclService;
        _courseService = courseService;
        _groupService = groupService;
        _courseSettings = courseSettings;
        _htmlSanitizationService = htmlSanitizationService;
        _customerSettings = customerSettings;
        _orderApprovalService = orderApprovalService;
        _dateTimeService = dateTimeService;
        _productService = productService;
        _translationService = translationService;
        _shipmentService = shipmentService;
        _paymentService = paymentService;
        _paymentTransactionService = paymentTransactionService;
        _priceFormatter = priceFormatter;
        _giftVoucherService = giftVoucherService;
        _orderService = orderService;
        _pictureService = pictureService;
        _orderStatusService = orderStatusService;
        _currencyService = currencyService;
        _mediator = mediator;
        _orderSettings = orderSettings;
        _catalogSettings = catalogSettings;
        _pdfSettings = pdfSettings;
        _taxSettings = taxSettings;
        _enumTranslationService = enumTranslationService;
    }

    public async Task<OrderDetailsModel> Handle(GetOrderDetails request, CancellationToken cancellationToken)
    {
        _orderCurrency = await _currencyService.GetCurrencyByCode(request.Order.CustomerCurrencyCode);
        var isMerchandiseReturnAllowed =
            await _mediator.Send(new IsMerchandiseReturnAllowedQuery { Order = request.Order }, cancellationToken);
        var model = new OrderDetailsModel {
            Id = request.Order.Id,
            OrderNumber = request.Order.OrderNumber,
            OrderCode = request.Order.Code,
            PurchaseOrderNumber = request.Order.PurchaseOrderNumber,
            //a calendar date: shown as stored, a time zone shift could move it to the day before
            PaymentDueDate = request.Order.PaymentDueDateUtc?.Date,
            IsPaymentOverdue = request.Order.IsPaymentOverdue(DateTime.UtcNow),
            CreatedOn = _dateTimeService.ConvertToUserTime(request.Order.CreatedOnUtc, DateTimeKind.Utc),
            OrderStatus = (await _orderStatusService.GetByStatusId(request.Order.OrderStatusId))?.Name,
            IsReOrderAllowed = _orderSettings.IsReOrderAllowed,
            IsMerchandiseReturnAllowed = isMerchandiseReturnAllowed,
            //what a return may take a withdrawal may too: counted again only while returns are off. An order nothing
            //of which was shipped yet is cancelled by it
            IsContractWithdrawalAllowed = _orderSettings.ContractWithdrawalEnabled && !request.Order.Deleted &&
                                          (isMerchandiseReturnAllowed ||
                                           (await _mediator.Send(new GetReturnableQuantitiesQuery
                                               { Order = request.Order }, cancellationToken)).Values.Any(x => x > 0) ||
                                           await _mediator.Send(new IsContractWithdrawalCancellation
                                               { Order = request.Order }, cancellationToken)),
            PdfInvoiceDisabled = _pdfSettings.DisablePdfInvoicesForPendingOrders &&
                                 request.Order.OrderStatusId == (int)OrderStatusSystem.Pending,
            ShowAddOrderNote = _orderSettings.AllowCustomerToAddOrderNote
        };

        //shipping info
        await PrepareShippingInfo(request, model);

        //billing info
        model.BillingAddress = await _mediator.Send(new GetAddressModel {
            Language = request.Language,
            Model = null,
            Address = request.Order.BillingAddress,
            ExcludeProperties = false
        }, cancellationToken);

        //VAT number
        model.VatNumber = request.Order.VatNumber;

        //payment method
        await PreparePaymentMethod(request, model);

        //order subtotal
        await PrepareOrderTotal(request, model);

        //tax
        await PrepareTax(request, model);

        //discount (applied to order total)
        await PrepareDiscount(request, model);

        //gift vouchers
        await PrepareGiftVouchers(request, model);

        //loyalty points           
        await PrepareLoyaltyPoints(request, model);

        //checkout attributes
        model.CheckoutAttributeInfo = request.Order.CheckoutAttributeDescription;

        //order notes
        await PrepareOrderNotes(request, model);

        //a request the store decides: the storefront's approvals screen only carries the company's
        await PrepareOrderApproval(request, model);

        //the link between a cycle order and the order the customer placed
        await PrepareRecurringPayment(request, model);

        //allow cancel order
        if (_orderSettings.UserCanCancelUnpaidOrder)
            if (request.Order.OrderStatusId == (int)OrderStatusSystem.Pending && request.Order.PaymentStatusId ==
                                                                              PaymentStatus.Pending
                                                                              && request.Order.ShippingStatusId is
                                                                                  ShippingStatus.ShippingNotRequired
                                                                                  or ShippingStatus.Pending)
                model.UserCanCancelUnpaidOrder = true;

        //purchased products
        await PrepareOrderItems(request, model);
        return model;
    }

    private async Task PrepareShippingInfo(GetOrderDetails request, OrderDetailsModel model)
    {
        model.ShippingStatus = _enumTranslationService.GetTranslationEnum(request.Order.ShippingStatusId);
        if (request.Order.ShippingStatusId != ShippingStatus.ShippingNotRequired)
        {
            model.IsShippable = true;
            model.PickUpInStore = request.Order.PickUpInStore;
            if (!request.Order.PickUpInStore)
            {
                model.ShippingAddress = await _mediator.Send(new GetAddressModel {
                    Language = request.Language,
                    Model = null,
                    Address = request.Order.ShippingAddress,
                    ExcludeProperties = false
                });
            }
            else
            {
                if (request.Order.PickupPoint?.Address != null)
                    model.PickupAddress = await _mediator.Send(new GetAddressModel {
                        Language = request.Language,
                        Address = request.Order.PickupPoint.Address,
                        ExcludeProperties = false
                    });
            }

            model.ShippingMethod = request.Order.ShippingMethod;
            model.ShippingAdditionDescription = request.Order.ShippingOptionAttributeDescription;
            //shipments (only already shipped)
            var shipments = (await _shipmentService.GetShipmentsByOrder(request.Order.Id))
                .Where(x => x.ShippedDateUtc.HasValue).OrderBy(x => x.CreatedOnUtc).ToList();
            foreach (var shipment in shipments)
            {
                var shipmentModel = new OrderDetailsModel.ShipmentBriefModel {
                    Id = shipment.Id,
                    ShipmentNumber = shipment.ShipmentNumber,
                    TrackingNumber = shipment.TrackingNumber
                };
                if (shipment.ShippedDateUtc.HasValue)
                    shipmentModel.ShippedDate =
                        _dateTimeService.ConvertToUserTime(shipment.ShippedDateUtc.Value, DateTimeKind.Utc);
                if (shipment.DeliveryDateUtc.HasValue)
                    shipmentModel.DeliveryDate =
                        _dateTimeService.ConvertToUserTime(shipment.DeliveryDateUtc.Value, DateTimeKind.Utc);
                model.Shipments.Add(shipmentModel);
            }
        }
    }

    private async Task PreparePaymentMethod(GetOrderDetails request, OrderDetailsModel model)
    {
        var paymentMethod = _paymentService.LoadPaymentMethodBySystemName(request.Order.PaymentMethodSystemName);
        model.PaymentMethod =
            paymentMethod != null ? paymentMethod.FriendlyName : request.Order.PaymentMethodSystemName;
        model.PaymentMethodStatus = _enumTranslationService.GetTranslationEnum(request.Order.PaymentStatusId);
        var paymentTransaction = await _paymentTransactionService.GetOrderByGuid(request.Order.OrderGuid);
        model.CanRePostProcessPayment = paymentTransaction != null &&
                                        await _paymentService.CanRePostRedirectPayment(paymentTransaction);
    }

    private Task PrepareOrderTotal(GetOrderDetails request, OrderDetailsModel model)
    {
        model.OrderIncludingTax = request.Order.CustomerTaxDisplayTypeId == TaxDisplayType.IncludingTax;
        if (request.Order.CustomerTaxDisplayTypeId == TaxDisplayType.IncludingTax &&
            !_taxSettings.ForceTaxExclusionFromOrderSubtotal)
        {
            //including tax
            //order subtotal
            model.OrderSubtotal = _priceFormatter.FormatPrice(request.Order.OrderSubtotalInclTax, _orderCurrency);
            //discount (applied to order subtotal)
            if (request.Order.OrderSubTotalDiscountInclTax > 0)
                model.OrderSubTotalDiscount =
                    _priceFormatter.FormatPrice(-request.Order.OrderSubTotalDiscountInclTax, _orderCurrency);
        }
        else
        {
            //excluding tax
            //order subtotal
            model.OrderSubtotal = _priceFormatter.FormatPrice(request.Order.OrderSubtotalExclTax, _orderCurrency);
            //discount (applied to order subtotal)
            if (request.Order.OrderSubTotalDiscountExclTax > 0)
                model.OrderSubTotalDiscount =
                    _priceFormatter.FormatPrice(-request.Order.OrderSubTotalDiscountExclTax, _orderCurrency);
        }

        if (request.Order.CustomerTaxDisplayTypeId == TaxDisplayType.IncludingTax)
        {
            //including tax
            //order shipping
            model.OrderShipping = _priceFormatter.FormatPrice(request.Order.OrderShippingInclTax, _orderCurrency);
            //payment method additional fee
            if (request.Order.PaymentMethodAdditionalFeeInclTax > 0)
                model.PaymentMethodAdditionalFee =
                    _priceFormatter.FormatPrice(request.Order.PaymentMethodAdditionalFeeInclTax, _orderCurrency);
        }
        else
        {
            //excluding tax
            //order shipping
            model.OrderShipping = _priceFormatter.FormatPrice(request.Order.OrderShippingExclTax, _orderCurrency);
            //payment method additional fee
            if (request.Order.PaymentMethodAdditionalFeeExclTax > 0)
                model.PaymentMethodAdditionalFee =
                    _priceFormatter.FormatPrice(request.Order.PaymentMethodAdditionalFeeExclTax, _orderCurrency);
        }

        //total
        model.OrderTotal = _priceFormatter.FormatPrice(request.Order.OrderTotal, _orderCurrency);
        return Task.CompletedTask;
    }

    private async Task PrepareTax(GetOrderDetails request, OrderDetailsModel model)
    {
        var displayTax = true;
        var displayTaxRates = true;
        var currency = await _currencyService.GetCurrencyByCode(request.Order.CustomerCurrencyCode);
        if (_taxSettings.HideTaxInOrderSummary && request.Order.CustomerTaxDisplayTypeId == TaxDisplayType.IncludingTax)
        {
            displayTax = false;
            displayTaxRates = false;
        }
        else
        {
            if (request.Order.OrderTax == 0 && _taxSettings.HideZeroTax)
            {
                displayTax = false;
                displayTaxRates = false;
            }
            else
            {
                displayTaxRates = _taxSettings.DisplayTaxRates && request.Order.OrderTaxes.Any();
                displayTax = !displayTaxRates;

                model.Tax = _priceFormatter.FormatPrice(request.Order.OrderTax, currency);

                foreach (var tr in request.Order.OrderTaxes)
                    model.TaxRates.Add(new OrderDetailsModel.TaxRate {
                        Rate = _priceFormatter.FormatTaxRate(tr.Percent),
                        Value = _priceFormatter.FormatPrice(tr.Amount, currency)
                    });
            }
        }

        model.DisplayTaxRates = displayTaxRates;
        model.DisplayTax = displayTax;
        model.PricesIncludeTax = request.Order.CustomerTaxDisplayTypeId == TaxDisplayType.IncludingTax;
    }

    private Task PrepareDiscount(GetOrderDetails request, OrderDetailsModel model)
    {
        if (request.Order.OrderDiscount > 0)
            model.OrderTotalDiscount = _priceFormatter.FormatPrice(-request.Order.OrderDiscount, _orderCurrency);

        return Task.CompletedTask;
    }

    private async Task PrepareGiftVouchers(GetOrderDetails request, OrderDetailsModel model)
    {
        foreach (var gcuh in await _giftVoucherService.GetAllGiftVoucherUsageHistory(request.Order.Id))
        {
            var giftVoucher = await _giftVoucherService.GetGiftVoucherById(gcuh.GiftVoucherId);
            model.GiftVouchers.Add(new OrderDetailsModel.GiftVoucher {
                CouponCode = giftVoucher?.Code,
                Amount = _priceFormatter.FormatPrice(-gcuh.UsedValue, _orderCurrency)
            });
        }
    }

    private Task PrepareLoyaltyPoints(GetOrderDetails request, OrderDetailsModel model)
    {
        if (request.Order.RedeemedLoyaltyPoints > 0)
        {
            model.RedeemedLoyaltyPoints = request.Order.RedeemedLoyaltyPoints;
            model.RedeemedLoyaltyPointsAmount =
                _priceFormatter.FormatPrice(-request.Order.RedeemedLoyaltyPointsAmount, _orderCurrency);
        }

        return Task.CompletedTask;
    }

    private async Task PrepareRecurringPayment(GetOrderDetails request, OrderDetailsModel model)
    {
        model.RecurringCycleNumber = request.Order.RecurringCycleNumber;
        switch (request.Order.RecurringCycleNumber)
        {
            //the tab lists the customer's own recurring payments in the current store, so a company owner viewing a
            //sub-account's order, or an order placed in another store, has nowhere to go
            case 1:
                model.ShowRecurringPaymentsLink = !_customerSettings.HideRecurringPaymentsTab &&
                                                  request.Customer.Id == request.Order.CustomerId &&
                                                  request.Store?.Id == request.Order.StoreId;
                break;
            //a cycle order copies the initial order's customer and owner, so whoever opens one can open the other
            case > 1 when !string.IsNullOrEmpty(request.Order.InitialOrderId):
                var initialOrder = await _orderService.GetOrderById(request.Order.InitialOrderId);
                if (initialOrder == null)
                    break;
                model.InitialOrderNumber = initialOrder.OrderNumber;
                if (!initialOrder.Deleted)
                    model.InitialOrderId = initialOrder.Id;
                break;
        }
    }

    private async Task PrepareOrderApproval(GetOrderDetails request, OrderDetailsModel model)
    {
        var approval = await _orderApprovalService.GetByOrderId(request.Order.Id);
        if (approval is not { Decider: OrderApprovalDecider.Store })
            return;

        model.OrderApprovalComment = approval.DecisionComment;
        if (approval.Status != OrderApprovalStatus.Pending)
            return;

        model.OrderApprovalReasons = approval.Reasons;
        model.CanWithdrawOrderApproval = approval.CustomerId == request.Customer?.Id;
    }

    private async Task PrepareOrderNotes(GetOrderDetails request, OrderDetailsModel model)
    {
        foreach (var orderNote in (await _orderService.GetOrderNotes(request.Order.Id))
                 .Where(on => on.DisplayToCustomer)
                 .OrderByDescending(on => on.CreatedOnUtc)
                 .ToList())
            model.OrderNotes.Add(new OrderDetailsModel.OrderNote {
                Id = orderNote.Id,
                OrderId = orderNote.OrderId,
                HasDownload = !string.IsNullOrEmpty(orderNote.DownloadId),
                Note = _htmlSanitizationService.NoteHtml(orderNote.Note, orderNote.CreatedByCustomer),
                CreatedOn = _dateTimeService.ConvertToUserTime(orderNote.CreatedOnUtc, DateTimeKind.Utc)
            });
    }

    private async Task PrepareOrderItems(GetOrderDetails request, OrderDetailsModel model)
    {
        model.ShowSku = _catalogSettings.ShowSkuOnProductDetailsPage;
        //what the shipped shipments shipped of each item: the customer sees its serial numbers and warranty
        var shipped = request.Order.OrderItems.Any(x => x.ShipQty > 0)
            ? (await _shipmentService.GetShipmentsByOrder(request.Order.Id)).Where(x => x.ShippedDateUtc.HasValue)
            .ToList()
            : [];
        //a course opens to the customer who paid for it; a guest is let in only when the settings say so. Through a
        //guest link the visitor is someone else, whose own orders the course page checks, so no link there
        var coursesOpen = request.Order.PaymentStatusId == PaymentStatus.Paid && !request.GuestLink &&
                          (_courseSettings.AllowGuestsToAccessCourse || !await _groupService.IsGuest(request.Customer));
        var storeId = request.Store?.Id ?? request.Order.StoreId;
        foreach (var orderItem in request.Order.OrderItems)
        {
            //archived products are kept, so a missing one is a broken record
            var product = await _productService.GetProductByIdIncludeArch(orderItem.ProductId)
                          ?? throw new InvalidOperationException($"Product {orderItem.ProductId} of order item {orderItem.Id} is missing");
            var orderItemModel = new OrderDetailsModel.OrderItemModel {
                Id = orderItem.Id,
                OrderItemGuid = orderItem.OrderItemGuid,
                Sku = product.FormatSku(orderItem.Attributes),
                ProductId = product.Id,
                ProductName = product.GetTranslation(x => x.Name, request.Language.Id),
                ProductSeName = product.SeName,
                Quantity = orderItem.Quantity,
                AttributeInfo = orderItem.AttributeDescription
            };
            //prepare picture
            orderItemModel.Picture =
                await PrepareOrderItemPicture(product, orderItem.Attributes, orderItemModel.ProductName);


            orderItemModel.UnitPriceIncludingTax =
                request.Order.CustomerTaxDisplayTypeId == TaxDisplayType.IncludingTax;
            //unit price, subtotal
            if (request.Order.CustomerTaxDisplayTypeId == TaxDisplayType.IncludingTax)
            {
                //including tax
                orderItemModel.UnitPrice = _priceFormatter.FormatPrice(orderItem.UnitPriceInclTax, _orderCurrency);
                orderItemModel.UnitPriceValue = orderItem.UnitPriceInclTax;

                orderItemModel.UnitPriceWithoutDiscount =
                    _priceFormatter.FormatPrice(orderItem.UnitPriceWithoutDiscInclTax, _orderCurrency);
                orderItemModel.UnitPriceWithoutDiscountValue = orderItem.UnitPriceWithoutDiscInclTax;

                orderItemModel.SubTotal = _priceFormatter.FormatPrice(orderItem.PriceInclTax, _orderCurrency);
                if (orderItem.DiscountAmountInclTax > 0)
                    orderItemModel.Discount =
                        _priceFormatter.FormatPrice(orderItem.DiscountAmountInclTax, _orderCurrency);
            }
            else
            {
                //excluding tax
                orderItemModel.UnitPrice = _priceFormatter.FormatPrice(orderItem.UnitPriceExclTax, _orderCurrency);
                orderItemModel.UnitPriceValue = orderItem.UnitPriceExclTax;

                orderItemModel.UnitPriceWithoutDiscount =
                    _priceFormatter.FormatPrice(orderItem.UnitPriceWithoutDiscExclTax, _orderCurrency);
                orderItemModel.UnitPriceWithoutDiscountValue = orderItem.UnitPriceWithoutDiscExclTax;

                orderItemModel.SubTotal = _priceFormatter.FormatPrice(orderItem.PriceExclTax, _orderCurrency);
                if (orderItem.DiscountAmountExclTax > 0)
                    orderItemModel.Discount =
                        _priceFormatter.FormatPrice(orderItem.DiscountAmountExclTax, _orderCurrency);
            }

            //downloadable products
            if (request.Order.IsDownloadAllowed(orderItem, product))
                orderItemModel.DownloadId = product.DownloadId;
            if (request.Order.IsLicenseDownloadAllowed(orderItem, product))
                orderItemModel.LicenseId = !string.IsNullOrEmpty(orderItem.LicenseDownloadId)
                    ? orderItem.LicenseDownloadId
                    : "";

            //online course sold by the product
            if (coursesOpen && !string.IsNullOrEmpty(product.CourseId))
            {
                var course = await _courseService.GetById(product.CourseId);
                //the course page lets in the customer groups and the stores the course is limited to only
                if (course is { Published: true } && course.ProductId == product.Id &&
                    _aclService.Authorize(course, request.Customer) && _aclService.Authorize(course, storeId))
                    orderItemModel.CourseSeName = course.GetSeName(request.Language.Id);
            }

            var units = ShippedUnits.Of(shipped, orderItem.Id);
            orderItemModel.SerialNumbers = units.SelectMany(x => x.SerialNumbers).ToList();
            if (units.Max(x => x.WarrantyUntilUtc) is { } warrantyUntil)
                orderItemModel.WarrantyUntil = _dateTimeService.ConvertToUserTime(warrantyUntil, DateTimeKind.Utc);

            model.Items.Add(orderItemModel);
        }
    }

    private async Task<PictureModel> PrepareOrderItemPicture(Product product, IList<CustomAttribute> attributes,
        string? productName)
    {
        var sciPicture = await product.GetProductPicture(attributes, _productService, _pictureService);
        return new PictureModel {
            Id = sciPicture?.Id,
            ImageUrl = await _pictureService.GetPictureUrl(sciPicture, 80),
            Title = string.Format(_translationService.GetResource("Media.Product.ImageLinkTitleFormat"), productName),
            AlternateText = string.Format(_translationService.GetResource("Media.Product.ImageAlternateTextFormat"),
                productName)
        };
    }
}