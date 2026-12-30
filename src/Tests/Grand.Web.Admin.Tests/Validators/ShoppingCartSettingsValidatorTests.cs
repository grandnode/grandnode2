using Grand.Domain.Orders;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Settings;
using Grand.Web.AdminShared.Validators.Settings;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Validators;

[TestClass]
public class ShoppingCartSettingsValidatorTests
{
    private readonly ShoppingCartSettingsValidator _validator =
        new(new List<IValidatorConsumer<SalesSettingsModel.ShoppingCartSettingsModel>>(), Translations());

    private static IRequestTranslationService Translations()
    {
        var mock = new Mock<IRequestTranslationService>();
        mock.Setup(t => t.GetResource(It.IsAny<string>())).Returns("message");
        return mock.Object;
    }

    private static SalesSettingsModel.ShoppingCartSettingsModel Model(int reservationReminderHoursBefore) => new() {
        ReservationReminderHoursBefore = reservationReminderHoursBefore
    };

    [TestMethod]
    [DataRow(0)]
    [DataRow(24)]
    [DataRow(ShoppingCartSettings.MaxReservationReminderHoursBefore)]
    public async Task ReservationReminderHoursBefore_InRange_IsValid(int hours)
    {
        Assert.IsTrue((await _validator.ValidateAsync(Model(hours))).IsValid);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(ShoppingCartSettings.MaxReservationReminderHoursBefore + 1)]
    [DataRow(int.MaxValue)]
    public async Task ReservationReminderHoursBefore_OutOfRange_IsInvalid(int hours)
    {
        var result = await _validator.ValidateAsync(Model(hours));

        Assert.IsFalse(result.IsValid);
        Assert.AreEqual(nameof(SalesSettingsModel.ShoppingCartSettingsModel.ReservationReminderHoursBefore),
            result.Errors.Single().PropertyName);
    }
}
