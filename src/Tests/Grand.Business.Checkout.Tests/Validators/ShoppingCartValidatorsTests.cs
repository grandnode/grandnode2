using Grand.Business.Catalog.Services.Products;
using Grand.Business.Checkout.Validators;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.CheckoutAttributes;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Common.Security;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Permissions;
using Grand.Domain.Stores;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Validators;

[TestClass]
public class ShoppingCartValidatorsTests
{
    private static readonly Language Language = new() { Id = "lang1" };
    private Mock<IAclService> _aclServiceMock;
    private Mock<IGroupService> _groupServiceMock;
    private Mock<ICheckoutAttributeParser> _checkoutAttributeParserMock;
    private Mock<ICheckoutAttributeService> _checkoutAttributeServiceMock;
    private Mock<IPermissionService> _permissionServiceMock;
    private Mock<IProductAttributeService> _productAttributeService;
    private Mock<IProductReservationService> _productReservationServiceMock;
    private Mock<IProductService> _productServiceMock;
    private IStockQuantityService _stockQuantityService;
    private Mock<ITranslationService> _translationServiceMock;

    public ShoppingCartValidatorsTests()
    {
        _translationServiceMock = new Mock<ITranslationService>();
        _checkoutAttributeParserMock = new Mock<ICheckoutAttributeParser>();
        _checkoutAttributeServiceMock = new Mock<ICheckoutAttributeService>();
        _productServiceMock = new Mock<IProductService>();
        _aclServiceMock = new Mock<IAclService>();
        _groupServiceMock = new Mock<IGroupService>();
        _productAttributeService = new Mock<IProductAttributeService>();
        _productReservationServiceMock = new Mock<IProductReservationService>();
        _permissionServiceMock = new Mock<IPermissionService>();
        _stockQuantityService = new StockQuantityService();
        _translationServiceMock.Setup(x => x.GetResource(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<bool>())).Returns("Name");
    }

