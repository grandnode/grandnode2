using Grand.Business.Catalog.Services.Products;
using Grand.Business.Checkout.Validators;
using Grand.Business.Core.Extensions;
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
    private TimeZoneInfo _storeTimeZone = TimeZoneInfo.Utc;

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

    private ShoppingCartReservationProductValidator ReservationValidator()
    {
        foreach (var key in new[] {
                     "ShoppingCart.Reservation.NoReservationFound", "ShoppingCart.Reservation.QuantityMustBeOne",
                     "ShoppingCart.Reservation.ReservationDeleted", "ShoppingCart.AlreadyReservation",
                     "ShoppingCart.Reservation.AlreadyReserved", "ShoppingCart.Reservation.NoFreeReservationsInThisPeriod",
                     "ShoppingCart.Reservation.ReservationDatesMustBeLaterThanToday"
                 })
            _translationServiceMock.Setup(x => x.GetResource(key, It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<bool>())).Returns(key);
        _productReservationServiceMock.Setup(x => x.GetTimeZone(It.IsAny<Product>())).ReturnsAsync(_storeTimeZone);
        return new ShoppingCartReservationProductValidator(_translationServiceMock.Object,
            _productReservationServiceMock.Object);
    }

    private static Product ReservationProduct(IntervalUnit unit)
    {
        return new Product { Id = "1", ProductTypeId = ProductType.Reservation, IntervalUnitId = unit };
    }

    private static ShoppingCartItem DayItem(int fromDays = 1, int toDays = 2)
    {
        return new ShoppingCartItem {
            Id = "sci1", ProductId = "1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
            RentalStartDateUtc = DateTime.UtcNow.AddDays(fromDays).Date,
            RentalEndDateUtc = DateTime.UtcNow.AddDays(toDays).Date
        };
    }

    private static ShoppingCartItem HourItem(string reservationId = "slot1")
    {
        return new ShoppingCartItem {
            Id = "sci1", ProductId = "1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
            ReservationId = reservationId
        };
    }

    private void SlotOfProduct(string id = "slot1", string productId = "1", string? orderId = "",
        DateTime? date = null)
    {
        _productReservationServiceMock.Setup(x => x.GetProductReservation(id))
            .ReturnsAsync(new ProductReservation {
                Id = id, ProductId = productId, OrderId = orderId, Date = date ?? DateTime.UtcNow.AddDays(1)
            });
    }

    //ten hours behind UTC: the store's today is not the server's for a part of every day
    private static readonly TimeZoneInfo StoreBehindUtc =
        TimeZoneInfo.CreateCustomTimeZone("Store-10", TimeSpan.FromHours(-10), "Store-10", "Store-10");

    private static ShoppingCartItem StoreDayItem(int fromDays, int toDays)
    {
        var today = DateTime.UtcNow.ToStoreTime(StoreBehindUtc).Date;
        return new ShoppingCartItem {
            Id = "sci1", ProductId = "1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
            RentalStartDateUtc = today.AddDays(fromDays).StoreTimeToUtc(StoreBehindUtc),
            RentalEndDateUtc = today.AddDays(toDays).StoreTimeToUtc(StoreBehindUtc)
        };
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_DayRangeStartingStoreToday_Success()
    {
        _storeTimeZone = StoreBehindUtc;
        var item = StoreDayItem(0, 1);
        var product = ReservationProduct(IntervalUnit.Day);
        _productReservationServiceMock.Setup(x => x.CanBook(product, item)).ReturnsAsync(true);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product, item, Language));

        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_DayRangeStartingStoreYesterday_Fail()
    {
        _storeTimeZone = StoreBehindUtc;
        var item = StoreDayItem(-1, 1);
        var product = ReservationProduct(IntervalUnit.Day);
        _productReservationServiceMock.Setup(x => x.CanBook(product, item)).ReturnsAsync(true);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product, item, Language));

        Assert.IsTrue(result.Errors.Any(x =>
            x.ErrorMessage == "ShoppingCart.Reservation.ReservationDatesMustBeLaterThanToday"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_HourSlotInThePast_Fail()
    {
        SlotOfProduct(date: DateTime.UtcNow.AddHours(-1));
        var item = HourItem();
        var product = ReservationProduct(IntervalUnit.Hour);
        _productReservationServiceMock.Setup(x => x.CanBook(product, item)).ReturnsAsync(true);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product, item, Language));

        Assert.IsTrue(result.Errors.Any(x =>
            x.ErrorMessage == "ShoppingCart.Reservation.ReservationDatesMustBeLaterThanToday"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_DayRangeFree_SuccessWithoutAHold()
    {
        var item = DayItem();
        var product = ReservationProduct(IntervalUnit.Day);
        _productReservationServiceMock.Setup(x => x.CanBook(product, item)).ReturnsAsync(true);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer { Id = "c1" }, product, item, Language));

        Assert.IsTrue(result.IsValid);
        //an item being added is held by the cart once it is saved
        _productReservationServiceMock.Verify(x => x.TryHold(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>(),
            It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_DayRangeNotFree_Fail()
    {
        var item = DayItem();
        var product = ReservationProduct(IntervalUnit.Day);
        _productReservationServiceMock.Setup(x => x.CanBook(product, item)).ReturnsAsync(false);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product, item, Language));

        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "ShoppingCart.Reservation.NoFreeReservationsInThisPeriod"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_DayRangeInThePast_FailWithoutAnAvailabilityCheck()
    {
        var item = DayItem(-2, -1);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), ReservationProduct(IntervalUnit.Day),
                item, Language));

        Assert.IsTrue(result.Errors.Any(x =>
            x.ErrorMessage == "ShoppingCart.Reservation.ReservationDatesMustBeLaterThanToday"));
        _productReservationServiceMock.Verify(x => x.CanBook(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_HourSlotOfProduct_Success()
    {
        SlotOfProduct();
        var item = HourItem();
        var product = ReservationProduct(IntervalUnit.Hour);
        _productReservationServiceMock.Setup(x => x.CanBook(product, item)).ReturnsAsync(true);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product, item, Language));

        Assert.IsTrue(result.IsValid);
    }

    private void Resource(string key, string value)
    {
        _translationServiceMock.Setup(x => x.GetResource(key, It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<bool>())).Returns(value);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_DayRangeShorterThanTheMinimum_FailWithTheMinimum()
    {
        var validator = ReservationValidator();
        Resource("ShoppingCart.Reservation.MinimumDays", "At least {0} days");
        var product = ReservationProduct(IntervalUnit.Day);
        product.ReservationMinimumDays = 3;

        var result = await validator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product, DayItem(1, 3), Language));

        Assert.IsFalse(result.IsValid);
        Assert.AreEqual("At least 3 days", result.Errors.Single().ErrorMessage);
        _productReservationServiceMock.Verify(x => x.CanBook(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_HourSlotWithinTheLeadTime_Fail()
    {
        var validator = ReservationValidator();
        Resource("ShoppingCart.Reservation.LeadTime", "At least {0} hours ahead");
        SlotOfProduct(date: DateTime.UtcNow.AddHours(2));
        var product = ReservationProduct(IntervalUnit.Hour);
        product.ReservationLeadTimeHours = 12;

        var result = await validator.ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product, HourItem(), Language));

        Assert.IsFalse(result.IsValid);
        Assert.AreEqual("At least 12 hours ahead", result.Errors.Single().ErrorMessage);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_DayRangeWithinTheRules_Success()
    {
        var product = ReservationProduct(IntervalUnit.Day);
        product.ReservationMinimumDays = 2;
        product.ReservationMaximumDays = 2;
        product.ReservationLeadTimeHours = 1;
        product.ReservationHorizonDays = 2;
        var item = DayItem(2, 4);
        _productReservationServiceMock.Setup(x => x.CanBook(product, item)).ReturnsAsync(true);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product, item, Language));

        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_ItemInTheCart_RenewsItsHold()
    {
        SlotOfProduct();
        var item = HourItem();
        var customer = new Customer { Id = "c1" };
        customer.ShoppingCartItems.Add(item);
        var product = ReservationProduct(IntervalUnit.Hour);
        _productReservationServiceMock.Setup(x => x.TryHold(product, item, "c1")).ReturnsAsync(true);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(customer, product, item, Language));

        Assert.IsTrue(result.IsValid);
        _productReservationServiceMock.Verify(x => x.TryHold(product, item, "c1"), Times.Once);
        _productReservationServiceMock.Verify(x => x.CanBook(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_ItemInTheCartSlotTakenByAnother_Fail()
    {
        //the hold ran out and another customer's cart holds the slot now
        SlotOfProduct();
        var item = HourItem();
        var customer = new Customer { Id = "c1" };
        customer.ShoppingCartItems.Add(item);
        var product = ReservationProduct(IntervalUnit.Hour);
        _productReservationServiceMock.Setup(x => x.TryHold(product, item, "c1")).ReturnsAsync(false);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(customer, product, item, Language));

        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "ShoppingCart.Reservation.AlreadyReserved"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_CallerHoldsTheSlots_LeavesAvailabilityToIt()
    {
        SlotOfProduct();
        var item = HourItem();
        var customer = new Customer { Id = "c1" };
        customer.ShoppingCartItems.Add(item);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(customer, ReservationProduct(IntervalUnit.Hour), item,
                Language, HoldSlots: false));

        Assert.IsTrue(result.IsValid);
        _productReservationServiceMock.Verify(x => x.TryHold(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>(),
            It.IsAny<string>()), Times.Never);
        _productReservationServiceMock.Verify(x => x.CanBook(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_WishlistItem_HoldsNothing()
    {
        SlotOfProduct();
        var item = HourItem();
        item.ShoppingCartTypeId = ShoppingCartType.Wishlist;
        var customer = new Customer { Id = "c1" };
        customer.ShoppingCartItems.Add(item);
        var product = ReservationProduct(IntervalUnit.Hour);
        _productReservationServiceMock.Setup(x => x.CanBook(product, item)).ReturnsAsync(true);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(customer, product, item, Language));

        Assert.IsTrue(result.IsValid);
        _productReservationServiceMock.Verify(x => x.TryHold(It.IsAny<Product>(), It.IsAny<ShoppingCartItem>(),
            It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_EditedItemTakesSlotOfAnotherItem_Fail()
    {
        //the item is edited onto slot2, which the customer's other cart item books
        SlotOfProduct("slot2");
        var item = HourItem("slot2");
        var customer = new Customer { Id = "c1" };
        customer.ShoppingCartItems.Add(item);
        customer.ShoppingCartItems.Add(new ShoppingCartItem { Id = "sci2", ProductId = "1", Quantity = 1, ReservationId = "slot2" });

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(customer, ReservationProduct(IntervalUnit.Hour), item,
                Language));

        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "ShoppingCart.AlreadyReservation"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_SlotOfAnotherProduct_Fail()
    {
        //a vacant slot, but of another (more expensive) product
        SlotOfProduct("slot2", "2");

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), ReservationProduct(IntervalUnit.Hour),
                HourItem("slot2"), Language));

        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "ShoppingCart.Reservation.NoReservationFound"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_DayProductWithSlotId_Fail()
    {
        var item = DayItem();
        item.ReservationId = "slot2";

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), ReservationProduct(IntervalUnit.Day),
                item, Language));

        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "ShoppingCart.Reservation.NoReservationFound"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_HourProductWithEndDate_Fail()
    {
        //an end date would book every vacant slot up to it
        SlotOfProduct();
        var item = HourItem();
        item.RentalStartDateUtc = DateTime.UtcNow.AddDays(1).Date;
        item.RentalEndDateUtc = DateTime.UtcNow.AddDays(30).Date;

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), ReservationProduct(IntervalUnit.Hour),
                item, Language));

        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "ShoppingCart.Reservation.NoReservationFound"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_HourSlotAlreadyOrdered_Fail()
    {
        SlotOfProduct(orderId: "order1");
        var item = HourItem();
        var product = ReservationProduct(IntervalUnit.Hour);
        _productReservationServiceMock.Setup(x => x.CanBook(product, item)).ReturnsAsync(false);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), product, item, Language));

        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "ShoppingCart.Reservation.AlreadyReserved"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_QuantityAboveOne_Fail()
    {
        //one slot is booked, three would be paid for
        SlotOfProduct();
        var item = HourItem();
        item.Quantity = 3;

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), ReservationProduct(IntervalUnit.Hour),
                item, Language));

        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "ShoppingCart.Reservation.QuantityMustBeOne"));
    }

    [TestMethod]
    public async Task ShoppingCartReservationProductValidator_HourSlotDeleted_Fail()
    {
        _productReservationServiceMock.Setup(x => x.GetProductReservation("slot1"))
            .ReturnsAsync(() => null);

        var result = await ReservationValidator().ValidateAsync(
            new ShoppingCartReservationProductValidatorRecord(new Customer(), ReservationProduct(IntervalUnit.Hour),
                HourItem(), Language));

        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "ShoppingCart.Reservation.ReservationDeleted"));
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
            new ShoppingCartStandardValidator(_translationServiceMock.Object, _aclServiceMock.Object,
                _productServiceMock.Object);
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
    [DataRow(120, false)]
    [DataRow(100, false)]
    [DataRow(90, true)]
    [DataRow(0, true)]
    public async Task ShoppingCartStandardValidator_AuctionBuyNow_BlockedOnceTheBiddingReachesThePrice(
        double highestBid, bool isValid)
    {
        //Arrange
        var shoppingCartStandardValidator =
            new ShoppingCartStandardValidator(_translationServiceMock.Object, _aclServiceMock.Object,
                _productServiceMock.Object);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(() => true);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(() => true);

        var product = new Product {
            Id = "1",
            Published = true,
            ProductTypeId = ProductType.Auction,
            Price = 100,
            HighestBid = highestBid
        };
        //Act
        var result = await shoppingCartStandardValidator.ValidateAsync(new ShoppingCartStandardValidatorRecord(
            new Customer(),
            product,
            new ShoppingCartItem
                { ProductId = "1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "1" },
            Language
        ));

        //Assert
        Assert.AreEqual(isValid, result.IsValid);
    }

    [TestMethod]
    public async Task ShoppingCartStandardValidator_WritesWarningsInTheGivenLanguage()
    {
        //Arrange
        var shoppingCartStandardValidator =
            new ShoppingCartStandardValidator(_translationServiceMock.Object, _aclServiceMock.Object,
                _productServiceMock.Object);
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
            new ShoppingCartStandardValidator(_translationServiceMock.Object, _aclServiceMock.Object,
                _productServiceMock.Object);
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
    [DataRow(true, ShoppingCartType.ShoppingCart, false)]
    [DataRow(false, ShoppingCartType.ShoppingCart, true)]
    [DataRow(true, ShoppingCartType.Wishlist, true)]
    public async Task ShoppingCartStandardValidator_Bundle_RefusedOnlyForADeletedProduct(bool childDeleted,
        ShoppingCartType cartType, bool isValid)
    {
        //Arrange
        var shoppingCartStandardValidator =
            new ShoppingCartStandardValidator(_translationServiceMock.Object, _aclServiceMock.Object,
                _productServiceMock.Object);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<Customer>())).Returns(() => true);
        _aclServiceMock.Setup(x => x.Authorize(It.IsAny<Product>(), It.IsAny<string>())).Returns(() => true);
        //an unpublished product still belongs to the bundle: stores sell some products only inside a bundle
        if (!childDeleted)
            _productServiceMock.Setup(x => x.GetProductById("child", false))
                .ReturnsAsync(new Product { Id = "child", Published = false });

        var bundle = new Product { Id = "1", Published = true, ProductTypeId = ProductType.BundledProduct };
        bundle.BundleProducts.Add(new BundleProduct { ProductId = "child", Quantity = 1 });
        //Act
        var result = await shoppingCartStandardValidator.ValidateAsync(new ShoppingCartStandardValidatorRecord(
            new Customer(),
            bundle,
            new ShoppingCartItem { ProductId = "1", Quantity = 1, ShoppingCartTypeId = cartType, StoreId = "1" },
            Language
        ));

        //Assert
        Assert.AreEqual(isValid, result.IsValid);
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
