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

    private static ProductModel.GenerateCalendarModel Model() => new() {
        StartDate = new DateTime(2030, 1, 7),
        EndDate = new DateTime(2030, 1, 7),
        StartTime = new DateTime(2030, 1, 7, 8, 0, 0),
        EndTime = new DateTime(2030, 1, 7, 18, 0, 0),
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
    public async Task Complete_IsValid()
    {
        Assert.IsTrue((await _validator.ValidateAsync(Model())).IsValid);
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

    //a calendar by days posts no times and no quantity
    [TestMethod]
    public async Task DatesAndWeekDaysOnly_IsValid()
    {
        var model = new ProductModel.GenerateCalendarModel {
            StartDate = new DateTime(2030, 1, 7),
            EndDate = new DateTime(2030, 1, 7),
            Monday = true
        };

        Assert.IsTrue((await _validator.ValidateAsync(model)).IsValid);
    }
}
