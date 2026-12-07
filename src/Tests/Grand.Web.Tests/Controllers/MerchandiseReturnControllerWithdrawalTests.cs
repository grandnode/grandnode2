using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Storage;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Infrastructure;
using Grand.Infrastructure.Configuration;
using Grand.Mediator;
using Grand.Web.Commands.Models.Orders;
using Grand.Web.Common.Localization;
using Grand.Web.Common.Security.Authentication;
using Grand.Web.Controllers;
using Grand.Web.Features.Models.Orders;
using Grand.Web.Models.Orders;
using Grand.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     The withdrawal from the contract: the form, the summary to confirm, and the return it saves
/// </summary>
[TestClass]
public class MerchandiseReturnControllerWithdrawalTests
{
    private readonly Customer _buyer = new() { Id = "buyer", Email = "buyer@example.com" };
    private readonly MerchandiseReturnController _controller;
    private readonly Mock<IMediator> _mediator;
    private readonly Order _order;
    private readonly OrderSettings _orderSettings = new() { MerchandiseReturnsEnabled = true };
    private readonly DomainHost _host = new() { HostName = "store.example" };
    private ContractWithdrawalCommand? _command;
    private Order? _found;
    private MerchandiseReturnSubmitResult _result = new();
    private Dictionary<string, int> _returnable = new() { ["a"] = 2, ["b"] = 0, ["c"] = 1 };

