using FluentValidation;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Domain.Catalog;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;

namespace Grand.Business.Checkout.Validators;

public record ShoppingCartInventoryProductValidatorRecord(
    Customer Customer,
    Product Product,
    ShoppingCartItem ShoppingCartItem,
    Language Language);

public class ShoppingCartInventoryProductValidator : AbstractValidator<ShoppingCartInventoryProductValidatorRecord>
{
    public ShoppingCartInventoryProductValidator(ITranslationService translationService, IProductService productService,
        IStockQuantityService stockQuantityService, ShoppingCartSettings shoppingCartSettings)
    {
        RuleFor(x => x).CustomAsync(async (value, context, ct) =>
        {
            //quantity validation
            var hasQtyWarnings = false;
            if (value.ShoppingCartItem.Quantity < value.Product.OrderMinimumQuantity)
            {
                context.AddFailure(string.Format(translationService.GetResource("ShoppingCart.MinimumQuantity", value.Language.Id),
                    value.Product.OrderMinimumQuantity));
                hasQtyWarnings = true;
            }

            if (value.ShoppingCartItem.Quantity > value.Product.OrderMaximumQuantity)
            {
                context.AddFailure(string.Format(translationService.GetResource("ShoppingCart.MaximumQuantity", value.Language.Id),
                    value.Product.OrderMaximumQuantity));
                hasQtyWarnings = true;
            }

            var allowedQuantities = value.Product.ParseAllowedQuantities();
            if (allowedQuantities.Length > 0 && !allowedQuantities.Contains(value.ShoppingCartItem.Quantity))
                context.AddFailure(string.Format(translationService.GetResource("ShoppingCart.AllowedQuantities", value.Language.Id),
                    string.Join(", ", allowedQuantities)));

            if (shoppingCartSettings.AllowToSelectWarehouse && string.IsNullOrEmpty(value.ShoppingCartItem.WarehouseId))
                context.AddFailure(translationService.GetResource("ShoppingCart.RequiredWarehouse", value.Language.Id));

            var warehouseId = !string.IsNullOrEmpty(value.ShoppingCartItem.WarehouseId)
                ? value.ShoppingCartItem.WarehouseId
                : "";

            //a bundle is sold whole: a deleted, unpublished or unavailable product of it would be paid for and not delivered
            if (value.Product.ProductTypeId == ProductType.BundledProduct)
                foreach (var item in value.Product.BundleProducts)
                {
                    var bundleProduct = await productService.GetProductById(item.ProductId);
                    if (bundleProduct is { Published: true } && bundleProduct.IsAvailable()) continue;

                    context.AddFailure(translationService.GetResource("ShoppingCart.BundleProduct.Unavailable", value.Language.Id));
                    break;
                }

            if (!hasQtyWarnings)
                switch (value.Product.ManageInventoryMethodId)
                {
                    case ManageInventoryMethod.ManageStock:
                    {
                        var qty = value.ShoppingCartItem.Quantity + await OtherLinesQuantity(productService,
                            shoppingCartSettings, value, value.Product, warehouseId);

                        var stock = stockQuantityService.CheckStock(value.Product, qty,
                            value.ShoppingCartItem.Attributes, StockWarehouse(value.Product, warehouseId));
                        if (!stock.Covered)
                            context.AddFailure(stock.StockQuantity <= 0
                                ? translationService.GetResource("ShoppingCart.OutOfStock", value.Language.Id)
                                : string.Format(
                                    translationService.GetResource("ShoppingCart.QuantityExceedsStock", value.Language.Id),
                                    stock.StockQuantity));
                    }
                        break;
                    case ManageInventoryMethod.ManageStockByBundleProducts:
                    {
                        foreach (var item in value.Product.BundleProducts)
                        {
                            var p1 = await productService.GetProductById(item.ProductId);
                            if (p1 is not { BackorderModeId: BackorderMode.NoBackorders }) continue;

                            //a combination is chosen per line, so only stock managed on the product itself is shared
                            var qty = value.ShoppingCartItem.Quantity * item.Quantity;
                            if (p1.ManageInventoryMethodId == ManageInventoryMethod.ManageStock)
                                qty += await OtherLinesQuantity(productService, shoppingCartSettings, value, p1,
                                    warehouseId);

                            var stock = stockQuantityService.CheckStock(p1, qty,
                                value.ShoppingCartItem.Attributes, StockWarehouse(p1, warehouseId));
                            if (stock.Covered) continue;

                            if (stock.CombinationMissing)
                                context.AddFailure(translationService.GetResource("ShoppingCart.Combination.NotExist", value.Language.Id));
                            else if (p1.ManageInventoryMethodId == ManageInventoryMethod.ManageStock || stock.StockQuantity <= 0)
                                context.AddFailure(string.Format(
                                    translationService.GetResource("ShoppingCart.OutOfStock.BundleProduct", value.Language.Id),
                                    p1.Name));
                            else
                                context.AddFailure(string.Format(
                                    translationService.GetResource(
                                        "ShoppingCart.QuantityExceedsStock.BundleProduct", value.Language.Id), p1.Name,
                                    stock.StockQuantity));
                        }
                    }
                        break;
                    case ManageInventoryMethod.ManageStockByAttributes:
                    {
                        var stock = stockQuantityService.CheckStock(value.Product, value.ShoppingCartItem.Quantity,
                            value.ShoppingCartItem.Attributes, StockWarehouse(value.Product, warehouseId));
                        if (stock.CombinationMissing)
                            context.AddFailure(translationService.GetResource("ShoppingCart.Combination.NotExist", value.Language.Id));
                        else if (!stock.Covered)
                            context.AddFailure(stock.StockQuantity <= 0
                                ? translationService.GetResource("ShoppingCart.OutOfStock", value.Language.Id)
                                : string.Format(
                                    translationService.GetResource("ShoppingCart.QuantityExceedsStock", value.Language.Id),
                                    stock.StockQuantity));
                    }
                        break;
                }
        });
    }