    [TestMethod]
    public void ShoppingCartAuctionValidator_Success()
    {
        //Arrange
        var shoppingCartAuctionValidator = new ShoppingCartAuctionValidator(_translationServiceMock.Object);
        //Act
        var result = shoppingCartAuctionValidator.Validate(new ShoppingCartAuctionValidatorRecord(new Customer(),
            new Product { AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(1) }, new ShoppingCartItem(), 10, Language));
        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public void ShoppingCartAuctionValidator_Fail()
    {
        //Arrange
        var shoppingCartAuctionValidator = new ShoppingCartAuctionValidator(_translationServiceMock.Object);
        //Act
        var result = shoppingCartAuctionValidator.Validate(new ShoppingCartAuctionValidatorRecord(new Customer(),
            new Product { AvailableEndDateTimeUtc = DateTime.UtcNow.AddDays(1), StartPrice = 20 },
            new ShoppingCartItem(), 10, Language));
        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public void ShoppingCartGiftVoucherValidator_Success()
    {
        //Arrange
        var shoppingCartGiftVoucherValidator = new ShoppingCartGiftVoucherValidator(_translationServiceMock.Object);
        var customAttributes = new List<CustomAttribute>();
        customAttributes.Add(new CustomAttribute { Key = "RecipientName", Value = "value" });
        customAttributes.Add(new CustomAttribute { Key = "RecipientEmail", Value = "value@emai.com" });
        customAttributes.Add(new CustomAttribute { Key = "SenderName", Value = "value" });
        customAttributes.Add(new CustomAttribute { Key = "SenderEmail", Value = "value@email.com" });
        customAttributes.Add(new CustomAttribute { Key = "Message", Value = "value" });
        //Act
        var result = shoppingCartGiftVoucherValidator.Validate(new ShoppingCartGiftVoucherValidatorRecord(
            new Customer(), new Product {
                GiftVoucherTypeId = GiftVoucherType.Virtual
            }, new ShoppingCartItem { Attributes = customAttributes }, Language));
        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public void ShoppingCartGiftVoucherValidator_Fail_Wrong_SenderEmail()
    {
        //Arrange
        var shoppingCartGiftVoucherValidator = new ShoppingCartGiftVoucherValidator(_translationServiceMock.Object);
        var customAttributes = new List<CustomAttribute>();
        customAttributes.Add(new CustomAttribute { Key = "RecipientName", Value = "value" });
        customAttributes.Add(new CustomAttribute { Key = "RecipientEmail", Value = "value@emai.com" });
        customAttributes.Add(new CustomAttribute { Key = "SenderName", Value = "value" });
        customAttributes.Add(new CustomAttribute { Key = "SenderEmail", Value = "@email.com" });
        customAttributes.Add(new CustomAttribute { Key = "Message", Value = "value" });
        //Act
        var result = shoppingCartGiftVoucherValidator.Validate(new ShoppingCartGiftVoucherValidatorRecord(
            new Customer(), new Product {
                GiftVoucherTypeId = GiftVoucherType.Virtual
            }, new ShoppingCartItem { Attributes = customAttributes }, Language));
        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartCheckoutAttributesValidator_Success()
    {
        //Arrange
        var shoppingCartCheckoutValidator = new ShoppingCartCheckoutAttributesValidator(_translationServiceMock.Object,
            _checkoutAttributeParserMock.Object, _checkoutAttributeServiceMock.Object);

        _checkoutAttributeParserMock.Setup(x => x.ParseCheckoutAttributes(It.IsAny<IList<CustomAttribute>>()))
            .Returns(() => Task.FromResult((IList<CheckoutAttribute>)new List<CheckoutAttribute> {
                new() {
                    Id = "1", Name = "test", IsRequired = true, AttributeControlTypeId = AttributeControlType.TextBox
                }
            }));

        _checkoutAttributeServiceMock.Setup(x => x.GetAllCheckoutAttributes(It.Is<CatalogAccess>(a => !a.ShowHidden), true))
            .Returns(() => Task.FromResult((IList<CheckoutAttribute>)new List<CheckoutAttribute> {
                new() {
                    Id = "1", Name = "test", IsRequired = true, AttributeControlTypeId = AttributeControlType.TextBox
                }
            }));

        _checkoutAttributeParserMock.Setup(x => x.IsConditionMet(
                It.IsAny<CheckoutAttribute>(), It.IsAny<IList<CustomAttribute>>()))
            .Returns(() => Task.FromResult((bool?)true));

        //Act
        var result = await shoppingCartCheckoutValidator.ValidateAsync(
            new ShoppingCartCheckoutAttributesValidatorRecord(
                new Customer(),
                new Store(),
                new List<ShoppingCartItem> { new() },
                new List<CustomAttribute> { new() { Key = "1", Value = "test" } },
                Language
            ));

        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartCheckoutAttributesValidator_Fail()
    {
        //Arrange
        var shoppingCartCheckoutValidator = new ShoppingCartCheckoutAttributesValidator(_translationServiceMock.Object,
            _checkoutAttributeParserMock.Object, _checkoutAttributeServiceMock.Object);

        _checkoutAttributeParserMock.Setup(x => x.ParseCheckoutAttributes(It.IsAny<IList<CustomAttribute>>()))
            .Returns(() => Task.FromResult((IList<CheckoutAttribute>)new List<CheckoutAttribute> {
                new() {
                    Id = "1", Name = "test", IsRequired = true, AttributeControlTypeId = AttributeControlType.TextBox,
                    ValidationMinLength = 10
                }
            }));

        _checkoutAttributeServiceMock.Setup(x => x.GetAllCheckoutAttributes(It.Is<CatalogAccess>(a => !a.ShowHidden), true))
            .Returns(() => Task.FromResult((IList<CheckoutAttribute>)new List<CheckoutAttribute> {
                new() {
                    Id = "1", Name = "test", IsRequired = true, AttributeControlTypeId = AttributeControlType.TextBox,
                    ValidationMinLength = 10
                }
            }));

        _checkoutAttributeParserMock.Setup(x => x.IsConditionMet(
                It.IsAny<CheckoutAttribute>(), It.IsAny<IList<CustomAttribute>>()))
            .Returns(() => Task.FromResult((bool?)true));

        //Act
        var result = await shoppingCartCheckoutValidator.ValidateAsync(
            new ShoppingCartCheckoutAttributesValidatorRecord(
                new Customer(),
                new Store(),
                new List<ShoppingCartItem> { new() },
                new List<CustomAttribute> { new() { Key = "1", Value = "" } },
                Language
            ));

        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartInventoryProductValidator_Success()
    {
        //Arrange
        var shoppingCartInventoryValidator = new ShoppingCartInventoryProductValidator(_translationServiceMock.Object,
            _productServiceMock.Object, _stockQuantityService, new ShoppingCartSettings());

        //Act
        var result = await shoppingCartInventoryValidator.ValidateAsync(new ShoppingCartInventoryProductValidatorRecord(
            new Customer(),
            new Product {
                Id = "1", StockQuantity = 1, OrderMinimumQuantity = 1, OrderMaximumQuantity = 10,
                ManageInventoryMethodId = ManageInventoryMethod.ManageStock
            },
            new ShoppingCartItem { ProductId = "1", Quantity = 1 },
            Language
        ));

        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartInventoryProductValidator_Fail()
    {
        //Arrange
        var shoppingCartInventoryValidator = new ShoppingCartInventoryProductValidator(_translationServiceMock.Object,
            _productServiceMock.Object, _stockQuantityService, new ShoppingCartSettings());

        //Act
        var result = await shoppingCartInventoryValidator.ValidateAsync(new ShoppingCartInventoryProductValidatorRecord(
            new Customer(),
            new Product {
                Id = "1", StockQuantity = 0, OrderMinimumQuantity = 1, OrderMaximumQuantity = 10,
                ManageInventoryMethodId = ManageInventoryMethod.ManageStock
            },
            new ShoppingCartItem { ProductId = "1", Quantity = 1 },
            Language
        ));

        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartItemAttributeValidator_Success()
    {
        //Arrange
        var shoppingCartItemAttributeValidator = new ShoppingCartItemAttributeValidator(_translationServiceMock.Object,
            _productServiceMock.Object, _productAttributeService.Object);

        _productServiceMock.Setup(x => x.GetProductById(It.IsAny<string>(), false))
            .ReturnsAsync(() => new Product());

        _productAttributeService.Setup(x => x.GetProductAttributeById(It.IsAny<string>()))
            .ReturnsAsync(() => new ProductAttribute { Name = "test" });

        var product = new Product {
            Id = "1", StockQuantity = 1, OrderMinimumQuantity = 1, OrderMaximumQuantity = 10,
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock
        };
        var mapping = new ProductAttributeMapping {
            Id = "1", ProductAttributeId = "1", AttributeControlTypeId = AttributeControlType.DropdownList,
            IsRequired = true
        };
        mapping.ProductAttributeValues.Add(new ProductAttributeValue { Id = "1", Name = "a" });
        product.ProductAttributeMappings.Add(mapping);

        var attributes = new List<CustomAttribute> { new() { Key = "1", Value = "1" } };

        //Act
        var result = await shoppingCartItemAttributeValidator.ValidateAsync(
            new ShoppingCartItemAttributeValidatorRecord(
                new Customer(),
                product,
                new ShoppingCartItem { ProductId = "1", Quantity = 1, Attributes = attributes },
                false,
                Language
            ));

        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartItemAttributeValidator_Fail()
    {
        //Arrange
        var shoppingCartItemAttributeValidator = new ShoppingCartItemAttributeValidator(_translationServiceMock.Object,
            _productServiceMock.Object, _productAttributeService.Object);

        _productServiceMock.Setup(x => x.GetProductById(It.IsAny<string>(), false))
            .ReturnsAsync(() => new Product());

        _productAttributeService.Setup(x => x.GetProductAttributeById(It.IsAny<string>()))
            .ReturnsAsync(() => new ProductAttribute { Name = "test" });

        var product = new Product {
            Id = "1", StockQuantity = 1, OrderMinimumQuantity = 1, OrderMaximumQuantity = 10,
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock
        };
        var mapping = new ProductAttributeMapping {
            Id = "1", ProductAttributeId = "1", AttributeControlTypeId = AttributeControlType.DropdownList,
            IsRequired = true
        };
        mapping.ProductAttributeValues.Add(new ProductAttributeValue { Id = "1", Name = "a" });
        product.ProductAttributeMappings.Add(mapping);

        var attributes = new List<CustomAttribute> { new() { Key = "2" } };

        //Act
        var result = await shoppingCartItemAttributeValidator.ValidateAsync(
            new ShoppingCartItemAttributeValidatorRecord(
                new Customer(),
                product,
                new ShoppingCartItem { ProductId = "1", Quantity = 1, Attributes = attributes },
                false,
                Language
            ));

        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartRequiredProductValidator_Success()
    {
        //Arrange
        var shoppingCartRequiredProductValidator =
            new ShoppingCartRequiredProductValidator(_translationServiceMock.Object, _productServiceMock.Object,
                new ShoppingCartSettings());

        _productServiceMock.Setup(x => x.GetProductById(It.IsAny<string>(), false))
            .ReturnsAsync(() => new Product());

        _productServiceMock.Setup(x => x.GetProductById("1", false))
            .ReturnsAsync(() => new Product { Id = "1", Name = "test" });

        _productServiceMock.Setup(x => x.GetProductById("2", false))
            .ReturnsAsync(() => new Product { Id = "2", Name = "test" });

        var product = new Product {
            Id = "1", StockQuantity = 1, OrderMinimumQuantity = 1, OrderMaximumQuantity = 10,
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock,
            RequireOtherProducts = true,
            RequiredProductIds = "2"
        };
        var customer = new Customer();
        customer.ShoppingCartItems.Add(new ShoppingCartItem
            { ProductId = "2", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1" });
        //Act
        var result = await shoppingCartRequiredProductValidator.ValidateAsync(
            new ShoppingCartRequiredProductValidatorRecord(
                customer,
                "1",
                product,
                new ShoppingCartItem
                    { ProductId = "1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1" },
                Language
            ));

        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartRequiredProductValidator_Fail()
    {
        //Arrange
        var shoppingCartRequiredProductValidator =
            new ShoppingCartRequiredProductValidator(_translationServiceMock.Object, _productServiceMock.Object,
                new ShoppingCartSettings());

        _productServiceMock.Setup(x => x.GetProductById(It.IsAny<string>(), false))
            .ReturnsAsync(() => new Product());

        _productServiceMock.Setup(x => x.GetProductById("1", false))
            .ReturnsAsync(() => new Product { Id = "1", Name = "test" });

        _productServiceMock.Setup(x => x.GetProductById("2", false))
            .ReturnsAsync(() => new Product { Id = "2", Name = "test" });

        var product = new Product {
            Id = "1", StockQuantity = 1, OrderMinimumQuantity = 1, OrderMaximumQuantity = 10,
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock,
            RequireOtherProducts = true,
            RequiredProductIds = "2"
        };
        var customer = new Customer();
        //Act
        var result = await shoppingCartRequiredProductValidator.ValidateAsync(
            new ShoppingCartRequiredProductValidatorRecord(
                customer,
                "1",
                product,
                new ShoppingCartItem
                    { ProductId = "2", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1" },
                Language
            ));

        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_Success()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        _productServiceMock.Setup(x => x.GetProductById(It.IsAny<string>(), false))
            .ReturnsAsync(() => new Product());

        _productServiceMock.Setup(x => x.GetProductById("1", false))
            .ReturnsAsync(() => new Product { Id = "1", Name = "test" });


        _productReservationServiceMock.Setup(x => x.GetCustomerReservationsHelpers(It.IsAny<string>()))
            .Returns(() => Task.FromResult((IList<CustomerReservationsHelper>)new List<CustomerReservationsHelper>
                { new() { Id = "1", CustomerId = "1", ShoppingCartItemId = "2" } }));

        _productReservationServiceMock.Setup(x =>
                x.GetProductReservationsByProductId(It.IsAny<string>(), true, It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), 0, int.MaxValue))
            .Returns(() => Task.FromResult((IPagedList<ProductReservation>)
                new PagedList<ProductReservation> {
                    new() { Id = "1", Date = DateTime.UtcNow.AddDays(4).Date, Resource = "" },
                    new() { Id = "1", Date = DateTime.UtcNow.AddDays(3).Date, Resource = "" },
                    new() { Id = "1", Date = DateTime.UtcNow.AddDays(2).Date, Resource = "" },
                    new() { Id = "1", Date = DateTime.UtcNow.AddDays(1).Date, Resource = "" },
                    new() { Id = "1", Date = DateTime.UtcNow.Date, Resource = "" }
                }
            ));


        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day };

        var customer = new Customer();
        customer.ShoppingCartItems.Add(new ShoppingCartItem {
            Id = "1", ProductId = "2", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1"
        });
        //Act
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(
                customer,
                product,
                new ShoppingCartItem {
                    ProductId = "1",
                    Quantity = 1,
                    ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
                    StoreId = "1",
                    RentalStartDateUtc = DateTime.UtcNow.AddDays(1).Date,
                    RentalEndDateUtc = DateTime.UtcNow.AddDays(2).Date
                },
                Language
            ));

        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_Fail()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        _productServiceMock.Setup(x => x.GetProductById(It.IsAny<string>(), false))
            .ReturnsAsync(() => new Product());

        _productServiceMock.Setup(x => x.GetProductById("1", false))
            .ReturnsAsync(() => new Product { Id = "1", Name = "test" });


        _productReservationServiceMock.Setup(x => x.GetCustomerReservationsHelpers(It.IsAny<string>()))
            .Returns(() => Task.FromResult((IList<CustomerReservationsHelper>)new List<CustomerReservationsHelper>
                { new() { Id = "1", CustomerId = "1", ShoppingCartItemId = "2" } }));

        _productReservationServiceMock.Setup(x =>
                x.GetProductReservationsByProductId(It.IsAny<string>(), true, It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), 0, int.MaxValue))
            .Returns(() => Task.FromResult((IPagedList<ProductReservation>)
                new PagedList<ProductReservation> {
                    new() { Id = "1", Date = DateTime.UtcNow.AddDays(10).Date, Resource = "" },
                    new() { Id = "1", Date = DateTime.UtcNow.AddDays(9).Date, Resource = "" },
                    new() { Id = "1", Date = DateTime.UtcNow.AddDays(8).Date, Resource = "" },
                    new() { Id = "1", Date = DateTime.UtcNow.AddDays(7).Date, Resource = "" }
                }
            ));


        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day };

        var customer = new Customer();
        customer.ShoppingCartItems.Add(new ShoppingCartItem {
            Id = "1", ProductId = "2", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1"
        });
        //Act
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(
                customer,
                product,
                new ShoppingCartItem {
                    ProductId = "1",
                    Quantity = 1,
                    ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
                    StoreId = "1",
                    RentalStartDateUtc = DateTime.UtcNow.AddDays(1).Date,
                    RentalEndDateUtc = DateTime.UtcNow.AddDays(2).Date
                },
                Language
            ));

        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_ReservationsNotStoredAtMidnight_Success()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        _productReservationServiceMock.Setup(x => x.GetCustomerReservationsHelpers(It.IsAny<string>()))
            .Returns(() => Task.FromResult((IList<CustomerReservationsHelper>)new List<CustomerReservationsHelper>()));

        //reservations generated at the store's local midnight are read back with the utc offset in the time part
        _productReservationServiceMock.Setup(x =>
                x.GetProductReservationsByProductId(It.IsAny<string>(), true, It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), 0, int.MaxValue))
            .Returns(() => Task.FromResult((IPagedList<ProductReservation>)
                new PagedList<ProductReservation> {
                    new() { Id = "1", Date = DateTime.UtcNow.AddDays(1).Date.AddHours(22), Resource = "Room 1" },
                    new() { Id = "2", Date = DateTime.UtcNow.AddDays(2).Date.AddHours(22), Resource = "Room 1" },
                    new() { Id = "3", Date = DateTime.UtcNow.AddDays(3).Date.AddHours(22), Resource = "Room 1" }
                }
            ));

        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day };

        //Act - the datepicker always posts midnight
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(
                new Customer(),
                product,
                new ShoppingCartItem {
                    ProductId = "1",
                    Quantity = 1,
                    ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
                    StoreId = "1",
                    RentalStartDateUtc = DateTime.UtcNow.AddDays(1).Date,
                    RentalEndDateUtc = DateTime.UtcNow.AddDays(3).Date
                },
                Language
            ));

        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_HourSlotOfProduct_Success()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        _productReservationServiceMock.Setup(x => x.GetCustomerReservationsHelpers(It.IsAny<string>()))
            .Returns(() => Task.FromResult((IList<CustomerReservationsHelper>)new List<CustomerReservationsHelper>()));
        _productReservationServiceMock.Setup(x => x.GetProductReservation("slot1"))
            .ReturnsAsync(() => new ProductReservation { Id = "slot1", ProductId = "1" });

        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour };

        //Act
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(
                new Customer(),
                product,
                new ShoppingCartItem { ProductId = "1", Quantity = 1, ReservationId = "slot1" },
                Language
            ));

        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_EditedItemKeepsItsOwnSlot_Success()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        var shoppingCartItem = new ShoppingCartItem { Id = "sci1", ProductId = "1", Quantity = 1, ReservationId = "slot1" };
        var customer = new Customer { Id = "c1" };
        customer.ShoppingCartItems.Add(shoppingCartItem);
        _productReservationServiceMock.Setup(x => x.GetCustomerReservationsHelpers("c1"))
            .ReturnsAsync(new List<CustomerReservationsHelper> {
                new() { CustomerId = "c1", ReservationId = "slot1", ShoppingCartItemId = "sci1" }
            });
        _productReservationServiceMock.Setup(x => x.GetProductReservation("slot1"))
            .ReturnsAsync(() => new ProductReservation { Id = "slot1", ProductId = "1" });

        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour };

        //Act
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(customer, product, shoppingCartItem, Language));

        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_EditedItemTakesSlotOfAnotherItem_Fail()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        _translationServiceMock.Setup(x => x.GetResource("ShoppingCart.AlreadyReservation",
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).Returns("AlreadyReservation");
        //the item is edited onto slot2, which the customer's other cart item holds
        var shoppingCartItem = new ShoppingCartItem { Id = "sci1", ProductId = "1", Quantity = 1, ReservationId = "slot2" };
        var customer = new Customer { Id = "c1" };
        customer.ShoppingCartItems.Add(shoppingCartItem);
        customer.ShoppingCartItems.Add(new ShoppingCartItem { Id = "sci2", ProductId = "1", Quantity = 1, ReservationId = "slot2" });
        _productReservationServiceMock.Setup(x => x.GetCustomerReservationsHelpers("c1"))
            .ReturnsAsync(new List<CustomerReservationsHelper> {
                new() { CustomerId = "c1", ReservationId = "slot1", ShoppingCartItemId = "sci1" },
                new() { CustomerId = "c1", ReservationId = "slot2", ShoppingCartItemId = "sci2" }
            });
        _productReservationServiceMock.Setup(x => x.GetProductReservation("slot2"))
            .ReturnsAsync(() => new ProductReservation { Id = "slot2", ProductId = "1" });

        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour };

        //Act
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(customer, product, shoppingCartItem, Language));

        //Assert
        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "AlreadyReservation"));
    }

    private (Customer customer, ShoppingCartItem item, Product product) DayItemHolding(string heldSlotId,
        DateTime start, DateTime end, DateTime heldDay, string? heldOrderId)
    {
        var item = new ShoppingCartItem {
            Id = "sci1", ProductId = "1", Quantity = 1, RentalStartDateUtc = start, RentalEndDateUtc = end
        };
        var customer = new Customer { Id = "c1" };
        customer.ShoppingCartItems.Add(item);
        _productReservationServiceMock.Setup(x => x.GetCustomerReservationsHelpers("c1"))
            .ReturnsAsync(new List<CustomerReservationsHelper>());
        _productReservationServiceMock.Setup(x =>
                x.GetProductReservationsByProductId("1", true, start.Date.AddDays(-1), end.Date.AddDays(2), 0, int.MaxValue))
            .ReturnsAsync(new PagedList<ProductReservation> {
                new() { Id = "free1", ProductId = "1", Date = start, Resource = "Tent 1" },
                new() { Id = "free2", ProductId = "1", Date = start.AddDays(1), Resource = "Tent 1" }
            });
        _productReservationServiceMock.Setup(x => x.GetCustomerReservationsHelperBySciId("sci1"))
            .ReturnsAsync(new List<CustomerReservationsHelper> {
                new() { CustomerId = "c1", ReservationId = heldSlotId, ShoppingCartItemId = "sci1" }
            });
        _productReservationServiceMock.Setup(x => x.GetProductReservation(heldSlotId))
            .ReturnsAsync(new ProductReservation
                { Id = heldSlotId, ProductId = "1", Date = heldDay, Resource = "Tent 1", OrderId = heldOrderId });
        _translationServiceMock.Setup(x => x.GetResource("ShoppingCart.Reservation.AlreadyReserved",
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).Returns("AlreadyReserved");
        return (customer, item,
            new Product { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day });
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_DayItemMovedOffALostHold_Success()
    {
        //Arrange - the item held the 1st, which another customer has ordered since; it is edited to free days
        var start = DateTime.UtcNow.AddDays(10).Date;
        var (customer, item, product) = DayItemHolding("old", start, start.AddDays(2),
            DateTime.UtcNow.AddDays(1).Date, "order1");
        var validator = new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
            _productReservationServiceMock.Object);

        //Act
        var result = await validator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(customer, product, item, Language));

        //Assert
        Assert.IsTrue(result.IsValid, string.Join(", ", result.Errors.Select(x => x.ErrorMessage)));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_DayItemHoldOfItsDatesOrdered_Fail()
    {
        //Arrange - the held night within the item's dates was ordered by another customer
        var start = DateTime.UtcNow.AddDays(10).Date;
        var (customer, item, product) = DayItemHolding("held", start, start.AddDays(2), start, "order1");
        var validator = new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
            _productReservationServiceMock.Object);

        //Act
        var result = await validator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(customer, product, item, Language));

        //Assert
        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "AlreadyReserved"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_SlotOfAnotherProduct_Fail()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        _translationServiceMock.Setup(x => x.GetResource("ShoppingCart.Reservation.NoReservationFound",
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).Returns("NoReservationFound");
        _productReservationServiceMock.Setup(x => x.GetCustomerReservationsHelpers(It.IsAny<string>()))
            .Returns(() => Task.FromResult((IList<CustomerReservationsHelper>)new List<CustomerReservationsHelper>()));
        //a vacant slot, but of another (more expensive) product
        _productReservationServiceMock.Setup(x => x.GetProductReservation("slot2"))
            .ReturnsAsync(() => new ProductReservation { Id = "slot2", ProductId = "2" });

        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour };

        //Act
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product,
                new ShoppingCartItem { ProductId = "1", Quantity = 1, ReservationId = "slot2" }, Language));

        //Assert
        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "NoReservationFound"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_DayProductWithSlotId_Fail()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        _translationServiceMock.Setup(x => x.GetResource("ShoppingCart.Reservation.NoReservationFound",
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).Returns("NoReservationFound");
        //a slot of the same product, already ordered by another customer
        _productReservationServiceMock.Setup(x => x.GetProductReservation("slot2"))
            .ReturnsAsync(() => new ProductReservation { Id = "slot2", ProductId = "1", OrderId = "order1" });

        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Day };
        var shoppingCartItem = new ShoppingCartItem {
            ProductId = "1", Quantity = 1, ReservationId = "slot2",
            RentalStartDateUtc = DateTime.UtcNow.AddDays(1).Date,
            RentalEndDateUtc = DateTime.UtcNow.AddDays(2).Date
        };

        //Act
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product, shoppingCartItem, Language));

        //Assert
        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "NoReservationFound"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_HourProductWithEndDate_Fail()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        _translationServiceMock.Setup(x => x.GetResource("ShoppingCart.Reservation.NoReservationFound",
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).Returns("NoReservationFound");
        _productReservationServiceMock.Setup(x => x.GetProductReservation("slot1"))
            .ReturnsAsync(() => new ProductReservation { Id = "slot1", ProductId = "1" });

        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour };
        //an end date would book every vacant slot up to it
        var shoppingCartItem = new ShoppingCartItem {
            ProductId = "1", Quantity = 1, ReservationId = "slot1",
            RentalStartDateUtc = DateTime.UtcNow.AddDays(1).Date,
            RentalEndDateUtc = DateTime.UtcNow.AddDays(30).Date
        };

        //Act
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product, shoppingCartItem, Language));

        //Assert
        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "NoReservationFound"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_HourSlotAlreadyOrdered_Fail()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        _translationServiceMock.Setup(x => x.GetResource("ShoppingCart.Reservation.AlreadyReserved",
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).Returns("AlreadyReserved");
        _productReservationServiceMock.Setup(x => x.GetCustomerReservationsHelpers(It.IsAny<string>()))
            .Returns(() => Task.FromResult((IList<CustomerReservationsHelper>)new List<CustomerReservationsHelper>()));
        _productReservationServiceMock.Setup(x => x.GetProductReservation("slot1"))
            .ReturnsAsync(() => new ProductReservation { Id = "slot1", ProductId = "1", OrderId = "order1" });

        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour };

        //Act
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product,
                new ShoppingCartItem { ProductId = "1", Quantity = 1, ReservationId = "slot1" }, Language));

        //Assert
        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "AlreadyReserved"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_QuantityAboveOne_Fail()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        _translationServiceMock.Setup(x => x.GetResource("ShoppingCart.Reservation.QuantityMustBeOne",
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).Returns("QuantityMustBeOne");
        _productReservationServiceMock.Setup(x => x.GetProductReservation("slot1"))
            .ReturnsAsync(() => new ProductReservation { Id = "slot1", ProductId = "1" });

        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour };

        //Act - one slot is booked, three would be paid for
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product,
                new ShoppingCartItem { ProductId = "1", Quantity = 3, ReservationId = "slot1" }, Language));

        //Assert
        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "QuantityMustBeOne"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_HourSlotDeleted_Fail()
    {
        //Arrange
        var shoppingCartReservationProductValidator =
            new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
                _productReservationServiceMock.Object);

        _translationServiceMock.Setup(x => x.GetResource("ShoppingCart.Reservation.ReservationDeleted",
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).Returns("ReservationDeleted");
        _productReservationServiceMock.Setup(x => x.GetProductReservation("slot1"))
            .ReturnsAsync(() => null);

        var product = new Product
            { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = IntervalUnit.Hour };

        //Act
        var result = await shoppingCartReservationProductValidator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product,
                new ShoppingCartItem { ProductId = "1", Quantity = 1, ReservationId = "slot1" }, Language));

        //Assert
        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "ReservationDeleted"));
    }

    [TestMethod]
    public async Task ShoppingCartCommonWarningsValidator_Success()
    {
        //Arrange
        var shoppingCartCommonWarningsValidator = new ShoppingCartCommonWarningsValidator(
            _translationServiceMock.Object, _permissionServiceMock.Object, new ShoppingCartSettings {
                MiniCartProductNumber = 1,
                MaximumShoppingCartItems = 100
            });
        _permissionServiceMock.Setup(x => x.Authorize(It.IsAny<Permission>(), It.IsAny<Customer>()))
            .Returns(async () => await Task.FromResult(true));

        var product = new Product {
            Id = "1", StockQuantity = 1, OrderMinimumQuantity = 1, OrderMaximumQuantity = 10,
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock
        };
        var customer = new Customer();
        customer.ShoppingCartItems.Add(new ShoppingCartItem
            { ProductId = "2", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1" });
        //Act
        var result = await shoppingCartCommonWarningsValidator.ValidateAsync(
            new ShoppingCartCommonWarningsValidatorRecord(
                customer,
                new List<ShoppingCartItem> {
                    new() {
                        ProductId = "1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1"
                    }
                },
                product, ShoppingCartType.ShoppingCart, null, null, 1, "", Language)
        );

        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartCommonWarningsValidator_Fail()
    {
        //Arrange
        var shoppingCartCommonWarningsValidator = new ShoppingCartCommonWarningsValidator(
            _translationServiceMock.Object, _permissionServiceMock.Object, new ShoppingCartSettings {
                MiniCartProductNumber = 1,
                MaximumShoppingCartItems = 100
            });
        _permissionServiceMock.Setup(x => x.Authorize(It.IsAny<Permission>(), It.IsAny<Customer>()))
            .Returns(async () => await Task.FromResult(false));

        var product = new Product {
            Id = "1", StockQuantity = 1, OrderMinimumQuantity = 1, OrderMaximumQuantity = 10,
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock
        };
        var customer = new Customer();
        customer.ShoppingCartItems.Add(new ShoppingCartItem
            { ProductId = "2", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1" });
        //Act
        var result = await shoppingCartCommonWarningsValidator.ValidateAsync(
            new ShoppingCartCommonWarningsValidatorRecord(
                customer,
                new List<ShoppingCartItem> {
                    new() {
                        ProductId = "1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1"
                    }
                },
                product, ShoppingCartType.ShoppingCart, null, null, 1, "", Language)
        );

        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartStandardValidator_Success()
    {
        //Arrange
        var shoppingCartStandardValidator =
            new ShoppingCartStandardValidator(_translationServiceMock.Object, _aclServiceMock.Object);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(() => true);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(() => true);

        var product = new Product {
            Id = "1",
            Published = true
        };
        var customer = new Customer();
        //Act
        var result = await shoppingCartStandardValidator.ValidateAsync(new ShoppingCartStandardValidatorRecord(
            customer,
            product,
            new ShoppingCartItem
                { ProductId = "1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1" },
            Language
        ));

        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartStandardValidator_WritesWarningsInTheGivenLanguage()
    {
        //Arrange
        var shoppingCartStandardValidator =
            new ShoppingCartStandardValidator(_translationServiceMock.Object, _aclServiceMock.Object);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(() => true);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(() => true);
        _translationServiceMock.Setup(x => x.GetResource("ShoppingCart.ProductUnpublished", "lang-pl", It.IsAny<string>(),
            It.IsAny<bool>())).Returns("Produkt niedostępny");

        //Act
        var result = await shoppingCartStandardValidator.ValidateAsync(new ShoppingCartStandardValidatorRecord(
            new Customer(),
            new Product { Id = "1", Published = false },
            new ShoppingCartItem { ProductId = "1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart },
            new Language { Id = "lang-pl" }));

        //Assert
        Assert.AreEqual("Produkt niedostępny", result.Errors.Single().ErrorMessage);
    }

    [TestMethod]
    public async Task ShoppingCartStandardValidator_Fail()
    {
        //Arrange
        var shoppingCartStandardValidator =
            new ShoppingCartStandardValidator(_translationServiceMock.Object, _aclServiceMock.Object);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(() => false);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(() => true);

        var product = new Product {
            Id = "1",
            Published = true
        };
        var customer = new Customer();
        //Act
        var result = await shoppingCartStandardValidator.ValidateAsync(new ShoppingCartStandardValidatorRecord(
            customer,
            product,
            new ShoppingCartItem
                { ProductId = "1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1" },
            Language
        ));

        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartWarningsValidator_Success()
    {
        //Arrange
        var shoppingCartWarningsValidator =
            new ShoppingCartWarningsValidator(_translationServiceMock.Object, _productServiceMock.Object,
                _groupServiceMock.Object);

        _productServiceMock.Setup(x => x.GetProductById(It.IsAny<string>(), false))
            .ReturnsAsync(() => new Product());

        var product = new Product {
            Id = "1", StockQuantity = 1, OrderMinimumQuantity = 1, OrderMaximumQuantity = 10,
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock
        };
        var mapping = new ProductAttributeMapping {
            Id = "1", ProductAttributeId = "1", AttributeControlTypeId = AttributeControlType.DropdownList,
            IsRequired = true
        };
        mapping.ProductAttributeValues.Add(new ProductAttributeValue { Id = "1", Name = "a" });
        product.ProductAttributeMappings.Add(mapping);

        var attributes = new List<CustomAttribute> { new() { Key = "1", Value = "1" } };

        //Act
        var result = await shoppingCartWarningsValidator.ValidateAsync(new ShoppingCartWarningsValidatorRecord(
            new Customer(),
            new Store(),
            new List<ShoppingCartItem> {
                new() { ProductId = "1", Quantity = 1, Attributes = attributes }
            },
            Language
        ));

        //Assert
        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartWarningsValidator_Fail()
    {
        //Arrange
        var shoppingCartWarningsValidator =
            new ShoppingCartWarningsValidator(_translationServiceMock.Object, _productServiceMock.Object,
                _groupServiceMock.Object);

        _productServiceMock.Setup(x => x.GetProductById("1", false))
            .ReturnsAsync(() => new Product
                { IsRecurring = true, RecurringCyclePeriodId = RecurringCyclePeriod.Weeks });
        _productServiceMock.Setup(x => x.GetProductById("2", false))
            .ReturnsAsync(() => new Product { IsRecurring = false });

        var product = new Product {
            Id = "1", StockQuantity = 1, OrderMinimumQuantity = 1, OrderMaximumQuantity = 10,
            ManageInventoryMethodId = ManageInventoryMethod.ManageStock
        };
        var mapping = new ProductAttributeMapping {
            Id = "1", ProductAttributeId = "1", AttributeControlTypeId = AttributeControlType.DropdownList,
            IsRequired = true
        };
        mapping.ProductAttributeValues.Add(new ProductAttributeValue { Id = "1", Name = "a" });
        product.ProductAttributeMappings.Add(mapping);

        var attributes = new List<CustomAttribute> { new() { Key = "1", Value = "1" } };

        //Act
        var result = await shoppingCartWarningsValidator.ValidateAsync(new ShoppingCartWarningsValidatorRecord(
            new Customer(),
            new Store(),
            new List<ShoppingCartItem> {
                new() { ProductId = "1", Quantity = 1, Attributes = attributes },
                new() { ProductId = "2", Quantity = 1, Attributes = attributes }
            },
            Language
        ));

        //Assert
        Assert.IsFalse(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartWarningsValidator_GuestWithRecurringProduct_AddsAccountWarning()
    {
        var result = await ValidateRecurringAccount(isRecurring: true, isGuest: true);

        Assert.AreEqual("Log in to buy it", result.Errors.Single().ErrorMessage);
    }

    [TestMethod]
    public async Task ShoppingCartWarningsValidator_RegisteredWithRecurringProduct_NoAccountWarning()
    {
        var result = await ValidateRecurringAccount(isRecurring: true, isGuest: false);

        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartWarningsValidator_GuestWithStandardProduct_NoAccountWarning()
    {
        var result = await ValidateRecurringAccount(isRecurring: false, isGuest: true);

        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartWarningsValidator_GuestWishlistWithRecurringProduct_NoAccountWarning()
    {
        //a wishlist buys nothing
        var result = await ValidateRecurringAccount(isRecurring: true, isGuest: true, ShoppingCartType.Wishlist);

        Assert.IsTrue(result.IsValid);
    }

    private async Task<FluentValidation.Results.ValidationResult> ValidateRecurringAccount(bool isRecurring,
        bool isGuest, ShoppingCartType cartType = ShoppingCartType.ShoppingCart)
    {
        var customer = new Customer();
        _groupServiceMock.Setup(x => x.IsGuest(customer)).ReturnsAsync(isGuest);
        _translationServiceMock.Setup(x => x.GetResource("ShoppingCart.RecurringProductsRequireAccount", "lang1",
            It.IsAny<string>(), It.IsAny<bool>())).Returns("Log in to buy it");
        _productServiceMock.Setup(x => x.GetProductById(It.IsAny<string>(), false))
            .ReturnsAsync(new Product {
                IsRecurring = isRecurring, RecurringCycleLength = 1, RecurringCyclePeriodId = RecurringCyclePeriod.Months
            });
        var validator = new ShoppingCartWarningsValidator(_translationServiceMock.Object, _productServiceMock.Object,
            _groupServiceMock.Object);

        //two items, so a warning added per item would show twice
        return await validator.ValidateAsync(new ShoppingCartWarningsValidatorRecord(customer, new Store(),
            new List<ShoppingCartItem> {
                new() { ProductId = "1", ShoppingCartTypeId = cartType },
                new() { ProductId = "2", ShoppingCartTypeId = cartType }
            }, Language));
    }
}
