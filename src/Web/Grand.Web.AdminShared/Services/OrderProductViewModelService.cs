using System.Globalization;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Prices;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Catalog.Tax;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Stores;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Orders;
using Grand.Web.Common.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Grand.Web.AdminShared.Services;

public class OrderProductViewModelService(
    IProductAttributeService productAttributeService,
    IProductAttributeFormatter productAttributeFormatter,
    ICustomerService customerService,
    ICurrencyService currencyService,
    IStoreService storeService,
    ILanguageService languageService,
    IPricingService pricingService,
    ITaxService taxService,
    IShoppingCartValidator shoppingCartValidator,
    IRequestTranslationService translationService,
    IEnumTranslationService enumTranslationService,
    IContextAccessor contextAccessor,
    IMediator mediator,
    IProductReservationService productReservationService,
    ISettingService settingService,
    IOrderService orderService)
    : IOrderProductViewModelService
{
    public virtual Task<OrderModel.AddOrderProductModel> PrepareAddOrderProductModel(Order order)
    {
        var model = new OrderModel.AddOrderProductModel {
            OrderId = order.Id,
            OrderNumber = order.OrderNumber,
            //product types
            AvailableProductTypes = enumTranslationService.ToSelectList(ProductType.SimpleProduct, false).ToList()
        };

        model.AvailableProductTypes.Insert(0,
            new SelectListItem { Text = translationService.GetResource("Admin.Common.All"), Value = "0" });

        return Task.FromResult(model);
    }

    public virtual async Task<OrderModel.AddOrderProductModel.ProductDetailsModel> PrepareAddProductToOrderModel(
        Order order, Product product)
    {
        var customer = await customerService.GetCustomerById(order.CustomerId)
                       ?? throw new InvalidOperationException($"No customer found for order {order.Id}");
        //priced as AddProductToOrderDetails prices it
        var currency = await currencyService.GetCurrencyByCode(order.CustomerCurrencyCode) ??
                       contextAccessor.WorkContext.WorkingCurrency;
        var store = await storeService.GetStoreById(order.StoreId) ?? contextAccessor.StoreContext.CurrentStore;
        var presetQty = 1;
        var presetPrice = (await pricingService.GetFinalPrice(product, customer, store, currency, 0, true, presetQty))
            .finalPrice;
        var productPrice = await taxService.GetProductPrice(product, presetPrice, true, customer, store);
        var presetPriceInclTax = productPrice.productprice;
        var presetPriceExclTax =
            (await taxService.GetProductPrice(product, presetPrice, false, customer, store)).productprice;

        var model = new OrderModel.AddOrderProductModel.ProductDetailsModel {
            ProductId = product.Id,
            OrderId = order.Id,
            OrderNumber = order.OrderNumber,
            Name = product.Name,
            ProductType = product.ProductTypeId,
            ReservationIntervalUnit = product.IntervalUnitId,
            UnitPriceExclTax = presetPriceExclTax,
            UnitPriceInclTax = presetPriceInclTax,
            Quantity = presetQty,
            TaxRate = productPrice.taxRate
        };

        //attributes
        var attributes = product.ProductAttributeMappings;
        foreach (var attribute in attributes)
        {
            var productAttribute =
                await productAttributeService.GetProductAttributeById(attribute.ProductAttributeId);
            var attributeModel = new OrderModel.AddOrderProductModel.ProductAttributeModel {
                Id = attribute.Id,
                ProductAttributeId = attribute.ProductAttributeId,
                Name = productAttribute?.Name,
                TextPrompt = attribute.TextPrompt,
                IsRequired = attribute.IsRequired,
                AttributeControlType = attribute.AttributeControlTypeId
            };

            if (attribute.ShouldHaveValues())
            {
                //values
                var attributeValues = attribute.ProductAttributeValues;
                foreach (var attributeValue in attributeValues)
                {
                    var attributeValueModel = new OrderModel.AddOrderProductModel.ProductAttributeValueModel {
                        Id = attributeValue.Id,
                        Name = attributeValue.Name,
                        IsPreSelected = attributeValue.IsPreSelected
                    };
                    attributeModel.Values.Add(attributeValueModel);
                }
            }

            model.ProductAttributes.Add(attributeModel);
        }

        //gift voucher
        model.GiftVoucher.IsGiftVoucher = product.IsGiftVoucher;
        if (model.GiftVoucher.IsGiftVoucher) model.GiftVoucher.GiftVoucherType = product.GiftVoucherTypeId;

        return model;
    }

    public virtual async Task<IList<string>> AddProductToOrderDetails(Order order, Product product,
        AddProductToOrderModel model)
    {
        if (model.Quantity <= 0)
            return [translationService.GetResource("ShoppingCart.QuantityShouldPositive")];

        var customer = await customerService.GetCustomerById(order.CustomerId)
                       ?? throw new InvalidOperationException($"No customer found for order {order.Id}");

        var warnings = new List<string>();
        var customattributes = new List<CustomAttribute>();

        #region Product attributes

        var attributes = product.ProductAttributeMappings;
        foreach (var attribute in attributes)
            switch (attribute.AttributeControlTypeId)
            {
                case AttributeControlType.DropdownList:
                case AttributeControlType.RadioList:
                case AttributeControlType.ColorSquares:
                case AttributeControlType.ImageSquares:
                    {
                        var ctrlAttributes = model.SelectedAttributes.FirstOrDefault(x => x.Key == attribute.Id)?.Value;
                        if (!string.IsNullOrEmpty(ctrlAttributes))
                            customattributes = ProductExtensions.AddProductAttribute(customattributes,
                                attribute, ctrlAttributes).ToList();
                    }
                    break;
                case AttributeControlType.Checkboxes:
                    {
                        var cblAttributes = model.SelectedAttributes.FirstOrDefault(x => x.Key == attribute.Id)?.Value;
                        if (!string.IsNullOrEmpty(cblAttributes))
                            foreach (var item in cblAttributes
                                         .Split([','], StringSplitOptions.RemoveEmptyEntries))
                                customattributes = ProductExtensions.AddProductAttribute(
                                    customattributes,
                                    attribute, item).ToList();
                    }
                    break;
                case AttributeControlType.ReadonlyCheckboxes:
                    {
                        //load read-only (already server-side selected) values
                        var attributeValues = attribute.ProductAttributeValues;
                        foreach (var selectedAttributeId in attributeValues
                                     .Where(v => v.IsPreSelected)
                                     .Select(v => v.Id)
                                     .ToList())
                            customattributes = ProductExtensions.AddProductAttribute(customattributes,
                                attribute, selectedAttributeId).ToList();
                    }
                    break;
                case AttributeControlType.TextBox:
                case AttributeControlType.MultilineTextbox:
                case AttributeControlType.FileUpload:
                    {
                        var ctrlAttributes = model.SelectedAttributes.FirstOrDefault(x => x.Key == attribute.Id)?.Value;
                        if (!string.IsNullOrEmpty(ctrlAttributes))
                        {
                            var enteredText = ctrlAttributes.Trim();
                            customattributes = ProductExtensions.AddProductAttribute(customattributes, attribute, enteredText).ToList();
                        }
                    }
                    break;
            }

        //validate conditional attributes (if specified)
        foreach (var attribute in attributes)
        {
            var conditionMet = product.IsConditionMet(attribute, customattributes);
            if (conditionMet.HasValue && !conditionMet.Value)
                customattributes = ProductExtensions
                    .RemoveProductAttribute(customattributes, attribute).ToList();
        }

        #endregion

        #region Gift vouchers

        var recipientName = model.Giftvoucher?.RecipientName;
        var recipientEmail = model.Giftvoucher?.RecipientEmail;
        var senderName = model.Giftvoucher?.SenderName;
        var senderEmail = model.Giftvoucher?.SenderEmail;
        var giftVoucherMessage = model.Giftvoucher?.Message;
        if (product.IsGiftVoucher)
            customattributes = GiftVoucherExtensions.AddGiftVoucherAttribute(customattributes,
                recipientName, recipientEmail, senderName, senderEmail, giftVoucherMessage).ToList();

        #endregion

        //warnings
        var shoppingCartItem = new ShoppingCartItem {
            ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
            Quantity = model.Quantity,
            WarehouseId = product.WarehouseId,
            Attributes = customattributes
        };

        warnings.AddRange(
            await shoppingCartValidator.GetShoppingCartItemAttributeWarnings(customer, product, shoppingCartItem,
                contextAccessor.WorkContext.WorkingLanguage));
        warnings.AddRange(
            await shoppingCartValidator.GetShoppingCartItemGiftVoucherWarnings(customer, product,
                shoppingCartItem, contextAccessor.WorkContext.WorkingLanguage));

        var isReservation = product.ProductTypeId == ProductType.Reservation;
        var storeTimeZone = TimeZoneInfo.Utc;
        if (isReservation)
        {
            storeTimeZone = await productReservationService.GetTimeZone(product);
            await SetReservation(shoppingCartItem, product, model, storeTimeZone);
            //the rules the storefront books by; the slots are booked below, when the item is added
            warnings.AddRange(await shoppingCartValidator.GetReservationProductWarnings(customer, product,
                shoppingCartItem, contextAccessor.WorkContext.WorkingLanguage, false));
        }

        if (warnings.Count == 0)
        {
            //the description is stored on the order, so it is rendered for the order, not for the admin
            var store = await storeService.GetStoreById(order.StoreId) ?? contextAccessor.StoreContext.CurrentStore;
            var currency = await currencyService.GetCurrencyByCode(order.CustomerCurrencyCode) ??
                           contextAccessor.WorkContext.WorkingCurrency;
            var language = await languageService.GetLanguageById(order.CustomerLanguageId) ??
                           contextAccessor.WorkContext.WorkingLanguage;
            var host = store.PrimaryHost();
            var attributeDescription =
                await productAttributeFormatter.FormatAttributes(product, customattributes,
                    new CalculationContext(customer, store, currency, order.CustomerTaxDisplayTypeId),
                    language, host);

            var unitPriceInclTax = model.UnitPriceInclTax;
            var unitPriceExclTax = model.UnitPriceExclTax;
            if (isReservation)
            {
                //the price entered is a day's, as the product's price is: a range by days costs it once a day
                if (shoppingCartItem is { RentalStartDateUtc: not null, RentalEndDateUtc: not null })
                {
                    var days = product.RentalDays(shoppingCartItem.RentalStartDateUtc.Value,
                        shoppingCartItem.RentalEndDateUtc.Value);
                    //rounded as the checkout rounds a unit price
                    unitPriceInclTax = Math.Round(unitPriceInclTax * days, 6);
                    unitPriceExclTax = Math.Round(unitPriceExclTax * days, 6);
                }

                //as the checkout describes the reservation of an item
                var reservationDateFormat =
                    (await settingService.LoadSetting<ShoppingCartSettings>(order.StoreId)).ReservationDateFormat;
                var reservationInfo = shoppingCartItem.FormatReservationInfo(storeTimeZone, reservationDateFormat);
                attributeDescription = string.IsNullOrEmpty(attributeDescription)
                    ? reservationInfo
                    : attributeDescription + "<br>" + reservationInfo;
            }

            //save item
            var orderItem = new OrderItem {
                OrderItemGuid = Guid.NewGuid(),
                ProductId = product.Id,
                VendorId = product.VendorId,
                WarehouseId = product.WarehouseId,
                Sku = product.FormatSku(customattributes),
                SeId = order.SeId,
                UnitPriceInclTax = unitPriceInclTax,
                UnitPriceExclTax = unitPriceExclTax,
                PriceInclTax = Math.Round(unitPriceInclTax * model.Quantity, 2),
                PriceExclTax = Math.Round(unitPriceExclTax * model.Quantity, 2),
                TaxRate = model.TaxRate,
                OriginalProductCost = await pricingService.GetProductCost(product, customattributes),
                AttributeDescription = attributeDescription,
                Attributes = customattributes,
                Quantity = model.Quantity,
                OpenQty = model.Quantity,
                DiscountAmountInclTax = 0,
                DiscountAmountExclTax = 0,
                DownloadCount = 0,
                IsDownloadActivated = false,
                LicenseDownloadId = "",
                IsShipEnabled = product.IsShipEnabled,
                RentalStartDateUtc = shoppingCartItem.RentalStartDateUtc,
                RentalEndDateUtc = shoppingCartItem.RentalEndDateUtc,
                CreatedOnUtc = DateTime.UtcNow
            };

            //the slots go to the order first: when another order took them meanwhile, nothing is added
            if (isReservation &&
                await productReservationService.TryBook(product, shoppingCartItem, order.Id, orderItem.Id) == null)
                return [translationService.GetResource(shoppingCartItem.SlotsTakenResource())];

            try
            {
                await mediator.Send(new InsertOrderItemCommand { Order = order, OrderItem = orderItem, Product = product });
            }
            catch when (isReservation)
            {
                //the slots are the item's only once the order is saved with it: no saved item, no one to free them
                var saved = await orderService.GetOrderById(order.Id);
                if (saved == null || saved.OrderItems.All(x => x.Id != orderItem.Id))
                    await productReservationService.CancelReservationsByOrderItemId(orderItem.Id);
                throw;
            }
        }

        return warnings;
    }

    public virtual async Task<IList<ReservationAvailableDate>> GetReservationAvailability(Order order,
        Product product, DateTime from, DateTime to)
    {
        var customer = await customerService.GetCustomerById(order.CustomerId)
                       ?? throw new InvalidOperationException($"No customer found for order {order.Id}");
        //what the order's customer could book: a slot in any cart, the customer's own included, is taken
        return await productReservationService.GetAvailability(product, customer, from, to, null, null);
    }

    //the reservation as the storefront's cart item names it: a slot by its id, a range by its store dates kept as
    //instants
    private async Task SetReservation(ShoppingCartItem shoppingCartItem, Product product,
        AddProductToOrderModel model, TimeZoneInfo storeTimeZone)
    {
        if (product.IntervalUnitId == IntervalUnit.Day)
        {
            shoppingCartItem.RentalStartDateUtc = ParseStoreDate(model.ReservationStartDate)?.StoreTimeToUtc(storeTimeZone);
            shoppingCartItem.RentalEndDateUtc = ParseStoreDate(model.ReservationEndDate)?.StoreTimeToUtc(storeTimeZone);
            return;
        }

        shoppingCartItem.ReservationId = model.ReservationId;
        //the validator refuses a slot that is gone or of another product
        var slot = await productReservationService.GetProductReservation(model.ReservationId);
        if (slot == null || slot.ProductId != product.Id)
            return;

        shoppingCartItem.RentalStartDateUtc = slot.Date;
        shoppingCartItem.Parameter = slot.Parameter;
        shoppingCartItem.Duration = slot.Duration;
    }

    private static DateTime? ParseStoreDate(string? date)
    {
        return DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
            out var value)
            ? value
            : null;
    }
}
