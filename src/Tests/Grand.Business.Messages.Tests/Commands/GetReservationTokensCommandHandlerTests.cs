using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Configuration;
using Grand.Business.Messages.Commands.Handlers.Messages;
using Grand.Business.Messages.Commands.Tokens;
using Grand.Domain.Catalog;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Messages.Tests.Commands;

[TestClass]
public class GetReservationTokensCommandHandlerTests
{
    //an hour ahead of UTC, with no clock changes
    private static readonly TimeZoneInfo StoreTimeZone =
        TimeZoneInfo.CreateCustomTimeZone("store", TimeSpan.FromHours(1), "store", "store");

    private readonly ShoppingCartSettings _shoppingCartSettings = new();
    private readonly GetReservationTokensCommandHandler _handler;

    public GetReservationTokensCommandHandlerTests()
    {
        var reservationServiceMock = new Mock<IProductReservationService>();
        reservationServiceMock.Setup(x => x.GetTimeZone(It.IsAny<Product>())).ReturnsAsync(StoreTimeZone);
        var settingServiceMock = new Mock<ISettingService>();
        settingServiceMock.Setup(x => x.LoadSetting<ShoppingCartSettings>("store1"))
            .ReturnsAsync(() => _shoppingCartSettings);
        _handler = new GetReservationTokensCommandHandler(reservationServiceMock.Object, settingServiceMock.Object);
    }

    private static GetReservationTokensCommand Command(OrderItem orderItem, ProductReservation reservation,
        DomainHost? host = null)
    {
        return new GetReservationTokensCommand {
            OrderItem = orderItem,
            Product = new Product { Id = "p1", Name = "Tent & tarp" },
            Reservation = reservation,
            Store = new Store { Id = "store1", Url = "https://store.example/" },
            Host = host,
            Language = new Language { Id = "lang1" }
        };
    }

    [TestMethod]
    public async Task Tokens_DayRange_DatesOfTheStoreInItsFormat()
    {
        _shoppingCartSettings.ReservationDateFormat = "yyyy-MM-dd";
        var orderItem = new OrderItem {
            RentalStartDateUtc = new DateTime(2026, 12, 14, 23, 0, 0, DateTimeKind.Utc),
            RentalEndDateUtc = new DateTime(2026, 12, 16, 23, 0, 0, DateTimeKind.Utc)
        };
        var reservation = new ProductReservation { Date = orderItem.RentalStartDateUtc.Value, Resource = "Tent <1>" };

        var tokens = await _handler.Handle(Command(orderItem, reservation), default);

        Assert.AreEqual("2026-12-15 - 2026-12-17", tokens.Date);
        Assert.AreEqual("Tent &amp; tarp", tokens.ProductName);
        Assert.AreEqual("Tent &lt;1&gt;", tokens.Resource);
        Assert.AreEqual(string.Empty, tokens.Parameter);
        Assert.AreEqual(string.Empty, tokens.Duration);
        Assert.AreEqual("https://store.example/account/reservations", tokens.Url);
    }

    [TestMethod]
    public async Task Tokens_HourSlot_StartOnlyAndTheLinkOfTheHost()
    {
        _shoppingCartSettings.ReservationDateFormat = "yyyy-MM-dd HH:mm";
        var orderItem = new OrderItem { RentalStartDateUtc = new DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc) };
        var reservation = new ProductReservation {
            Date = orderItem.RentalStartDateUtc.Value, Parameter = "Court 2", Duration = "1 hour"
        };

        var tokens = await _handler.Handle(
            Command(orderItem, reservation, new DomainHost { Url = "https://shop.example/" }), default);

        Assert.AreEqual("2026-12-15 10:00", tokens.Date);
        Assert.AreEqual(string.Empty, tokens.Resource);
        Assert.AreEqual("Court 2", tokens.Parameter);
        Assert.AreEqual("1 hour", tokens.Duration);
        Assert.AreEqual("https://shop.example/account/reservations", tokens.Url);
    }
}
