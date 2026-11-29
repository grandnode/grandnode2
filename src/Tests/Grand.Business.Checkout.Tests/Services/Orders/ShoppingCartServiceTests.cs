using Grand.Business.Checkout.Services.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Directory;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Domain.Tax;
using Grand.Infrastructure;
using Grand.Infrastructure.TypeConverters;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.ComponentModel;

namespace Grand.Business.Checkout.Tests.Services.Orders;

[TestClass]
public class ShoppingCartServiceTests
{
    private static readonly Language Language = new() { Id = "lang1" };
    private Mock<ICustomerService> _customerServiceMock;
    private Mock<IMediator> _mediatorMock;
    private Mock<IProductService> _productServiceMock;
    private ShoppingCartService _shoppingCartService;
    private ShoppingCartSettings _shoppingCartSettings;
    private Mock<IShoppingCartValidator> _shoppingCartValidatorMock;
    private Mock<ITranslationService> _translationServiceMock;

    [ClassInitialize]
    public static void InitClass(TestContext context)
    {
        //user fields are stored as strings; the converters read them back as typed values
        new WebTypeConverter().Register();
    }

    public ShoppingCartServiceTests()
    {
        _productServiceMock = new Mock<IProductService>();
        _shoppingCartSettings = new ShoppingCartSettings();
        _customerServiceMock = new Mock<ICustomerService>();
        _mediatorMock = new Mock<IMediator>();
        _shoppingCartValidatorMock = new Mock<IShoppingCartValidator>();
        _translationServiceMock = new Mock<ITranslationService>();

        _shoppingCartService = new ShoppingCartService(_productServiceMock.Object,
            _customerServiceMock.Object, _mediatorMock.Object, _shoppingCartValidatorMock.Object, _translationServiceMock.Object,
            _shoppingCartSettings);
    }

