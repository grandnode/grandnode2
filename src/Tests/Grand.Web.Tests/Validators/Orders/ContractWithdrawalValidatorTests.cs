using Grand.Infrastructure.Validators;
using Grand.Web.Common.Localization;
using Grand.Web.Models.Orders;
using Grand.Web.Validators.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Validators.Orders;

[TestClass]
public class ContractWithdrawalValidatorTests
{
    private readonly ContractWithdrawalValidator _validator;

    public ContractWithdrawalValidatorTests()
    {
        var translation = new Mock<IRequestTranslationService>();
        translation.Setup(x => x.GetResource(It.IsAny<string>())).Returns((string key) => key);

        _validator = new ContractWithdrawalValidator(new List<IValidatorConsumer<ContractWithdrawalModel>>(),
            translation.Object);
    }

    private static ContractWithdrawalModel Model() =>
        new() { OrderNumber = "1042", Email = "Ann@Example.com", Name = "Ann Smith" };

    [TestMethod]
    public async Task Validate_AllFields_Valid()
    {
        var result = await _validator.ValidateAsync(Model());

        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task Validate_EmptyFields_Required()
    {
        var result = await _validator.ValidateAsync(new ContractWithdrawalModel());

        CollectionAssert.AreEquivalent(new[] {
            "MerchandiseReturns.Withdrawal.OrderNumber.Required", "MerchandiseReturns.Withdrawal.Email.Required",
            "MerchandiseReturns.Withdrawal.Name.Required"
        }, result.Errors.Select(x => x.ErrorMessage).ToArray());
    }

    [TestMethod]
    public async Task Validate_NameTooLong_Error()
    {
        var model = Model();
        model.Name = new string('a', ContractWithdrawalValidator.MaxNameLength + 1);

        var result = await _validator.ValidateAsync(model);

        Assert.IsTrue(result.Errors.Any(x => x.ErrorMessage == "MerchandiseReturns.Withdrawal.Name.TooLong"));
    }
}
