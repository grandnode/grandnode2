using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Domain.Shipping;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class CheckOrderStatusCommandHandlerTests
{
    private CheckOrderStatusCommandHandler _handler;
    private Mock<IMediator> _mediatorMock;
    private Mock<IOrderService> _orderSerivce;
    private OrderSettings _settings;

    public CheckOrderStatusCommandHandlerTests()
    {
        _mediatorMock = new Mock<IMediator>();
        _orderSerivce = new Mock<IOrderService>();
        _settings = new OrderSettings();
        _handler = new CheckOrderStatusCommandHandler(_mediatorMock.Object, _orderSerivce.Object, _settings);
    }

    [TestMethod]
    public async Task Handle_OrderAwaitingApproval_IsNeverChanged()
    {
        var order = new Order {
            PaymentStatusId = PaymentStatus.Paid,
            PaidDateUtc = null,
            ShippingStatusId = ShippingStatus.ShippingNotRequired,
            OrderStatusId = (int)OrderStatusSystem.AwaitingApproval
        };

        var result = await _handler.Handle(new CheckOrderStatusCommand { Order = order }, default);

        Assert.IsTrue(result);
        Assert.AreEqual((int)OrderStatusSystem.AwaitingApproval, order.OrderStatusId);
        Assert.IsNull(order.PaidDateUtc);
        _orderSerivce.Verify(c => c.UpdateOrder(It.IsAny<Order>()), Times.Never);
        _mediatorMock.Verify(c => c.Send(It.IsAny<SetOrderStatusCommand>(), default), Times.Never);
    }

    [TestMethod]
    public async Task Handle_CancellationInterrupted_APaymentDoesNotMoveTheOrderOn()
    {
        var order = new Order {
            PaymentStatusId = PaymentStatus.Paid,
            PaidDateUtc = DateTime.UtcNow,
            ShippingStatusId = ShippingStatus.ShippingNotRequired,
            OrderStatusId = (int)OrderStatusSystem.Pending,
            CancellationStartedOnUtc = DateTime.UtcNow
        };

        Assert.IsTrue(await _handler.Handle(new CheckOrderStatusCommand { Order = order }, default));

        _mediatorMock.Verify(c => c.Send(It.IsAny<SetOrderStatusCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Handle_InvokeExpectedMethods()
    {
        var request = new CheckOrderStatusCommand {
            Order = new Order {
                PaymentStatusId = PaymentStatus.Paid,
                PaidDateUtc = null,
                OrderStatusId = (int)OrderStatusSystem.Pending
            }
        };


        await _handler.Handle(request, default);
        _orderSerivce.Verify(c => c.UpdateOrder(request.Order), Times.Once);
        _mediatorMock.Verify(c => c.Send(It.IsAny<SetOrderStatusCommand>(), default), Times.AtLeastOnce);
    }
}