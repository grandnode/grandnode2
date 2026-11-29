using Grand.Domain.Catalog;
using Grand.Infrastructure.Validators;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.AdminShared.Validators.Catalog;
using Grand.Web.Common.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Admin.Tests.Validators;

[TestClass]
public class GenerateCalendarModelValidatorTests
{
    private readonly GenerateCalendarModelValidator _validator =
        new(new List<IValidatorConsumer<ProductModel.GenerateCalendarModel>>(), Translations());

    private static IRequestTranslationService Translations()
    {
        var mock = new Mock<IRequestTranslationService>();
        mock.Setup(t => t.GetResource(It.IsAny<string>())).Returns("message");
        return mock.Object;
    }

    private static ProductModel.GenerateCalendarModel Model(IntervalUnit unit = IntervalUnit.Hour) => new() {
        StartDate = new DateTime(2030, 1, 7),
        EndDate = new DateTime(2030, 1, 7),
        StartTime = new DateTime(2030, 1, 7, 8, 0, 0),
        EndTime = new DateTime(2030, 1, 7, 18, 0, 0),
        Interval = 1,
        IntervalUnit = (int)unit,
        Quantity = 1,
        Monday = true
    };

    private async Task AssertInvalid(ProductModel.GenerateCalendarModel model, string propertyName)
    {
        var result = await _validator.ValidateAsync(model);

        Assert.IsFalse(result.IsValid);
        Assert.AreEqual(propertyName, result.Errors.Single().PropertyName);
    }

    [TestMethod]
    [DataRow(IntervalUnit.Minute)]
    [DataRow(IntervalUnit.Hour)]
    [DataRow(IntervalUnit.Day)]
    public async Task Complete_IsValid(IntervalUnit unit)
    {
        Assert.IsTrue((await _validator.ValidateAsync(Model(unit))).IsValid);
    }

    [TestMethod]
    public async Task NoStartDate_IsInvalid()
    {
        var model = Model();
        model.StartDate = null;

        await AssertInvalid(model, nameof(model.StartDate));
    }

    [TestMethod]
    public async Task NoEndDate_IsInvalid()
    {
        var model = Model();
        model.EndDate = null;

        await AssertInvalid(model, nameof(model.EndDate));
    }

    [TestMethod]
    public async Task EndDateBeforeStartDate_IsInvalid()
    {
        var model = Model();
        model.EndDate = model.StartDate!.Value.AddDays(-1);

        await AssertInvalid(model, nameof(model.EndDate));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public async Task IntervalNotPositive_IsInvalid(int interval)
    {
        var model = Model();
        model.Interval = interval;

        await AssertInvalid(model, nameof(model.Interval));
    }

    //slots by minutes or hours fill the hours of each day; a longer step is a calendar by days
    [TestMethod]
    [DataRow(IntervalUnit.Minute, 24 * 60)]
    [DataRow(IntervalUnit.Hour, 24)]
    [DataRow(IntervalUnit.Hour, 3_000_000)]
    public async Task IntervalOfADayOrMoreByMinutesOrHours_IsInvalid(IntervalUnit unit, int interval)
    {
        var model = Model(unit);
        model.Interval = interval;

        await AssertInvalid(model, nameof(model.Interval));
    }

    [TestMethod]
    [DataRow(IntervalUnit.Minute, 24 * 60 - 1)]
    [DataRow(IntervalUnit.Hour, 23)]
    [DataRow(IntervalUnit.Day, 48)]
    public async Task IntervalShorterThanADayOrByDays_IsValid(IntervalUnit unit, int interval)
    {
        var model = Model(unit);
        model.Interval = interval;

        Assert.IsTrue((await _validator.ValidateAsync(model)).IsValid);
    }

    [TestMethod]
    public async Task UnknownIntervalUnit_IsInvalid()
    {
        var model = Model();
        model.IntervalUnit = 7;

        await AssertInvalid(model, nameof(model.IntervalUnit));
    }

    [TestMethod]
    public async Task NoWeekDay_IsInvalid()
    {
        var model = Model();
        model.Monday = false;

        await AssertInvalid(model, nameof(model.Monday));
    }

    [TestMethod]
    public async Task EndTimeBeforeStartTime_IsInvalid()
    {
        var model = Model();
        model.EndTime = model.StartTime.AddMinutes(-1);

        await AssertInvalid(model, nameof(model.EndTime));
    }

    //the end time is the last slot of a day, so equal times give one slot a day
    [TestMethod]
    public async Task EndTimeEqualToStartTime_IsValid()
    {
        var model = Model();
        model.EndTime = model.StartTime;

        Assert.IsTrue((await _validator.ValidateAsync(model)).IsValid);
    }

    [TestMethod]
    public async Task QuantityNotPositive_IsInvalid()
    {
        var model = Model();
        model.Quantity = 0;

        await AssertInvalid(model, nameof(model.Quantity));
    }

    //a calendar by days takes no times and no quantity
    [TestMethod]
    public async Task Day_IgnoresTimesAndQuantity()
    {
        var model = Model(IntervalUnit.Day);
        model.EndTime = model.StartTime.AddHours(-1);
        model.Quantity = 0;

        Assert.IsTrue((await _validator.ValidateAsync(model)).IsValid);
    }
}