    [TestMethod]
    public async Task GetShoppingCartTest()
    {
        //Arrange
        var customer = new Customer();
        customer.Groups.Add("1");
        customer.ShoppingCartItems.Add(new ShoppingCartItem
            { ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "" });

        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false)).ReturnsAsync(() =>
            new Product { Id = "1", Published = true, Price = 10 });

        //Act
        var result = await _shoppingCartService.GetShoppingCart(customer);
        //Assert
        Assert.IsNotEmpty(result);
    }

    [TestMethod]
    public async Task FindShoppingCartItemTest()
    {
        //Arrange
        var customer = new Customer();
        customer.Groups.Add("1");
        customer.ShoppingCartItems.Add(new ShoppingCartItem
            { ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "", ProductId = "1" });
        customer.ShoppingCartItems.Add(new ShoppingCartItem
            { ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "", ProductId = "2" });

        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false)).ReturnsAsync(() =>
            new Product { Id = "1", Published = true, Price = 10 });

        //Act
        var result = await _shoppingCartService.FindShoppingCartItem(customer.ShoppingCartItems.ToList(),
            ShoppingCartType.ShoppingCart, "1");

        //Assert
        Assert.IsNotNull(result);
    }

    [TestMethod]
    public async Task AddToCartTest_Success()
    {
        //Arrange
        var customer = new Customer();
        customer.Groups.Add("1");

        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false)).ReturnsAsync(() =>
            new Product { Id = "1", Published = true, Price = 10 });
        _shoppingCartValidatorMock.Setup(x => x.CheckCommonWarnings(It.IsAny<Customer>(),
                It.IsAny<IList<ShoppingCartItem>>(), It.IsAny<Product>(), ShoppingCartType.ShoppingCart, null, null,
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<Language>()))
            .Returns(() => Task.FromResult((IList<string>)new List<string>()));
        _shoppingCartValidatorMock.Setup(x => x.GetShoppingCartItemWarnings(It.IsAny<Customer>(),
                It.IsAny<ShoppingCartItem>(), It.IsAny<Product>(), It.IsAny<ShoppingCartValidatorOptions>(),
                It.IsAny<Language>()))
            .Returns(() => Task.FromResult((IList<string>)new List<string>()));

        //Act
        var result = await _shoppingCartService.AddToCart(customer, Language, "2", ShoppingCartType.ShoppingCart, "");

        //Assert
        Assert.IsNotNull(result.shoppingCartItem);
    }

    [TestMethod]
    public async Task AddToCartTest_Warning()
    {
        //Arrange
        var customer = new Customer();
        customer.Groups.Add("1");

        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false)).ReturnsAsync(() =>
            new Product { Id = "1", Published = true, Price = 10 });
        _shoppingCartValidatorMock.Setup(x => x.CheckCommonWarnings(It.IsAny<Customer>(),
                It.IsAny<IList<ShoppingCartItem>>(), It.IsAny<Product>(), ShoppingCartType.ShoppingCart, null, null,
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<Language>()))
            .Returns(() => Task.FromResult((IList<string>)new List<string>()));
        _shoppingCartValidatorMock.Setup(x => x.GetShoppingCartItemWarnings(It.IsAny<Customer>(),
                It.IsAny<ShoppingCartItem>(), It.IsAny<Product>(), It.IsAny<ShoppingCartValidatorOptions>(),
                It.IsAny<Language>()))
            .Returns(() => Task.FromResult((IList<string>)new List<string> { "Error" }));

        //Act
        var result = await _shoppingCartService.AddToCart(customer, Language, "2", ShoppingCartType.ShoppingCart, "");

        //Assert
        Assert.HasCount(1, result.warnings);
    }

    [TestMethod]
    public async Task UpdateShoppingCartItemTest()
    {
        //Arrange
        var customer = new Customer();
        customer.Groups.Add("1");

        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false)).ReturnsAsync(() =>
            new Product { Id = "1", Published = true, Price = 10 });
        _shoppingCartValidatorMock.Setup(x => x.CheckCommonWarnings(It.IsAny<Customer>(),
                It.IsAny<IList<ShoppingCartItem>>(), It.IsAny<Product>(), ShoppingCartType.ShoppingCart, null, null,
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<Language>()))
            .Returns(() => Task.FromResult((IList<string>)new List<string>()));
        _shoppingCartValidatorMock.Setup(x => x.GetShoppingCartItemWarnings(It.IsAny<Customer>(),
                It.IsAny<ShoppingCartItem>(), It.IsAny<Product>(), It.IsAny<ShoppingCartValidatorOptions>(),
                It.IsAny<Language>()))
            .Returns(() => Task.FromResult((IList<string>)new List<string>()));

        var item = await _shoppingCartService.AddToCart(customer, Language, "2", ShoppingCartType.ShoppingCart, "");
        //Act
        Assert.IsNotNull(item.shoppingCartItem);
        var result = await _shoppingCartService.UpdateShoppingCartItem(customer, Language, item.shoppingCartItem.Id, "",
            new List<CustomAttribute>(), null);
        //Assert
        _customerServiceMock.Verify(x => x.UpdateShoppingCartItem(It.IsAny<string>(), It.IsAny<ShoppingCartItem>()),
            Times.Once);
    }

    private Customer CustomerWithReservationItem(IntervalUnit intervalUnit, ShoppingCartItem item)
    {
        var customer = new Customer { Id = "c1" };
        customer.ShoppingCartItems.Add(item);
        _productServiceMock.Setup(a => a.GetProductById("p1", false)).ReturnsAsync(() => new Product {
            Id = "p1", Published = true, ProductTypeId = ProductType.Reservation, IntervalUnitId = intervalUnit
        });
        _shoppingCartValidatorMock.Setup(x => x.GetShoppingCartItemWarnings(It.IsAny<Customer>(),
                It.IsAny<ShoppingCartItem>(), It.IsAny<Product>(), It.IsAny<ShoppingCartValidatorOptions>(),
                It.IsAny<Language>()))
            .ReturnsAsync(new List<string>());
        _mediatorMock.Setup(x => x.Send(It.IsAny<AddCustomerReservationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        return customer;
    }

    [TestMethod]
    public async Task UpdateShoppingCartItem_HourSlotChanged_BooksTheNewSlot()
    {
        //Arrange
        var slotDate = DateTime.UtcNow.AddDays(1).Date.AddHours(10);
        var item = new ShoppingCartItem {
            ProductId = "p1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
            ReservationId = "beginner", Parameter = "Beginner", Duration = "1h", RentalStartDateUtc = slotDate
        };
        var customer = CustomerWithReservationItem(IntervalUnit.Hour, item);

        //Act
        var warnings = await _shoppingCartService.UpdateShoppingCartItem(customer, Language, item.Id, null, [],
            null, slotDate, null, 1, true, "advanced", "Advanced", "2h");

        //Assert
        Assert.IsEmpty(warnings);
        Assert.AreEqual("advanced", item.ReservationId);
        Assert.AreEqual("Advanced", item.Parameter);
        Assert.AreEqual("2h", item.Duration);
        _customerServiceMock.Verify(x => x.UpdateShoppingCartItem("c1",
            It.Is<ShoppingCartItem>(s => s.ReservationId == "advanced")), Times.Once);
        _mediatorMock.Verify(x => x.Send(It.Is<AddCustomerReservationCommand>(c =>
                c.ShoppingCartItem == item && c.ReservationId == "advanced"), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task UpdateShoppingCartItem_DayRangeChanged_HoldsTheNewDates()
    {
        //Arrange
        var start = DateTime.UtcNow.AddDays(1).Date;
        var item = new ShoppingCartItem {
            ProductId = "p1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
            ReservationId = "", RentalStartDateUtc = start, RentalEndDateUtc = start.AddDays(2)
        };
        var customer = CustomerWithReservationItem(IntervalUnit.Day, item);

        //Act
        var warnings = await _shoppingCartService.UpdateShoppingCartItem(customer, Language, item.Id, null, [],
            null, start.AddDays(5), start.AddDays(7), 1, true, "", "", "");

        //Assert
        Assert.IsEmpty(warnings);
        Assert.AreEqual(start.AddDays(5), item.RentalStartDateUtc);
        Assert.AreEqual(start.AddDays(7), item.RentalEndDateUtc);
        _mediatorMock.Verify(x => x.Send(It.Is<AddCustomerReservationCommand>(c =>
                c.ShoppingCartItem == item && c.RentalStartDate == start.AddDays(5) &&
                c.RentalEndDate == start.AddDays(7)), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [TestMethod]
    public async Task UpdateShoppingCartItem_QuantityOnly_KeepsTheSlot()
    {
        //Arrange
        var slotDate = DateTime.UtcNow.AddDays(1).Date.AddHours(10);
        var item = new ShoppingCartItem {
            ProductId = "p1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
            ReservationId = "beginner", Parameter = "Beginner", Duration = "1h", RentalStartDateUtc = slotDate
        };
        var customer = CustomerWithReservationItem(IntervalUnit.Hour, item);

        //Act - the cart page updates the quantity with the item's own values and no slot
        await _shoppingCartService.UpdateShoppingCartItem(customer, Language, item.Id, null, [],
            null, item.RentalStartDateUtc, item.RentalEndDateUtc, 1);

        //Assert
        Assert.AreEqual("beginner", item.ReservationId);
        Assert.AreEqual("Beginner", item.Parameter);
        Assert.AreEqual("1h", item.Duration);
        _mediatorMock.Verify(x => x.Send(It.IsAny<AddCustomerReservationCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task UpdateShoppingCartItem_NewDatesTakenMeanwhile_KeepsTheItem()
    {
        //Arrange
        var start = DateTime.UtcNow.AddDays(1).Date;
        var item = new ShoppingCartItem {
            ProductId = "p1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
            RentalStartDateUtc = start, RentalEndDateUtc = start.AddDays(2)
        };
        var customer = CustomerWithReservationItem(IntervalUnit.Day, item);
        //the dates passed validation, but another request held them before this one
        _mediatorMock.Setup(x => x.Send(It.IsAny<AddCustomerReservationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _translationServiceMock.Setup(x => x.GetResource("ShoppingCart.Reservation.NoFreeReservationsInThisPeriod",
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).Returns("NoFreeReservationsInThisPeriod");

        //Act
        var warnings = await _shoppingCartService.UpdateShoppingCartItem(customer, Language, item.Id, null, [],
            null, start.AddDays(5), start.AddDays(7), 1);

        //Assert
        CollectionAssert.AreEqual(new[] { "NoFreeReservationsInThisPeriod" }, warnings.ToArray());
        _customerServiceMock.Verify(x => x.UpdateShoppingCartItem(It.IsAny<string>(), It.IsAny<ShoppingCartItem>()),
            Times.Never);
    }

    [TestMethod]
    public async Task UpdateShoppingCartItem_DayItemSameDates_KeepsItsHolds()
    {
        //Arrange
        var start = DateTime.SpecifyKind(DateTime.UtcNow.AddDays(1).Date, DateTimeKind.Unspecified);
        var item = new ShoppingCartItem {
            ProductId = "p1", Quantity = 1, ShoppingCartTypeId = ShoppingCartType.ShoppingCart,
            //the datepicker date has no kind: it was stored as local time and is read back as UTC
            ReservationId = null, RentalStartDateUtc = start.ToUniversalTime(),
            RentalEndDateUtc = start.AddDays(2).ToUniversalTime()
        };
        var customer = CustomerWithReservationItem(IntervalUnit.Day, item);

        //Act - the edit popup posts the same dates and, for a day product, no slot
        var warnings = await _shoppingCartService.UpdateShoppingCartItem(customer, Language, item.Id, null, [],
            null, start, start.AddDays(2), 1);

        //Assert
        Assert.IsEmpty(warnings);
        _mediatorMock.Verify(x => x.Send(It.IsAny<AddCustomerReservationCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task DeleteShoppingCartItemTest()
    {
        //Arrange
        var customer = new Customer();
        customer.Groups.Add("1");

        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false)).ReturnsAsync(() =>
            new Product { Id = "1", Published = true, Price = 10 });
        _shoppingCartValidatorMock.Setup(x => x.CheckCommonWarnings(It.IsAny<Customer>(),
                It.IsAny<IList<ShoppingCartItem>>(), It.IsAny<Product>(), ShoppingCartType.ShoppingCart, null, null,
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<Language>()))
            .Returns(() => Task.FromResult((IList<string>)new List<string>()));
        _shoppingCartValidatorMock.Setup(x => x.GetShoppingCartItemWarnings(It.IsAny<Customer>(),
                It.IsAny<ShoppingCartItem>(), It.IsAny<Product>(), It.IsAny<ShoppingCartValidatorOptions>(),
                It.IsAny<Language>()))
            .Returns(() => Task.FromResult((IList<string>)new List<string>()));

        var item = await _shoppingCartService.AddToCart(customer, Language, "2", ShoppingCartType.ShoppingCart, "");
        //Act
        Assert.IsNotNull(item.shoppingCartItem);
        await _shoppingCartService.DeleteShoppingCartItem(customer, item.shoppingCartItem);
        //Assert
        _customerServiceMock.Verify(x => x.DeleteShoppingCartItem(It.IsAny<string>(), It.IsAny<ShoppingCartItem>()),
            Times.Once);
    }

    [TestMethod]
    public async Task MigrateShoppingCartTest()
    {
        //Arrange
        var customer = new Customer();
        customer.Groups.Add("1");

        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false)).ReturnsAsync(() =>
            new Product { Id = "1", Published = true, Price = 10 });
        _shoppingCartValidatorMock.Setup(x => x.CheckCommonWarnings(It.IsAny<Customer>(),
                It.IsAny<IList<ShoppingCartItem>>(), It.IsAny<Product>(), ShoppingCartType.ShoppingCart, null, null,
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<Language>()))
            .Returns(() => Task.FromResult((IList<string>)new List<string>()));
        _shoppingCartValidatorMock.Setup(x => x.GetShoppingCartItemWarnings(It.IsAny<Customer>(),
                It.IsAny<ShoppingCartItem>(), It.IsAny<Product>(), It.IsAny<ShoppingCartValidatorOptions>(),
                It.IsAny<Language>()))
            .Returns(() => Task.FromResult((IList<string>)new List<string>()));
        _shoppingCartValidatorMock.Setup(x => x.GetRequiredProductWarnings(It.IsAny<Customer>(),
                It.IsAny<ShoppingCartItem>(), It.IsAny<Product>(), It.IsAny<string>(), It.IsAny<Language>()))
            .ReturnsAsync(new List<string>());

        var item = await _shoppingCartService.AddToCart(customer, Language, "2", ShoppingCartType.ShoppingCart, "");
        var customer2 = new Customer();
        //Act
        await _shoppingCartService.MigrateShoppingCart(customer, customer2, "", Language, false);
        //Assert
        Assert.IsNotEmpty(customer2.ShoppingCartItems);
        Assert.IsEmpty(customer.ShoppingCartItems);
    }

    [TestMethod]
    public async Task GetShoppingCart_ReturnsTheItemsOfTheGivenCustomer()
    {
        //Arrange
        var customer = new Customer();
        customer.ShoppingCartItems.Add(new ShoppingCartItem
            { ProductId = "1", ShoppingCartTypeId = ShoppingCartType.Wishlist, StoreId = "store" });
        _productServiceMock.Setup(a => a.GetProductById("1", false)).ReturnsAsync(new Product { Id = "1" });

        //Act
        var result = await _shoppingCartService.GetShoppingCart(customer, "store", ShoppingCartType.Wishlist);

        //Assert
        Assert.HasCount(1, result);
        Assert.AreSame(customer.ShoppingCartItems.First(), result[0]);
    }

    [TestMethod]
    public async Task MigrateShoppingCart_DoesNotRequireRequiredProductsInTheTargetCartYet()
    {
        //Arrange
        var guest = new Customer();
        guest.ShoppingCartItems.Add(new ShoppingCartItem
            { ProductId = "A", ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "", Quantity = 1 });
        var customer = new Customer();
        _productServiceMock.Setup(a => a.GetProductById(It.IsAny<string>(), false))
            .ReturnsAsync(new Product { Id = "A", Published = true });
        _shoppingCartValidatorMock.Setup(x => x.CheckCommonWarnings(It.IsAny<Customer>(),
                It.IsAny<IList<ShoppingCartItem>>(), It.IsAny<Product>(), It.IsAny<ShoppingCartType>(), null, null,
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<Language>()))
            .ReturnsAsync(new List<string>());
        _shoppingCartValidatorMock.Setup(x => x.GetShoppingCartItemWarnings(It.IsAny<Customer>(),
                It.IsAny<ShoppingCartItem>(), It.IsAny<Product>(), It.IsAny<ShoppingCartValidatorOptions>(),
                It.IsAny<Language>()))
            .ReturnsAsync(new List<string>());
        _shoppingCartValidatorMock.Setup(x => x.GetRequiredProductWarnings(It.IsAny<Customer>(),
                It.IsAny<ShoppingCartItem>(), It.IsAny<Product>(), It.IsAny<string>(), It.IsAny<Language>()))
            .ReturnsAsync(new List<string>());

        //Act
        await _shoppingCartService.MigrateShoppingCart(guest, customer, "", Language, false);

        //Assert
        //the guest's whole cart moves together, so a required product may still be on its way to the target cart
        _shoppingCartValidatorMock.Verify(x => x.GetShoppingCartItemWarnings(customer, It.IsAny<ShoppingCartItem>(),
            It.IsAny<Product>(), It.Is<ShoppingCartValidatorOptions>(o => !o.GetRequiredProductWarnings), It.IsAny<Language>()), Times.Once);
    }

    [TestMethod]
    public async Task MigrateShoppingCart_ChecksRequiredProductsAgainstTheSourceCart()
    {
        //Arrange
        var guest = new Customer();
        var item = new ShoppingCartItem
            { ProductId = "A", ShoppingCartTypeId = ShoppingCartType.ShoppingCart, StoreId = "store", Quantity = 1 };
        guest.ShoppingCartItems.Add(item);
        var customer = new Customer();
        var product = new Product { Id = "A", Published = true, RequireOtherProducts = true, RequiredProductIds = "B" };
        _productServiceMock.Setup(a => a.GetProductById("A", false)).ReturnsAsync(product);
        _shoppingCartValidatorMock.Setup(x => x.GetRequiredProductWarnings(guest, item, product, "store", Language))
            .ReturnsAsync(new List<string> { "Product B is required" });

        //Act
        await _shoppingCartService.MigrateShoppingCart(guest, customer, "store", Language, false);

        //Assert
        Assert.IsEmpty(customer.ShoppingCartItems);
        _shoppingCartValidatorMock.Verify(x => x.GetShoppingCartItemWarnings(It.IsAny<Customer>(),
            It.IsAny<ShoppingCartItem>(), It.IsAny<Product>(), It.IsAny<ShoppingCartValidatorOptions>(), It.IsAny<Language>()), Times.Never);
    }

    [TestMethod]
    public async Task MigrateShoppingCart_MovesCheckoutAttributesOfTheGivenStore()
    {
        //Arrange
        var fromCustomer = new Customer();
        AddCheckoutAttributes(fromCustomer, "store-b", "gift-wrapping", "yes");
        var toCustomer = new Customer();

        //Act
        await _shoppingCartService.MigrateShoppingCart(fromCustomer, toCustomer, "store-b", Language, false);

        //Assert
        _customerServiceMock.Verify(x => x.UpdateUserField(toCustomer, SystemCustomerFieldNames.CheckoutAttributes,
            It.Is<List<CustomAttribute>>(a => a.Count == 1 && a[0].Key == "gift-wrapping" && a[0].Value == "yes"),
            "store-b"), Times.Once);
    }

    [TestMethod]
    public async Task MigrateShoppingCart_GuestWithoutCheckoutAttributes_KeepsTheAccountAttributes()
    {
        //Arrange
        var guest = new Customer();
        var customer = new Customer();
        AddCheckoutAttributes(customer, "store", "gift-wrapping", "yes");

        //Act
        await _shoppingCartService.MigrateShoppingCart(guest, customer, "store", Language, false);

        //Assert
        _customerServiceMock.Verify(x => x.UpdateUserField(It.IsAny<Customer>(),
            SystemCustomerFieldNames.CheckoutAttributes, It.IsAny<List<CustomAttribute>>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task MigrateShoppingCart_GuestWithCheckoutAttributes_ReplacesTheAccountAttributes()
    {
        //Arrange
        var guest = new Customer();
        AddCheckoutAttributes(guest, "store", "gift-wrapping", "no");
        var customer = new Customer();
        AddCheckoutAttributes(customer, "store", "gift-wrapping", "yes");

        //Act
        await _shoppingCartService.MigrateShoppingCart(guest, customer, "store", Language, false);

        //Assert
        _customerServiceMock.Verify(x => x.UpdateUserField(customer, SystemCustomerFieldNames.CheckoutAttributes,
            It.Is<List<CustomAttribute>>(a => a.Count == 1 && a[0].Value == "no"), "store"), Times.Once);
    }

    [TestMethod]
    public async Task MigrateShoppingCart_AccountWithAttributesInAnotherStore_TakesTheGuestAttributes()
    {
        //Arrange
        var guest = new Customer();
        AddCheckoutAttributes(guest, "store-b", "gift-wrapping", "yes");
        var customer = new Customer();
        AddCheckoutAttributes(customer, "store-a", "gift-wrapping", "no");

        //Act
        await _shoppingCartService.MigrateShoppingCart(guest, customer, "store-b", Language, false);

        //Assert
        _customerServiceMock.Verify(x => x.UpdateUserField(customer, SystemCustomerFieldNames.CheckoutAttributes,
            It.Is<List<CustomAttribute>>(a => a.Count == 1 && a[0].Value == "yes"), "store-b"), Times.Once);
    }

    private static void AddCheckoutAttributes(Customer customer, string storeId, string key, string value)
    {
        customer.UserFields.Add(new UserField {
            Key = SystemCustomerFieldNames.CheckoutAttributes,
            Value = TypeDescriptor.GetConverter(typeof(List<CustomAttribute>))
                .ConvertToInvariantString(new List<CustomAttribute> { new() { Key = key, Value = value } }),
            StoreId = storeId
        });
    }
}