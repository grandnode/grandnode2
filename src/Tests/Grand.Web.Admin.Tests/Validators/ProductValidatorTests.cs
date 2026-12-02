using Grand.Domain.Catalog;
using Grand.Domain.Common;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Validators.Catalog;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Validators;

[TestClass]
public class ProductValidatorTests
{
    private readonly ProductValidator _validator =
        new(new List<IValidatorConsumer<ProductModel>>(), Translations(), new CommonSettings());

    private static IRequestTranslationService Translations()
    {
        var mock = new Mock<IRequestTranslationService>();
        mock.Setup(t => t.GetResource(It.IsAny<string>())).Returns("message");
        return mock.Object;
    }

    private static ProductModel Reservation(IntervalUnit unit, int interval) => new() {
        Name = "Room",
        ProductTypeId = (int)ProductType.Reservation,
        IntervalUnitId = (int)unit,
        Interval = interval
    };

    private async Task AssertInvalid(ProductModel model, string propertyName)
    {
        var result = await _validator.ValidateAsync(model);

        Assert.IsFalse(result.IsValid);
        Assert.AreEqual(propertyName, result.Errors.Single().PropertyName);
    }

    [TestMethod]
    [DataRow(IntervalUnit.Minute, 24 * 60 - 1)]
    [DataRow(IntervalUnit.Hour, 23)]
    [DataRow(IntervalUnit.Day, 1)]
    [DataRow(IntervalUnit.Day, 48)]
    public async Task Reservation_IntervalShorterThanADayOrByDays_IsValid(IntervalUnit unit, int interval)
    {
        Assert.IsTrue((await _validator.ValidateAsync(Reservation(unit, interval))).IsValid);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public async Task Reservation_IntervalNotPositive_IsInvalid(int interval)
    {
        await AssertInvalid(Reservation(IntervalUnit.Day, interval), nameof(ProductModel.Interval));
    }

    //slots by minutes or hours fill the hours of each day; a longer step is a calendar by days
    [TestMethod]
    [DataRow(IntervalUnit.Minute, 24 * 60)]
    [DataRow(IntervalUnit.Hour, 24)]
    [DataRow(IntervalUnit.Hour, 3_000_000)]
    public async Task Reservation_IntervalOfADayOrMoreByMinutesOrHours_IsInvalid(IntervalUnit unit, int interval)
    {
        await AssertInvalid(Reservation(unit, interval), nameof(ProductModel.Interval));
    }

    [TestMethod]
    public async Task Reservation_UnknownIntervalUnit_IsInvalid()
    {
        var model = Reservation(IntervalUnit.Day, 1);
        model.IntervalUnitId = 7;

        await AssertInvalid(model, nameof(ProductModel.IntervalUnitId));
    }

    [TestMethod]
    public async Task Reservation_BookingRules_ZeroAndEqualLengths_AreValid()
    {
        var model = Reservation(IntervalUnit.Day, 1);
        model.ReservationMinimumDays = 3;
        model.ReservationMaximumDays = 3;

        Assert.IsTrue((await _validator.ValidateAsync(model)).IsValid);
        Assert.IsTrue((await _validator.ValidateAsync(Reservation(IntervalUnit.Day, 1))).IsValid);
    }

    [TestMethod]
    [DataRow(nameof(ProductModel.ReservationMinimumDays), -1)]
    [DataRow(nameof(ProductModel.ReservationMaximumDays), -1)]
    [DataRow(nameof(ProductModel.ReservationLeadTimeHours), -1)]
    [DataRow(nameof(ProductModel.ReservationHorizonDays), -1)]
    [DataRow(nameof(ProductModel.ReservationLeadTimeHours), 24 * 365 + 1)]
    [DataRow(nameof(ProductModel.ReservationHorizonDays), 3651)]
    public async Task Reservation_BookingRuleOutOfRange_IsInvalid(string propertyName, int value)
    {
        var model = Reservation(IntervalUnit.Day, 1);
        typeof(ProductModel).GetProperty(propertyName)!.SetValue(model, value);

        await AssertInvalid(model, propertyName);
    }

    [TestMethod]
    public async Task Reservation_DaysAboveAYear_AreInvalid()
    {
        var model = Reservation(IntervalUnit.Day, 1);
        model.ReservationMinimumDays = 366;
        model.ReservationMaximumDays = 366;

        var result = await _validator.ValidateAsync(model);

        CollectionAssert.AreEquivalent(
            new[] { nameof(ProductModel.ReservationMinimumDays), nameof(ProductModel.ReservationMaximumDays) },
            result.Errors.Select(x => x.PropertyName).ToArray());
    }

    [TestMethod]
    public async Task Reservation_MaximumDaysBelowTheMinimum_IsInvalid()
    {
        var model = Reservation(IntervalUnit.Day, 1);
        model.ReservationMinimumDays = 3;
        model.ReservationMaximumDays = 2;

        await AssertInvalid(model, nameof(ProductModel.ReservationMaximumDays));
    }

    //a product of another type keeps whatever interval it has: none is used
    [TestMethod]
    public async Task NotAReservation_IgnoresTheInterval()
    {
        var model = new ProductModel {
            Name = "Book", ProductTypeId = (int)ProductType.SimpleProduct, Interval = 0, IntervalUnitId = 7
        };

        Assert.IsTrue((await _validator.ValidateAsync(model)).IsValid);
    }
}
