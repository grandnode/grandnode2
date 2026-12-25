using Grand.Domain.Orders;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Settings;
using Grand.Web.AdminShared.Validators.Settings;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Validators;

[TestClass]
public class SalesSettingsValidatorTests
{
    private readonly SalesSettingsValidator _validator;

    public SalesSettingsValidatorTests()
    {
        var translations = new Mock<IRequestTranslationService>();
        translations.Setup(t => t.GetResource(It.IsAny<string>())).Returns("message");
        _validator = new SalesSettingsValidator(new List<IValidatorConsumer<SalesSettingsModel>>(),
            new OrderSettingsValidator(new List<IValidatorConsumer<SalesSettingsModel.OrderSettingsModel>>(),
                translations.Object),
            new ShoppingCartSettingsValidator(
                new List<IValidatorConsumer<SalesSettingsModel.ShoppingCartSettingsModel>>(), translations.Object),
            new LoyaltyPointsSettingsValidator(
                new List<IValidatorConsumer<SalesSettingsModel.LoyaltyPointsSettingsModel>>(), translations.Object));
    }

    private static SalesSettingsModel Model() => new() {
        OrderSettings = { GiftVouchers_Activated_OrderStatusId = (int)OrderStatusSystem.Complete },
        LoyaltyPointsSettings = { PointsForPurchases_Awarded = (int)OrderStatusSystem.Complete }
    };

    [TestMethod]
    public async Task Validate_EveryPartValid_IsValid()
    {
        Assert.IsTrue((await _validator.ValidateAsync(Model())).IsValid);
    }

    //each part's error under the name of the posted field, so the form shows it next to the field
    [TestMethod]
    public async Task Validate_OrderSettingsInvalid_ErrorOfThePostedField()
    {
        var model = Model();
        model.OrderSettings.PaymentReminderDaysBefore = OrderSettings.MaxPaymentReminderDaysBefore + 1;

        var result = await _validator.ValidateAsync(model);

        Assert.AreEqual("OrderSettings.PaymentReminderDaysBefore", result.Errors.Single().PropertyName);
    }

    [TestMethod]
    public async Task Validate_ShoppingCartSettingsInvalid_ErrorOfThePostedField()
    {
        var model = Model();
        model.ShoppingCartSettings.ReservationReminderHoursBefore = ShoppingCartSettings.MaxReservationReminderHoursBefore + 1;

        var result = await _validator.ValidateAsync(model);

        Assert.AreEqual("ShoppingCartSettings.ReservationReminderHoursBefore", result.Errors.Single().PropertyName);
    }

    [TestMethod]
    public async Task Validate_LoyaltyPointsSettingsInvalid_ErrorOfThePostedField()
    {
        var model = Model();
        model.LoyaltyPointsSettings.PointsForPurchases_Awarded = (int)OrderStatusSystem.Pending;

        var result = await _validator.ValidateAsync(model);

        Assert.AreEqual("LoyaltyPointsSettings.PointsForPurchases_Awarded", result.Errors.Single().PropertyName);
    }
}
