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
using Grand.Web.Common.Startup;
using Grand.Web.Controllers;
using Grand.Web.Features.Models.Orders;
using Grand.Web.Models.Orders;
using Grand.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Reflection;

namespace Grand.Web.Tests.Controllers;

/// <summary>
///     The withdrawal from the contract: the form, the link sent to the order's mailbox, the summary to confirm, and
///     the return it saves
/// </summary>
[TestClass]
public class MerchandiseReturnControllerWithdrawalTests
{
    private const string ErrorsKey = "grand.notifications.Error";

    private readonly Customer _buyer = new() { Id = "buyer", Email = "buyer@example.com" };
    private readonly MerchandiseReturnController _controller;
    private readonly ContractWithdrawalLinkService _links = new(new EphemeralDataProtectionProvider());
    private readonly Mock<IMediator> _mediator;
    private readonly Order _order;
    private readonly Order _othersOrder = new() { Id = "o2", OrderNumber = 7, CustomerId = "someone-else", StoreId = "s1" };

    private readonly OrderSettings _orderSettings = new()
        { MerchandiseReturnsEnabled = true, ContractWithdrawalEnabled = true };

    private readonly DomainHost _host = new() { HostName = "store.example" };
    private ContractWithdrawalCancelCommand? _cancelCommand;
    private bool _cancellation;
    private bool _cancelled;
    private ContractWithdrawalCommand? _command;
    private Order? _found;
    private SendContractWithdrawalLinkCommand? _linkCommand;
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
        orders.Setup(x => x.GetOrderById("o2")).ReturnsAsync(_othersOrder);

