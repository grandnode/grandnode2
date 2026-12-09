using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.GiftVouchers;
using Grand.Domain.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class ReturnBackRedeemedGiftVouchersCommandHandlerTests
{
    private Mock<IGiftVoucherService> _giftVoucherServiceMock;
    private ReturnBackRedeemedGiftVouchersCommandHandler _handler;

    public ReturnBackRedeemedGiftVouchersCommandHandlerTests()
    {
        _giftVoucherServiceMock = new Mock<IGiftVoucherService>();
        _handler = new ReturnBackRedeemedGiftVouchersCommandHandler(_giftVoucherServiceMock.Object);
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
