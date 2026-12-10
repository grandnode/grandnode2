using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Orders;
using Grand.Web.AdminShared.Validators.Orders;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Validators;

[TestClass]
public class OrderValidatorTests
{
    private readonly OrderValidator _validator = new(new List<IValidatorConsumer<OrderModel>>(), Translations());

    private static IRequestTranslationService Translations()
    {
        var mock = new Mock<IRequestTranslationService>();
        mock.Setup(t => t.GetResource(It.IsAny<string>())).Returns("message");
        return mock.Object;
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(-1.0)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    public async Task CurrencyRateNotPositiveOrNotFinite_IsInvalid(double rate)
    {
        var result = await _validator.ValidateAsync(new OrderModel { CurrencyRate = rate });

        Assert.IsFalse(result.IsValid);
        Assert.AreEqual(nameof(OrderModel.CurrencyRate), result.Errors.Single().PropertyName);
    }

    [TestMethod]
    public async Task PositiveCurrencyRate_IsValid()
    {
        var result = await _validator.ValidateAsync(new OrderModel { CurrencyRate = 0.7092 });

        Assert.IsTrue(result.IsValid);
    }
}