    /// <summary>
    ///     The warehouse to check the stock of, by the rule the order reserves with: a product kept in one warehouse
    ///     has all its stock there, also when the cart line names the store's default warehouse
    /// </summary>
    private static string StockWarehouse(Product product, string warehouseId)
    {
        return product.UseMultipleWarehouses ? warehouseId : "";
    }

    /// <summary>
    ///     Quantity of the product the customer's other lines of the same cart take, in the stores one order takes
    ///     lines from: its own lines and the bundles holding it. A line of another warehouse counts only when the
    ///     product has no stock per warehouse.
    /// </summary>
    private static async Task<int> OtherLinesQuantity(IProductService productService,
        ShoppingCartSettings shoppingCartSettings, ShoppingCartInventoryProductValidatorRecord value,
        Product stockProduct, string warehouseId)
    {
        var quantity = 0;
        var lines = value.Customer.ShoppingCartItems
            .LimitPerStore(shoppingCartSettings.SharedCartBetweenStores, value.ShoppingCartItem.StoreId)
            .Where(x => x.ShoppingCartTypeId == value.ShoppingCartItem.ShoppingCartTypeId &&
                        (!stockProduct.UseMultipleWarehouses || (x.WarehouseId ?? "") == warehouseId) &&
                        x.Id != value.ShoppingCartItem.Id);
        foreach (var line in lines)
        {
            if (line.ProductId == stockProduct.Id)
            {
                quantity += line.Quantity;
                continue;
            }

            var product = await productService.GetProductById(line.ProductId);
            if (product is not { ManageInventoryMethodId: ManageInventoryMethod.ManageStockByBundleProducts }) continue;

            quantity += product.BundleProducts.Where(x => x.ProductId == stockProduct.Id)
                .Sum(x => line.Quantity * x.Quantity);
        }

        return quantity;
    }
}