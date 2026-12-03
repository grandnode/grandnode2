using Grand.Business.Catalog.Services.Products;
using Grand.Business.Checkout.Validators;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Validators;

[TestClass]
public class ShoppingCartInventoryProductValidatorTests
{
    private static readonly Language Language = new() { Id = "lang1" };
    private Mock<IProductService> _productServiceMock;
    private readonly ShoppingCartSettings _shoppingCartSettings = new();
    private ShoppingCartInventoryProductValidator _validator;

    public ShoppingCartInventoryProductValidatorTests()
    {
        //the resource name comes back as the message, so a test can tell the warnings apart
        var translationService = new Mock<ITranslationService>();
        translationService.Setup(x => x.GetResource(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<bool>())).Returns((string name, string _, string _, bool _) => name);
        _productServiceMock = new Mock<IProductService>();
        _validator = new ShoppingCartInventoryProductValidator(translationService.Object, _productServiceMock.Object,
            new StockQuantityService(), _shoppingCartSettings);
    }

    private async Task<IList<string>> Validate(Product product, int quantity, Customer? customer = null,
        IList<CustomAttribute>? attributes = null, string? warehouseId = null)
    {
        product.OrderMinimumQuantity = 1;
        product.OrderMaximumQuantity = 100;
        var result = await _validator.ValidateAsync(new ShoppingCartInventoryProductValidatorRecord(
            customer ?? new Customer(), product,
            new ShoppingCartItem {
                Id = "line", ProductId = product.Id, Quantity = quantity, Attributes = attributes ?? [],
                WarehouseId = warehouseId, ShoppingCartTypeId = ShoppingCartType.ShoppingCart
            },
            Language));
        return result.Errors.Select(x => x.ErrorMessage).ToList();
    }

    private static Product WithCombination(int stock, bool allowOutOfStockOrders = false)
    {
        var product = new Product { Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStockByAttributes };
        product.ProductAttributeCombinations.Add(new ProductAttributeCombination {
            StockQuantity = stock, AllowOutOfStockOrders = allowOutOfStockOrders
        });
        return product;
    }

    private Product Bundle(Product child, int childQuantity, string id = "b")
    {
        child.Published = true;
        _productServiceMock.Setup(x => x.GetProductById(child.Id, false)).ReturnsAsync(child);
        var bundle = new Product {
            Id = id, ProductTypeId = ProductType.BundledProduct,
            ManageInventoryMethodId = ManageInventoryMethod.ManageStockByBundleProducts
        };
        bundle.BundleProducts.Add(new BundleProduct { ProductId = child.Id, Quantity = childQuantity });
        _productServiceMock.Setup(x => x.GetProductById(id, false)).ReturnsAsync(bundle);
        return bundle;
    }

    private static ShoppingCartItem CartLine(string productId, int quantity, string? warehouseId = null,
        string? storeId = null)
    {
        return new ShoppingCartItem {
            Id = "other-" + productId, ProductId = productId, Quantity = quantity, WarehouseId = warehouseId,
            StoreId = storeId, ShoppingCartTypeId = ShoppingCartType.ShoppingCart
        };
    }

    [TestMethod]
    public async Task ManageStock_QuantityAboveStock_QuantityExceedsStock()
    {
        var errors = await Validate(new Product {
            Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 2
        }, 3);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.QuantityExceedsStock" }, errors.ToArray());
    }

    [TestMethod]
    public async Task ManageStock_NothingLeft_OutOfStock()
    {
        var errors = await Validate(new Product {
            Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 1,
            ReservedQuantity = 1
        }, 1);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.OutOfStock" }, errors.ToArray());
    }

