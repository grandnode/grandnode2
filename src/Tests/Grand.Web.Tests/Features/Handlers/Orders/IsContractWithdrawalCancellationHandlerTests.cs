using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Domain.Orders;
using Grand.Domain.Shipping;
using Grand.Web.Features.Handlers.Orders;
using Grand.Web.Features.Models.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Web.Tests.Features.Handlers.Orders;

[TestClass]
public class IsContractWithdrawalCancellationHandlerTests
{
    private readonly IsContractWithdrawalCancellationHandler _handler;
    private readonly Order _order;
    private readonly List<Shipment> _shipments = [];

    public IsContractWithdrawalCancellationHandlerTests()
    {
        //paid and waiting to be shipped
        _order = new Order {
            Id = "o1", OrderStatusId = (int)OrderStatusSystem.Processing, ShippingStatusId = ShippingStatus.Pending
        };
        var shipmentService = new Mock<IShipmentService>();
        shipmentService.Setup(x => x.GetShipmentsByOrder("o1")).ReturnsAsync(_shipments);
        _handler = new IsContractWithdrawalCancellationHandler(shipmentService.Object);
    }

    private Task<bool> Handle() =>
        _handler.Handle(new IsContractWithdrawalCancellation { Order = _order }, CancellationToken.None);

    [TestMethod]
    public async Task Handle_NothingShippedYet_Cancellation()
    {
        Assert.IsTrue(await Handle());
    }

    [TestMethod]
    public async Task Handle_ShipmentMadeNotSentYet_NoCancellation()
    {
        _shipments.Add(new Shipment { Id = "sh1", OrderId = "o1" });

        Assert.IsFalse(await Handle());
    }

    [TestMethod]
    [DataRow(ShippingStatus.ShippingNotRequired)]
    [DataRow(ShippingStatus.PartiallyShipped)]
    [DataRow(ShippingStatus.Shipped)]
    [DataRow(ShippingStatus.Delivered)]
    public async Task Handle_ShippedOrWithoutShipping_NoCancellation(ShippingStatus shippingStatus)
    {
        _order.ShippingStatusId = shippingStatus;

        Assert.IsFalse(await Handle());
    }

    [TestMethod]
    [DataRow(OrderStatusSystem.Cancelled)]
    [DataRow(OrderStatusSystem.Complete)]
    public async Task Handle_CancelledOrComplete_NoCancellation(OrderStatusSystem orderStatus)
    {
        _order.OrderStatusId = (int)orderStatus;

        Assert.IsFalse(await Handle());
    }
}
