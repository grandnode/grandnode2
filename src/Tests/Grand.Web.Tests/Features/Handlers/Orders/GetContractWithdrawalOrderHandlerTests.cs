using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Domain.Common;
using Grand.Domain.Orders;
using Grand.Web.Features.Handlers.Orders;
using Grand.Web.Features.Models.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Orders;

[TestClass]
public class GetContractWithdrawalOrderHandlerTests
{
    private readonly GetContractWithdrawalOrderHandler _handler;
    private readonly Order _order;
    private readonly Mock<IOrderService> _orderService = new();

    public GetContractWithdrawalOrderHandlerTests()
    {
        //a guest's order: the address is kept in the billing address only
        _order = new Order {
            Id = "o1", OrderNumber = 1042, StoreId = "s1",
            BillingAddress = new Address { Email = "Ann@Example.com" }
        };
        _orderService.Setup(x => x.GetOrderByNumber(1042)).ReturnsAsync(_order);
        _handler = new GetContractWithdrawalOrderHandler(_orderService.Object);
    }

    private Task<Order?> Find(string? number, string? email, string storeId = "s1") =>
        _handler.Handle(new GetContractWithdrawalOrder { OrderNumber = number, Email = email, StoreId = storeId },
            CancellationToken.None);

    [TestMethod]
    public async Task Handle_BillingEmail_MatchedWhateverTheCaseAndSpaces()
    {
        Assert.AreSame(_order, await Find(" 1042 ", " ann@EXAMPLE.com "));
    }

    [TestMethod]
    public async Task Handle_AccountEmailOfTheOrder_Matched()
    {
        _order.CustomerEmail = "account@example.com";

        Assert.AreSame(_order, await Find("1042", "ACCOUNT@example.com"));
    }

    [TestMethod]
    public async Task Handle_OtherEmail_None()
    {
        Assert.IsNull(await Find("1042", "someone@example.com"));
    }

    [TestMethod]
    public async Task Handle_UnknownNumber_None()
    {
        Assert.IsNull(await Find("1043", "ann@example.com"));
    }

    [TestMethod]
    public async Task Handle_OrderOfAnotherStore_None()
    {
        Assert.IsNull(await Find("1042", "ann@example.com", "s2"));
    }

    [TestMethod]
    public async Task Handle_DeletedOrder_None()
    {
        _order.Deleted = true;

        Assert.IsNull(await Find("1042", "ann@example.com"));
    }

    [TestMethod]
    [DataRow("abc")]
    [DataRow("-1042")]
    [DataRow("0")]
    [DataRow("")]
    public async Task Handle_NotAnOrderNumber_NoLookup(string number)
    {
        Assert.IsNull(await Find(number, "ann@example.com"));
        _orderService.Verify(x => x.GetOrderByNumber(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public async Task Handle_OrderWithoutEmail_None()
    {
        _order.BillingAddress = new Address();

        Assert.IsNull(await Find("1042", "ann@example.com"));
    }
}