    [TestMethod]
    public async Task ManageStock_BackordersAllowed_Valid()
    {
        var errors = await Validate(new Product {
            Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock,
            BackorderModeId = BackorderMode.AllowQtyBelowZero
        }, 5);

        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public async Task ManageStock_OtherCartLinesOfTheProduct_CountToo()
    {
        var customer = new Customer();
        customer.ShoppingCartItems.Add(new ShoppingCartItem {
            Id = "other", ProductId = "p", Quantity = 2, WarehouseId = "",
            ShoppingCartTypeId = ShoppingCartType.ShoppingCart
        });

        var errors = await Validate(new Product {
            Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 3
        }, 2, customer);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.QuantityExceedsStock" }, errors.ToArray());
    }

    [TestMethod]
    public async Task ManageStock_ItemStandingForAnExistingLine_LineCountedOnce()
    {
        //the catalog's add to cart checks the line's total quantity under the line's own id
        var customer = new Customer();
        customer.ShoppingCartItems.Add(new ShoppingCartItem {
            Id = "line", ProductId = "p", Quantity = 5, ShoppingCartTypeId = ShoppingCartType.ShoppingCart
        });

        var errors = await Validate(new Product {
            Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 10
        }, 6, customer);

        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public async Task ManageStock_OneStock_LineInAnotherWarehouseCountsToo()
    {
        var customer = new Customer();
        customer.ShoppingCartItems.Add(CartLine("p", 5, "w2"));

        var errors = await Validate(new Product {
            Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6
        }, 3, customer, warehouseId: "w1");

        CollectionAssert.AreEqual(new[] { "ShoppingCart.QuantityExceedsStock" }, errors.ToArray());
    }

    [TestMethod]
    public async Task ManageStock_StockPerWarehouse_LineInAnotherWarehouseNotCounted()
    {
        var product = new Product {
            Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, UseMultipleWarehouses = true
        };
        product.ProductWarehouseInventory.Add(new ProductWarehouseInventory { WarehouseId = "w1", StockQuantity = 6 });
        product.ProductWarehouseInventory.Add(new ProductWarehouseInventory { WarehouseId = "w2", StockQuantity = 6 });
        var customer = new Customer();
        customer.ShoppingCartItems.Add(CartLine("p", 5, "w2"));

        var errors = await Validate(product, 3, customer, warehouseId: "w1");

        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public async Task ManageStock_CartSharedBetweenStores_LineOfAnotherStoreCountsToo()
    {
        _shoppingCartSettings.SharedCartBetweenStores = true;
        var customer = new Customer();
        customer.ShoppingCartItems.Add(CartLine("p", 5, storeId: "s2"));

        var errors = await Validate(new Product {
            Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6
        }, 3, customer);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.QuantityExceedsStock" }, errors.ToArray());
    }

    [TestMethod]
    public async Task ManageStock_CartPerStore_LineOfAnotherStoreNotCounted()
    {
        var customer = new Customer();
        customer.ShoppingCartItems.Add(CartLine("p", 5, storeId: "s2"));

        var errors = await Validate(new Product {
            Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6
        }, 3, customer);

        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public async Task ManageStock_ProductKeptInAnotherWarehouse_ChecksItsStock()
    {
        //the line names the store's default warehouse, the product keeps all its stock in its own one
        var errors = await Validate(new Product {
            Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6,
            WarehouseId = "w2"
        }, 3, warehouseId: "w1");

        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public async Task ByAttributes_ProductKeptInAnotherWarehouse_ChecksItsCombinationStock()
    {
        var product = WithCombination(5);
        product.WarehouseId = "w2";

        var errors = await Validate(product, 2, attributes: new List<CustomAttribute>(), warehouseId: "w1");

        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public async Task ManageStock_BundleLineHoldingTheProduct_CountsToo()
    {
        var product = new Product {
            Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6
        };
        Bundle(product, 1);
        var customer = new Customer();
        customer.ShoppingCartItems.Add(CartLine("b", 3));

        var errors = await Validate(product, 5, customer);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.QuantityExceedsStock" }, errors.ToArray());
    }

    [TestMethod]
    public async Task ByAttributes_NoCombination_CombinationNotExist()
    {
        var product = new Product { Id = "p", ManageInventoryMethodId = ManageInventoryMethod.ManageStockByAttributes };

        var errors = await Validate(product, 1, attributes: new List<CustomAttribute>());

        CollectionAssert.AreEqual(new[] { "ShoppingCart.Combination.NotExist" }, errors.ToArray());
    }

    [TestMethod]
    public async Task ByAttributes_CombinationEmpty_OutOfStock()
    {
        var errors = await Validate(WithCombination(0), 1, attributes: new List<CustomAttribute>());

        CollectionAssert.AreEqual(new[] { "ShoppingCart.OutOfStock" }, errors.ToArray());
    }

    [TestMethod]
    public async Task ByAttributes_QuantityAboveCombinationStock_QuantityExceedsStock()
    {
        var errors = await Validate(WithCombination(1), 2, attributes: new List<CustomAttribute>());

        CollectionAssert.AreEqual(new[] { "ShoppingCart.QuantityExceedsStock" }, errors.ToArray());
    }

    [TestMethod]
    public async Task ByAttributes_OutOfStockOrdersAllowed_Valid()
    {
        var errors = await Validate(WithCombination(0, true), 2, attributes: new List<CustomAttribute>());

        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public async Task Bundle_ChildShort_OutOfStockBundleProduct()
    {
        var child = new Product {
            Id = "c", Name = "child", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 3
        };

        var errors = await Validate(Bundle(child, 2), 2);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.OutOfStock.BundleProduct" }, errors.ToArray());
    }

    [TestMethod]
    public async Task Bundle_StandaloneLineOfTheChild_CountsToo()
    {
        var child = new Product {
            Id = "c", Name = "child", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6
        };
        var customer = new Customer();
        customer.ShoppingCartItems.Add(CartLine("c", 5));

        var errors = await Validate(Bundle(child, 1), 3, customer);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.OutOfStock.BundleProduct" }, errors.ToArray());
    }

    [TestMethod]
    public async Task Bundle_TwoBundlesSharingTheChild_CountTogether()
    {
        var child = new Product {
            Id = "c", Name = "child", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6
        };
        Bundle(child, 2, "b2");
        var customer = new Customer();
        customer.ShoppingCartItems.Add(CartLine("b2", 2));

        var errors = await Validate(Bundle(child, 1), 3, customer);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.OutOfStock.BundleProduct" }, errors.ToArray());
    }

    [TestMethod]
    public async Task Bundle_OtherLinesWithinTheChildStock_Valid()
    {
        var child = new Product {
            Id = "c", Name = "child", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6
        };
        var customer = new Customer();
        customer.ShoppingCartItems.Add(CartLine("c", 3));

        var errors = await Validate(Bundle(child, 1), 3, customer);

        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public async Task Bundle_ChildStockPerWarehouse_LineInAnotherWarehouseNotCounted()
    {
        var child = new Product {
            Id = "c", Name = "child", ManageInventoryMethodId = ManageInventoryMethod.ManageStock,
            UseMultipleWarehouses = true
        };
        child.ProductWarehouseInventory.Add(new ProductWarehouseInventory { WarehouseId = "w1", StockQuantity = 6 });
        child.ProductWarehouseInventory.Add(new ProductWarehouseInventory { WarehouseId = "w2", StockQuantity = 6 });
        var customer = new Customer();
        customer.ShoppingCartItems.Add(CartLine("c", 5, "w2"));

        var errors = await Validate(Bundle(child, 1), 3, customer, warehouseId: "w1");

        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public async Task Bundle_ChildWithOneStock_LineInAnotherWarehouseCountsToo()
    {
        var child = new Product {
            Id = "c", Name = "child", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6
        };
        var customer = new Customer();
        customer.ShoppingCartItems.Add(CartLine("c", 5, "w2"));

        var errors = await Validate(Bundle(child, 1), 3, customer, warehouseId: "w1");

        CollectionAssert.AreEqual(new[] { "ShoppingCart.OutOfStock.BundleProduct" }, errors.ToArray());
    }

    [TestMethod]
    public async Task Bundle_ChildKeptInAnotherWarehouse_ChecksItsStock()
    {
        var child = new Product {
            Id = "c", Name = "child", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6,
            WarehouseId = "w2"
        };

        var errors = await Validate(Bundle(child, 1), 3, warehouseId: "w1");

        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public async Task Bundle_ChildWithBackorders_Valid()
    {
        var child = WithCombination(0);
        child.Id = "c";
        child.BackorderModeId = BackorderMode.AllowQtyBelowZero;

        var errors = await Validate(Bundle(child, 2), 1, attributes: new List<CustomAttribute>());

        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public async Task Bundle_ChildCombinationShort_QuantityExceedsStockBundleProduct()
    {
        var child = WithCombination(3);
        child.Id = "c";

        var errors = await Validate(Bundle(child, 2), 2, attributes: new List<CustomAttribute>());

        CollectionAssert.AreEqual(new[] { "ShoppingCart.QuantityExceedsStock.BundleProduct" }, errors.ToArray());
    }

    [TestMethod]
    public async Task Bundle_ChildWithoutCombination_CombinationNotExist()
    {
        var child = new Product { Id = "c", ManageInventoryMethodId = ManageInventoryMethod.ManageStockByAttributes };

        var errors = await Validate(Bundle(child, 1), 1, attributes: new List<CustomAttribute>());

        CollectionAssert.AreEqual(new[] { "ShoppingCart.Combination.NotExist" }, errors.ToArray());
    }

    [TestMethod]
    public async Task Bundle_ChildDeleted_BundleProductUnavailable()
    {
        var bundle = new Product {
            Id = "b", ProductTypeId = ProductType.BundledProduct,
            ManageInventoryMethodId = ManageInventoryMethod.ManageStockByBundleProducts
        };
        bundle.BundleProducts.Add(new BundleProduct { ProductId = "deleted", Quantity = 1 });

        var errors = await Validate(bundle, 1);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.BundleProduct.Unavailable" }, errors.ToArray());
    }

    [TestMethod]
    public async Task Bundle_ChildUnpublished_BundleProductUnavailable()
    {
        var child = new Product {
            Id = "c", Name = "child", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6
        };
        var bundle = Bundle(child, 1);
        child.Published = false;

        var errors = await Validate(bundle, 1);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.BundleProduct.Unavailable" }, errors.ToArray());
    }

    [TestMethod]
    public async Task Bundle_ChildOutsideItsAvailabilityDates_BundleProductUnavailable()
    {
        var child = new Product {
            Id = "c", Name = "child", ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 6,
            AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(-1)
        };

        var errors = await Validate(Bundle(child, 1), 1);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.BundleProduct.Unavailable" }, errors.ToArray());
    }

    [TestMethod]
    public async Task Bundle_OwnStock_ChildDeleted_BundleProductUnavailable()
    {
        var bundle = new Product {
            Id = "b", ProductTypeId = ProductType.BundledProduct,
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock, StockQuantity = 10
        };
        bundle.BundleProducts.Add(new BundleProduct { ProductId = "deleted", Quantity = 1 });
        bundle.BundleProducts.Add(new BundleProduct { ProductId = "also-deleted", Quantity = 1 });

        var errors = await Validate(bundle, 1);

        CollectionAssert.AreEqual(new[] { "ShoppingCart.BundleProduct.Unavailable" }, errors.ToArray());
    }

    [TestMethod]
    public async Task Bundle_OwnStock_ChildrenAvailable_Valid()
    {
        var child = new Product { Id = "c", Name = "child" };
        var bundle = Bundle(child, 1);
        bundle.ManageInventoryMethodId = ManageInventoryMethod.ManageStock;
        bundle.StockQuantity = 10;

        var errors = await Validate(bundle, 1);

        Assert.IsEmpty(errors);
    }
}
