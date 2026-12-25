using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Domain.Orders;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class ReturnBackRedeemedGiftVouchersCommandHandlerTests
{
    private Mock<IGiftVoucherService> _giftVoucherServiceMock;
    private ReturnBackRedeemedGiftVouchersCommandHandler _handler;
    private Mock<IOrderService> _orderServiceMock;

    public ReturnBackRedeemedGiftVouchersCommandHandlerTests()
    {
        _giftVoucherServiceMock = new Mock<IGiftVoucherService>();
        _orderServiceMock = new Mock<IOrderService>();
        _handler = new ReturnBackRedeemedGiftVouchersCommandHandler(_giftVoucherServiceMock.Object,
            _orderServiceMock.Object, new Mock<ILogger<ReturnBackRedeemedGiftVouchersCommandHandler>>().Object);
    }

    [TestMethod]
    public async Task Handle_GiftVouchersUsed_CancelsEachRedemptionOnce()
    {
        //Arrange
        _giftVoucherServiceMock.Setup(c => c.GetAllGiftVoucherUsageHistory("order1")).ReturnsAsync(
            new List<GiftVoucherUsageHistory> {
                new() { GiftVoucherId = "gv1", UsedWithOrderId = "order1", UsedValue = 10 },
                new() { GiftVoucherId = "gv2", UsedWithOrderId = "order1", UsedValue = 5 },
                new() { GiftVoucherId = "gv1", UsedWithOrderId = "order1", UsedValue = 2 }
            });
        var command = new ReturnBackRedeemedGiftVouchersCommand { Order = new Order { Id = "order1" } };

        //Act
        var result = await _handler.Handle(command, CancellationToken.None);

        //Assert
        Assert.IsTrue(result);
        _giftVoucherServiceMock.Verify(c => c.CancelRedemption("gv1", "order1"), Times.Once);
        _giftVoucherServiceMock.Verify(c => c.CancelRedemption("gv2", "order1"), Times.Once);
    }

    [TestMethod]
    public async Task Handle_GiftVoucherReturned_AddsOrderNoteWithCodeAndAmount()
    {
        //Arrange
        _giftVoucherServiceMock.Setup(c => c.GetAllGiftVoucherUsageHistory("order1")).ReturnsAsync(
            new List<GiftVoucherUsageHistory> {
                new() { GiftVoucherId = "gv1", UsedWithOrderId = "order1", UsedValue = 10 },
                new() { GiftVoucherId = "gv1", UsedWithOrderId = "order1", UsedValue = 2.5 }
            });
        _giftVoucherServiceMock.Setup(c => c.GetGiftVoucherById("gv1"))
            .ReturnsAsync(new GiftVoucher { Id = "gv1", Code = "abc-123" });
        var command = new ReturnBackRedeemedGiftVouchersCommand { Order = new Order { Id = "order1" } };

        //Act
        await _handler.Handle(command, CancellationToken.None);

        //Assert
        _orderServiceMock.Verify(c => c.InsertOrderNote(It.Is<OrderNote>(n =>
            n.OrderId == "order1" && !n.DisplayToCustomer && n.Note == "Gift voucher abc-123 returned: 12.50")),
            Times.Once);
    }

    [TestMethod]
    public async Task Handle_CancelRedemptionThrows_ReturnsTheOtherGiftVouchers()
    {
        //Arrange - the order is already cancelled, so a failed return must not stop the rest of it
        _giftVoucherServiceMock.Setup(c => c.GetAllGiftVoucherUsageHistory("order1")).ReturnsAsync(
            new List<GiftVoucherUsageHistory> {
                new() { GiftVoucherId = "gv1", UsedWithOrderId = "order1", UsedValue = 10 },
                new() { GiftVoucherId = "gv2", UsedWithOrderId = "order1", UsedValue = 5 }
            });
        _giftVoucherServiceMock.Setup(c => c.CancelRedemption("gv1", "order1"))
            .ThrowsAsync(new TimeoutException());
        var command = new ReturnBackRedeemedGiftVouchersCommand { Order = new Order { Id = "order1" } };

        //Act
        var result = await _handler.Handle(command, CancellationToken.None);

        //Assert
        Assert.IsTrue(result);
        _giftVoucherServiceMock.Verify(c => c.CancelRedemption("gv2", "order1"), Times.Once);
        _orderServiceMock.Verify(c => c.InsertOrderNote(It.IsAny<OrderNote>()), Times.Once);
    }

    [TestMethod]
    public async Task Handle_NoGiftVoucherUsed_CancelsNothing()
    {
        //Arrange - also the state after an earlier cancel removed the usage
        _giftVoucherServiceMock.Setup(c => c.GetAllGiftVoucherUsageHistory("order1"))
            .ReturnsAsync(new List<GiftVoucherUsageHistory>());
        var command = new ReturnBackRedeemedGiftVouchersCommand { Order = new Order { Id = "order1" } };

        //Act
        var result = await _handler.Handle(command, CancellationToken.None);

        //Assert
        Assert.IsFalse(result);
        _giftVoucherServiceMock.Verify(c => c.CancelRedemption(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Handle_OrderNull_ThrowException()
    {
        var command = new ReturnBackRedeemedGiftVouchersCommand { Order = null! };
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () =>
            await _handler.Handle(command, CancellationToken.None));
    }
}