    public MerchandiseReturnControllerWithdrawalTests()
    {
        _order = new Order {
            Id = "o1", OrderNumber = 1042, CustomerId = "buyer", StoreId = "s1", CustomerEmail = "buyer@example.com",
            BillingAddress = new Address { Email = "billing@example.com", FirstName = "Ann", LastName = "Smith" }
        };
        _found = _order;

        var work = new Mock<IWorkContext>();
        work.Setup(x => x.CurrentCustomer).Returns(_buyer);
        work.Setup(x => x.WorkingLanguage).Returns(new Language { Id = "l1" });
        var storeContext = new Mock<IStoreContext>();
        storeContext.Setup(x => x.CurrentStore).Returns(new Domain.Stores.Store { Id = "s1" });
        storeContext.Setup(x => x.CurrentHost).Returns(_host);
        var context = new Mock<IContextAccessor>();
        context.Setup(x => x.WorkContext).Returns(work.Object);
        context.Setup(x => x.StoreContext).Returns(storeContext.Object);

        var orders = new Mock<IOrderService>();
        orders.Setup(x => x.GetOrderById("o1")).ReturnsAsync(_order);
        orders.Setup(x => x.GetOrderById("o2"))
            .ReturnsAsync(new Order { Id = "o2", OrderNumber = 7, CustomerId = "someone-else", StoreId = "s1" });

        _mediator = new Mock<IMediator>();
        _mediator.Setup(x => x.Send(It.IsAny<GetContractWithdrawalOrder>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _found);
        _mediator.Setup(x => x.Send(It.IsAny<GetReturnableQuantitiesQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _returnable);
        _mediator.Setup(x => x.Send(It.IsAny<ContractWithdrawalCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<MerchandiseReturnSubmitResult>, CancellationToken>((c, _) =>
                _command = (ContractWithdrawalCommand)c)
            .ReturnsAsync(() => _result);

        var translation = new Mock<IRequestTranslationService>();
        translation.Setup(x => x.GetResource(It.IsAny<string>())).Returns((string key) => key);
        translation.Setup(x => x.GetResource("MerchandiseReturns.Withdrawal.Done")).Returns("Received {0}");

        var groupService = new Mock<IGroupService>();
        groupService.Setup(x => x.IsOwner(_buyer)).ReturnsAsync(true);

        //a browser that holds no guest grant
        var httpContext = new DefaultHttpContext();
        var httpContextAccessor = new Mock<IHttpContextAccessor>();
        httpContextAccessor.Setup(x => x.HttpContext).Returns(httpContext);

        _controller = new MerchandiseReturnController(new Mock<IMerchandiseReturnService>().Object,
            new Mock<IPickupPointService>().Object, orders.Object, context.Object, groupService.Object,
            translation.Object, _mediator.Object, new Mock<IMerchandiseReturnLabelService>().Object,
            new Mock<IDownloadService>().Object, new AddressSettings(), _orderSettings,
            new Mock<IMerchandiseReturnWorkflowService>().Object,
            new GuestOrderGrantService(httpContextAccessor.Object, new EphemeralDataProtectionProvider(),
                new CookieOptionsFactory(new SecurityConfig()), _orderSettings,
                new Mock<ICustomerService>().Object, groupService.Object),
            new Mock<ICountryService>().Object);
        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        _controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        _controller.Url = new Mock<IUrlHelper>().Object;
    }

    private static ContractWithdrawalModel Model() =>
        new() { OrderNumber = " 1042 ", Email = "BILLING@example.com", Name = " Ann Smith " };

    [TestMethod]
    public async Task Get_ReturnsDisabled_RedirectsHome()
    {
        _orderSettings.MerchandiseReturnsEnabled = false;

        var result = await _controller.ContractWithdrawal((string?)null);

        Assert.AreEqual("HomePage", ((RedirectToRouteResult)result).RouteName);
    }

    [TestMethod]
    public async Task Get_OwnOrder_FilledInFromTheOrder()
    {
        var result = await _controller.ContractWithdrawal("o1");

        var model = (ContractWithdrawalModel)((ViewResult)result).Model!;
        Assert.AreEqual("1042", model.OrderNumber);
        Assert.AreEqual("billing@example.com", model.Email);
        Assert.AreEqual("Ann Smith", model.Name);
    }

    [TestMethod]
    public async Task Get_AnotherCustomersOrder_LeftEmpty()
    {
        var result = await _controller.ContractWithdrawal("o2");

        var model = (ContractWithdrawalModel)((ViewResult)result).Model!;
        Assert.IsNull(model.OrderNumber);
        Assert.IsNull(model.Email);
        Assert.IsNull(model.Name);
    }

    [TestMethod]
    public async Task Post_ReturnsDisabled_NotFoundWithABody()
    {
        _orderSettings.MerchandiseReturnsEnabled = false;

        var result = await _controller.ContractWithdrawal(Model());

        Assert.IsInstanceOfType<NotFoundObjectResult>(result);
    }

    [TestMethod]
    public async Task Post_Invalid_FormAgainAndNoLookup()
    {
        _controller.ModelState.AddModelError("", "MerchandiseReturns.Withdrawal.NotFound");

        var result = await _controller.ContractWithdrawal(Model());

        Assert.IsNull(((ViewResult)result).ViewName);
        _mediator.Verify(x => x.Send(It.IsAny<GetContractWithdrawalOrder>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Post_OrderNotFound_FormAgainWithTheNeutralError()
    {
        _found = null;

        var result = await _controller.ContractWithdrawal(Model());

        Assert.IsNull(((ViewResult)result).ViewName);
        Assert.AreEqual("MerchandiseReturns.Withdrawal.NotFound",
            _controller.ModelState[""]!.Errors.Single().ErrorMessage);
    }

    [TestMethod]
    public async Task Post_Found_SummaryOfTheItemsLeftToReturn()
    {
        var result = await _controller.ContractWithdrawal(Model());

        var view = (ViewResult)result;
        Assert.AreEqual("ContractWithdrawalConfirm", view.ViewName);
        var model = (ContractWithdrawalModel)view.Model!;
        Assert.AreEqual("1042", model.OrderNumber);
        Assert.AreEqual(3, model.Quantity);
        Assert.IsNull(model.Result);
        //the summary saves nothing
        _mediator.Verify(x => x.Send(It.IsAny<ContractWithdrawalCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _mediator.Verify(x => x.Send(It.Is<GetContractWithdrawalOrder>(q =>
                q.OrderNumber == " 1042 " && q.Email == "BILLING@example.com" && q.StoreId == "s1"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task Post_WindowEndedOrNothingLeft_FormAgainWithNotAvailable()
    {
        _returnable = new Dictionary<string, int> { ["a"] = 0 };

        var result = await _controller.ContractWithdrawal(Model());

        Assert.IsNull(((ViewResult)result).ViewName);
        Assert.AreEqual("MerchandiseReturns.Withdrawal.NotAvailable",
            _controller.ModelState[""]!.Errors.Single().ErrorMessage);
    }

    [TestMethod]
    public async Task Confirm_OrderNotFound_FormAgainAndNothingSaved()
    {
        _found = null;

        var result = await _controller.ContractWithdrawalConfirm(Model());

        Assert.AreEqual("ContractWithdrawal", ((ViewResult)result).ViewName);
        Assert.IsNull(_command);
    }

    [TestMethod]
    public async Task Confirm_Saved_AcknowledgedOnThePage()
    {
        _result.MerchandiseReturns.Add(new MerchandiseReturn { Id = "r1" });

        var result = await _controller.ContractWithdrawalConfirm(Model());

        var view = (ViewResult)result;
        Assert.AreEqual("ContractWithdrawalConfirm", view.ViewName);
        Assert.AreEqual("Received 1042", ((ContractWithdrawalModel)view.Model!).Result);
        Assert.IsNotNull(_command);
        Assert.AreSame(_order, _command.Order);
        Assert.AreEqual("Ann Smith", _command.Name);
        Assert.AreEqual("BILLING@example.com", _command.Email);
        Assert.AreEqual("l1", _command.LanguageId);
        Assert.AreSame(_host, _command.Host);
    }

    [TestMethod]
    public async Task Confirm_SubmitRefused_FormAgainWithTheError()
    {
        //e.g. another return took the quantity since the summary was shown
        _result = new MerchandiseReturnSubmitResult { Error = MerchandiseReturnErrors.SubmitQuantityExceeded };

        var result = await _controller.ContractWithdrawalConfirm(Model());

        Assert.AreEqual("ContractWithdrawal", ((ViewResult)result).ViewName);
        Assert.AreEqual(MerchandiseReturnErrors.SubmitQuantityExceeded,
            _controller.ModelState[""]!.Errors.Single().ErrorMessage);
    }

    [TestMethod]
    public async Task Confirm_ReturnsDisabled_NotFoundAndNothingSaved()
    {
        _orderSettings.MerchandiseReturnsEnabled = false;

        var result = await _controller.ContractWithdrawalConfirm(Model());

        Assert.IsInstanceOfType<NotFoundObjectResult>(result);
        Assert.IsNull(_command);
    }
}
