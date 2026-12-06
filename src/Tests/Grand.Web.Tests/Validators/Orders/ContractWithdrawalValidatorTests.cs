using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Orders;
using Grand.Infrastructure;
using Grand.Infrastructure.Validators;
using Grand.Mediator;
using Grand.Web.Common.Localization;
using Grand.Web.Features.Models.Orders;
using Grand.Web.Models.Orders;
using Grand.Web.Validators.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Validators.Orders;

[TestClass]
public class ContractWithdrawalValidatorTests
{
    private readonly Mock<IMediator> _mediator = new();
    private readonly ContractWithdrawalValidator _validator;
    private bool _allowed = true;
    private Order? _found = new() { Id = "o1", OrderNumber = 1042, StoreId = "s1" };

    public ContractWithdrawalValidatorTests()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetContractWithdrawalOrder>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _found);
        _mediator.Setup(x => x.Send(It.IsAny<IsMerchandiseReturnAllowedQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _allowed);

        var translation = new Mock<IRequestTranslationService>();
        translation.Setup(x => x.GetResource(It.IsAny<string>())).Returns((string key) => key);
        var storeContext = new Mock<IStoreContext>();
        storeContext.Setup(x => x.CurrentStore).Returns(new Domain.Stores.Store { Id = "s1" });
        var contextAccessor = new Mock<IContextAccessor>();
        contextAccessor.Setup(x => x.StoreContext).Returns(storeContext.Object);

        _validator = new ContractWithdrawalValidator(new List<IValidatorConsumer<ContractWithdrawalModel>>(),
            _mediator.Object, contextAccessor.Object, translation.Object);
    }

    private static ContractWithdrawalModel Model() =>
        new() { OrderNumber = "1042", Email = "Ann@Example.com", Name = "Ann Smith" };

    [TestMethod]
    public async Task Validate_OrderFoundAndReturnable_Valid()
    {
        var result = await _validator.ValidateAsync(Model());

        Assert.IsTrue(result.IsValid);
    }

    [TestMethod]
    public async Task Validate_LooksUpTheOrderInTheCurrentStoreOnly()
    {
        await _validator.ValidateAsync(Model());

        _mediator.Verify(x => x.Send(It.Is<GetContractWithdrawalOrder>(q =>
            q.OrderNumber == "1042" && q.Email == "Ann@Example.com" && q.StoreId == "s1"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task Validate_NoMatchingOrder_NeutralErrorAndNothingMoreAsked()
    {
        //a wrong number, a wrong address and another store's order: the lookup finds none of them
        _found = null;

        var result = await _validator.ValidateAsync(Model());

        Assert.AreEqual("MerchandiseReturns.Withdrawal.NotFound", result.Errors.Single().ErrorMessage);
        _mediator.Verify(x => x.Send(It.IsAny<IsMerchandiseReturnAllowedQuery>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Validate_WindowEndedOrNothingLeft_NotAvailable()
    {
        _allowed = false;

        var result = await _validator.ValidateAsync(Model());

        Assert.AreEqual("MerchandiseReturns.Withdrawal.NotAvailable", result.Errors.Single().ErrorMessage);
    }

    [TestMethod]
    public async Task Validate_EmptyFields_RequiredAndNoLookup()
    {
        var result = await _validator.ValidateAsync(new ContractWithdrawalModel());

        CollectionAssert.AreEquivalent(new[] {
            "MerchandiseReturns.Withdrawal.OrderNumber.Required", "MerchandiseReturns.Withdrawal.Email.Required",
            "MerchandiseReturns.Withdrawal.Name.Required"
        }, result.Errors.Select(x => x.ErrorMessage).ToArray());
        _mediator.Verify(x => x.Send(It.IsAny<GetContractWithdrawalOrder>(), It.IsAny<CancellationToken>()),
            Times.Never);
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