        _mediator = new Mock<IMediator>();
        _mediator.Setup(x => x.Send(It.IsAny<GetContractWithdrawalOrder>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _found);
        _mediator.Setup(x => x.Send(It.IsAny<GetReturnableQuantitiesQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _returnable);
        _mediator.Setup(x => x.Send(It.IsAny<ContractWithdrawalCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<MerchandiseReturnSubmitResult>, CancellationToken>((c, _) =>
                _command = (ContractWithdrawalCommand)c)
            .ReturnsAsync(() => _result);
        _mediator.Setup(x => x.Send(It.IsAny<IsContractWithdrawalCancellation>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _cancellation);
        _mediator.Setup(x => x.Send(It.IsAny<ContractWithdrawalCancelCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<bool>, CancellationToken>((c, _) => _cancelCommand = (ContractWithdrawalCancelCommand)c)
            .ReturnsAsync(() => _cancelled);
        _mediator.Setup(x => x.Send(It.IsAny<SendContractWithdrawalLinkCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<bool>, CancellationToken>((c, _) => _linkCommand = (SendContractWithdrawalLinkCommand)c)
            .ReturnsAsync(true);

        var translation = new Mock<IRequestTranslationService>();
        translation.Setup(x => x.GetResource(It.IsAny<string>())).Returns((string key) => key);
        translation.Setup(x => x.GetResource("MerchandiseReturns.Withdrawal.Done")).Returns("Received {0}");
        translation.Setup(x => x.GetResource("MerchandiseReturns.Withdrawal.Cancelled")).Returns("Cancelled {0}");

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
                new CookieOptionsFactory(new SecurityConfig(), new HttpContextAccessor()), _orderSettings,
                new Mock<ICustomerService>().Object, groupService.Object),
            new Mock<ICountryService>().Object);
        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        _controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        _controller.Url = new Mock<IUrlHelper>().Object;
    }

    private static ContractWithdrawalModel Model() =>
        new() { OrderNumber = " 1042 ", Email = " BILLING@example.com ", Name = " Ann Smith " };

    private List<string> Errors() => _controller.TempData[ErrorsKey] as List<string> ?? [];

    [TestMethod]
    public async Task Get_WithdrawalOff_RedirectsHome()
    {
        _orderSettings.ContractWithdrawalEnabled = false;

        var result = await _controller.ContractWithdrawal((string?)null);

        Assert.AreEqual("HomePage", ((RedirectToRouteResult)result).RouteName);
    }

    [TestMethod]
    public async Task Get_ReturnsOffWithdrawalOn_OwnOrderFilledIn()
    {
        //the withdrawal does not follow the merchandise returns' switch
        _orderSettings.MerchandiseReturnsEnabled = false;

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
    public async Task Post_WithdrawalOff_NotFoundWithABody()
    {
        _orderSettings.ContractWithdrawalEnabled = false;

        var result = await _controller.ContractWithdrawal(Model(), _links);

        Assert.IsInstanceOfType<NotFoundObjectResult>(result);
    }

    [TestMethod]
    public async Task Post_Invalid_FormAgainAndNoLookup()
    {
        _controller.ModelState.AddModelError("Name", "MerchandiseReturns.Withdrawal.Name.Required");

        var result = await _controller.ContractWithdrawal(Model(), _links);

        Assert.IsNull(((ViewResult)result).ViewName);
        _mediator.Verify(x => x.Send(It.IsAny<GetContractWithdrawalOrder>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Post_OwnOrder_SummaryWithTheTokenAndNoLink()
    {
        var result = await _controller.ContractWithdrawal(Model(), _links);

        var view = (ViewResult)result;
        Assert.AreEqual("ContractWithdrawalConfirm", view.ViewName);
        var model = (ContractWithdrawalModel)view.Model!;
        Assert.AreEqual("1042", model.OrderNumber);
        Assert.AreEqual(3, model.Quantity);
        Assert.IsNull(model.Result);
        //the token carries what was typed, trimmed: the confirmation reads it, not posted fields
        Assert.AreEqual(new ContractWithdrawalLink("o1", "Ann Smith", "BILLING@example.com"),
            _links.Read(model.Token, "s1"));
        Assert.IsNull(_linkCommand);
        Assert.IsNull(_command);
        _mediator.Verify(x => x.Send(It.Is<GetContractWithdrawalOrder>(q =>
                q.OrderNumber == " 1042 " && q.Email == "BILLING@example.com" && q.StoreId == "s1"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task Post_OwnOrderNothingLeft_FormAgainWithNotAvailable()
    {
        _returnable = new Dictionary<string, int> { ["a"] = 0 };

        var result = await _controller.ContractWithdrawal(Model(), _links);

        Assert.AreEqual("ContractWithdrawal", ((RedirectToRouteResult)result).RouteName);
        CollectionAssert.Contains(Errors(), "MerchandiseReturns.Withdrawal.NotAvailable");
    }

    [TestMethod]
    public async Task Post_OwnOrderNothingShipped_SummaryOfTheCancellation()
    {
        //nothing delivered, so nothing to return: the withdrawal cancels the order instead
        _returnable = new Dictionary<string, int> { ["a"] = 0 };
        _cancellation = true;

        var result = await _controller.ContractWithdrawal(Model(), _links);

        var view = (ViewResult)result;
        Assert.AreEqual("ContractWithdrawalConfirm", view.ViewName);
        var model = (ContractWithdrawalModel)view.Model!;
        Assert.IsTrue(model.CancelsOrder);
        Assert.AreEqual(0, model.Quantity);
        Assert.IsNotNull(model.Token);
        Assert.IsEmpty(Errors());
    }

    [TestMethod]
    public async Task Post_AnotherCustomersOrder_LinkToTheOrdersMailboxAndTheNeutralAnswer()
    {
        _found = _othersOrder;

        var result = await _controller.ContractWithdrawal(Model(), _links);

        var view = (ViewResult)result;
        Assert.IsNull(view.ViewName);
        var model = (ContractWithdrawalModel)view.Model!;
        Assert.AreEqual("MerchandiseReturns.Withdrawal.LinkSent", model.Result);
        //nothing of the order is shown: no summary, no item count, the fields emptied
        Assert.AreEqual(0, model.Quantity);
        Assert.IsNull(model.Token);
        Assert.IsNull(model.OrderNumber);
        Assert.IsNotNull(_linkCommand);
        Assert.AreSame(_othersOrder, _linkCommand.Order);
        Assert.AreEqual("Ann Smith", _linkCommand.Name);
        Assert.AreEqual("BILLING@example.com", _linkCommand.Email);
        Assert.AreSame(_host, _linkCommand.Host);
        Assert.IsNull(_command);
    }

    [TestMethod]
    public async Task Post_OrderNotFound_TheSameAnswerAndNoLink()
    {
        _found = null;

        var result = await _controller.ContractWithdrawal(Model(), _links);

        var model = (ContractWithdrawalModel)((ViewResult)result).Model!;
        Assert.AreEqual("MerchandiseReturns.Withdrawal.LinkSent", model.Result);
        Assert.IsTrue(_controller.ModelState.IsValid);
        Assert.IsNull(_linkCommand);
    }

    [TestMethod]
    public async Task ConfirmGet_LinkOfTheMail_SummaryOfAnotherCustomersOrder()
    {
        //the link reached the order's mailbox: whoever opens it there may confirm
        var token = _links.Token(_othersOrder, "Ann Smith", "ann@example.com");

        var result = await _controller.ContractWithdrawalConfirm(token, _links);

        var view = (ViewResult)result;
        Assert.AreEqual("ContractWithdrawalConfirm", view.ViewName);
        var model = (ContractWithdrawalModel)view.Model!;
        Assert.AreEqual("7", model.OrderNumber);
        Assert.AreEqual("ann@example.com", model.Email);
        Assert.AreEqual(token, model.Token);
    }

    [TestMethod]
    public async Task ConfirmGet_ChangedToken_FormWithInvalidLink()
    {
        var result = await _controller.ContractWithdrawalConfirm("not-a-token", _links);

        Assert.AreEqual("ContractWithdrawal", ((RedirectToRouteResult)result).RouteName);
        CollectionAssert.Contains(Errors(), "MerchandiseReturns.Withdrawal.InvalidLink");
    }

    [TestMethod]
    public async Task ConfirmGet_TokenOfAnotherStore_FormWithInvalidLink()
    {
        var token = _links.Token(new Order { Id = "o1", StoreId = "s2" }, "Ann Smith", "ann@example.com");

        var result = await _controller.ContractWithdrawalConfirm(token, _links);

        Assert.AreEqual("ContractWithdrawal", ((RedirectToRouteResult)result).RouteName);
        CollectionAssert.Contains(Errors(), "MerchandiseReturns.Withdrawal.InvalidLink");
    }

    [TestMethod]
    public async Task ConfirmPost_Saved_RedirectedToTheAcknowledgementThatSurvivesAReload()
    {
        _result.MerchandiseReturns.Add(new MerchandiseReturn { Id = "r1" });
        var token = _links.Token(_order, "Ann Smith", "billing@example.com");

        var result = await _controller.ContractWithdrawalConfirmSubmit(token, _links);

        Assert.AreEqual("ContractWithdrawalDone", ((RedirectToRouteResult)result).RouteName);
        Assert.IsNotNull(_command);
        Assert.AreSame(_order, _command.Order);
        Assert.AreEqual("Ann Smith", _command.Name);
        Assert.AreEqual("billing@example.com", _command.Email);
        Assert.AreEqual("l1", _command.LanguageId);
        Assert.AreSame(_host, _command.Host);

        for (var i = 0; i < 2; i++)
        {
            var done = (ViewResult)_controller.ContractWithdrawalDone();
            Assert.AreEqual("ContractWithdrawalConfirm", done.ViewName);
            Assert.AreEqual("Received 1042", ((ContractWithdrawalModel)done.Model!).Result);
        }
    }

    [TestMethod]
    public async Task ConfirmPost_NothingShipped_CancelledInsteadOfAReturn()
    {
        _cancelled = true;
        var token = _links.Token(_order, "Ann Smith", "billing@example.com");

        var result = await _controller.ContractWithdrawalConfirmSubmit(token, _links);

        Assert.AreEqual("ContractWithdrawalDone", ((RedirectToRouteResult)result).RouteName);
        Assert.IsNotNull(_cancelCommand);
        Assert.AreSame(_order, _cancelCommand.Order);
        //who declared it comes from the token, as for the return
        Assert.AreEqual("Ann Smith", _cancelCommand.Name);
        Assert.AreEqual("billing@example.com", _cancelCommand.Email);
        Assert.IsNull(_command);
        var done = (ViewResult)_controller.ContractWithdrawalDone();
        Assert.AreEqual("Cancelled 1042", ((ContractWithdrawalModel)done.Model!).Result);
    }

    [TestMethod]
    public async Task ConfirmPost_ChangedToken_NothingSaved()
    {
        var result = await _controller.ContractWithdrawalConfirmSubmit("not-a-token", _links);

        Assert.AreEqual("ContractWithdrawal", ((RedirectToRouteResult)result).RouteName);
        CollectionAssert.Contains(Errors(), "MerchandiseReturns.Withdrawal.InvalidLink");
        Assert.IsNull(_command);
    }

    [TestMethod]
    public async Task ConfirmPost_SubmitRefused_FormWithTheError()
    {
        //e.g. another return took the quantity since the summary was shown
        _result = new MerchandiseReturnSubmitResult { Error = MerchandiseReturnErrors.SubmitQuantityExceeded };

        var result = await _controller.ContractWithdrawalConfirmSubmit(
            _links.Token(_order, "Ann Smith", "billing@example.com"), _links);

        Assert.AreEqual("ContractWithdrawal", ((RedirectToRouteResult)result).RouteName);
        CollectionAssert.Contains(Errors(), MerchandiseReturnErrors.SubmitQuantityExceeded);
    }

    [TestMethod]
    public async Task ConfirmPost_WithdrawalOff_NotFoundAndNothingSaved()
    {
        _orderSettings.ContractWithdrawalEnabled = false;

        var result = await _controller.ContractWithdrawalConfirmSubmit(
            _links.Token(_order, "Ann Smith", "billing@example.com"), _links);

        Assert.IsInstanceOfType<NotFoundObjectResult>(result);
        Assert.IsNull(_command);
    }

    [TestMethod]
    public void Done_NothingSaved_RedirectsToTheForm()
    {
        var result = _controller.ContractWithdrawalDone();

        Assert.AreEqual("ContractWithdrawal", ((RedirectToRouteResult)result).RouteName);
    }

    [TestMethod]
    [DataRow(nameof(MerchandiseReturnController.ContractWithdrawal))]
    [DataRow(nameof(MerchandiseReturnController.ContractWithdrawalConfirmSubmit))]
    public void Posts_ShareTheGuestOrderLimit(string action)
    {
        //one budget per address for every step and for the guest order page, which guess the same secret
        var post = typeof(MerchandiseReturnController).GetMethods()
            .Single(m => m.Name == action && m.GetCustomAttribute<HttpPostAttribute>() != null);

        Assert.AreEqual(GrandCommonStartup.GuestOrderRateLimitPolicy,
            post.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
    }
}
