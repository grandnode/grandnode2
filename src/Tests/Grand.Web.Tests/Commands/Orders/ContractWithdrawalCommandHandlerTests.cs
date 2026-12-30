using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Customers;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Stores;
using Grand.Mediator;
using Grand.Web.Commands.Handler.Orders;
using Grand.Web.Commands.Models.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Commands.Orders;

[TestClass]
public class ContractWithdrawalCommandHandlerTests
{
    private readonly ContractWithdrawalCommandHandler _handler;
    private readonly DomainHost _host = new() { HostName = "store.example" };
    private readonly Mock<IMerchandiseReturnMessageProviderService> _messages = new();
    private readonly Order _order;
    private readonly Mock<IOrderService> _orders = new();
    private readonly MerchandiseReturnSubmitResult _result = new();
    private readonly Mock<IMerchandiseReturnWorkflowService> _workflow = new();
    private MerchandiseReturnSubmitRequest? _request;
    private Dictionary<string, int> _returnable;

    public ContractWithdrawalCommandHandlerTests()
    {
        _order = new Order {
            Id = "o1", OrderNumber = 1042, StoreId = "s1", CustomerId = "c1", CustomerLanguageId = "customer-language"
        };
        _order.OrderItems.Add(new OrderItem { Id = "a", ProductId = "p1", Quantity = 3 });
        _order.OrderItems.Add(new OrderItem { Id = "b", ProductId = "not-returnable", Quantity = 1 });
        _order.OrderItems.Add(new OrderItem { Id = "c", ProductId = "p3", Quantity = 2 });
        //a has one returned already, b's product cannot be returned: the query leaves both out of what is left
        _returnable = new Dictionary<string, int> { ["a"] = 2, ["b"] = 0, ["c"] = 2 };

        var mediator = new Mock<IMediator>();
        mediator.Setup(x => x.Send(It.IsAny<GetReturnableQuantitiesQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _returnable);
        _workflow.Setup(x => x.Submit(It.IsAny<MerchandiseReturnSubmitRequest>()))
            .Callback<MerchandiseReturnSubmitRequest>(r => _request = r)
            .ReturnsAsync(() => _result);

        var customer = new Customer { Id = "c1", OwnerId = "owner" };
        var customerService = new Mock<ICustomerService>();
        customerService.Setup(x => x.GetCustomerById("c1")).ReturnsAsync(customer);
        var groupService = new Mock<IGroupService>();
        groupService.Setup(x => x.IsOwner(customer)).ReturnsAsync(false);
        var translation = new Mock<ITranslationService>();
        translation.Setup(x => x.GetResource("MerchandiseReturns.Withdrawal.Comments", "l1", "", false))
            .Returns("Withdrawal by {0} ({1})");

        _handler = new ContractWithdrawalCommandHandler(mediator.Object, _workflow.Object, _messages.Object,
            _orders.Object, customerService.Object, groupService.Object, translation.Object,
            new LanguageSettings { DefaultAdminLanguageId = "admin-language" });
    }

    private ContractWithdrawalCommand Command() => new() {
        Order = _order, Name = "Ann Smith", Email = "ann@example.com", LanguageId = "l1", Host = _host
    };

    [TestMethod]
    public async Task Handle_OneSubmitOfEveryQuantityLeft_NotReturnableSkipped()
    {
        await _handler.Handle(Command(), CancellationToken.None);

        _workflow.Verify(x => x.Submit(It.IsAny<MerchandiseReturnSubmitRequest>()), Times.Once);
        Assert.IsNotNull(_request);
        CollectionAssert.AreEqual(new[] {
            new MerchandiseReturnSubmitItem("a", 2, null, null),
            new MerchandiseReturnSubmitItem("c", 2, null, null)
        }, _request.Items.ToArray());
    }

    [TestMethod]
    public async Task Handle_NoReasonNoActionNoReturnMethod()
    {
        await _handler.Handle(Command(), CancellationToken.None);

        Assert.IsNotNull(_request);
        Assert.IsTrue(_request.Items.All(x => x.ReasonId == null && x.ActionId == null));
        Assert.IsTrue(_request.WithoutReturnShipping);
        Assert.IsNull(_request.ReturnShipping);
        //marked for the staff, apart from the returns customers ask for
        Assert.IsTrue(_request.ContractWithdrawal);
    }

    [TestMethod]
    public async Task Handle_Saved_StaffNoteOnTheOrderForEachReturn()
    {
        _result.MerchandiseReturns.Add(new MerchandiseReturn { Id = "r1", ReturnNumber = 7 });

        await _handler.Handle(Command(), CancellationToken.None);

        _orders.Verify(x => x.InsertOrderNote(It.Is<OrderNote>(n =>
            n.OrderId == "o1" && !n.DisplayToCustomer &&
            n.Note == "Withdrawal from the contract declared online - merchandise return #7")), Times.Once);
    }

    [TestMethod]
    public async Task Handle_Refused_NoOrderNote()
    {
        _result.Error = MerchandiseReturnErrors.SubmitQuantityExceeded;

        await _handler.Handle(Command(), CancellationToken.None);

        _orders.Verify(x => x.InsertOrderNote(It.IsAny<OrderNote>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_ReturnOfTheOrdersCustomerInItsStore_NameKept()
    {
        await _handler.Handle(Command(), CancellationToken.None);

        Assert.IsNotNull(_request);
        Assert.AreSame(_order, _request.Order);
        Assert.AreEqual("s1", _request.StoreId);
        Assert.AreEqual("c1", _request.CustomerId);
        Assert.AreEqual("owner", _request.OwnerId);
        Assert.AreEqual("l1", _request.LanguageId);
        Assert.AreEqual("Withdrawal by Ann Smith (ann@example.com)", _request.Comments);
    }

    [TestMethod]
    public async Task Handle_Saved_CustomerAndStoreOwnerMessagesOfEachReturn()
    {
        var merchandiseReturn = new MerchandiseReturn { Id = "r1" };
        _result.MerchandiseReturns.Add(merchandiseReturn);

        var result = await _handler.Handle(Command(), CancellationToken.None);

        Assert.AreSame(_result, result);
        _messages.Verify(x => x.SendNewMerchandiseReturnStoreOwnerMessage(merchandiseReturn, _order,
            "admin-language", _host), Times.Once);
        //the acknowledgement of the withdrawal, not the generic return message, to the address the withdrawal named
        _messages.Verify(x => x.SendContractWithdrawalCustomerMessage(merchandiseReturn, _order,
            "ann@example.com", "customer-language", _host), Times.Once);
        _messages.Verify(x => x.SendNewMerchandiseReturnCustomerMessage(It.IsAny<MerchandiseReturn>(),
            It.IsAny<Order>(), It.IsAny<string>(), It.IsAny<DomainHost>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_Refused_NoMessage()
    {
        _result.Error = MerchandiseReturnErrors.SubmitQuantityExceeded;

        var result = await _handler.Handle(Command(), CancellationToken.None);

        Assert.AreEqual(MerchandiseReturnErrors.SubmitQuantityExceeded, result.Error);
        _messages.Verify(x => x.SendContractWithdrawalCustomerMessage(It.IsAny<MerchandiseReturn>(),
            It.IsAny<Order>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DomainHost>()), Times.Never);
        _messages.Verify(x => x.SendNewMerchandiseReturnStoreOwnerMessage(It.IsAny<MerchandiseReturn>(),
            It.IsAny<Order>(), It.IsAny<string>(), It.IsAny<DomainHost>()), Times.Never);
    }
}
