using Grand.Business.Checkout.Commands.Handlers.Orders;
using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Domain.Payments;
using Grand.Mediator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

[TestClass]
public class RefundOfflineCommandHandlerTests
{
    private RefundOfflineCommandHandler _handler;
    private Mock<IMediator> _mediatorMock;
    private Mock<IMessageProviderService> _messageProviderServiceMock;
    private Mock<IOrderService> _orderServiceMock;
    private Mock<IPaymentTransactionService> _paymentTransactionMock;

    [TestInitialize]
    public void Init()
    {
        _mediatorMock = new Mock<IMediator>();
        _orderServiceMock = new Mock<IOrderService>();
        _paymentTransactionMock = new Mock<IPaymentTransactionService>();
        _messageProviderServiceMock = new Mock<IMessageProviderService>();

        _handler = new RefundOfflineCommandHandler(_mediatorMock.Object, _orderServiceMock.Object,
            _paymentTransactionMock.Object, _messageProviderServiceMock.Object, new LanguageSettings());
    }

    [TestMethod]
    public async Task Handle_PaidLessThanTheTotal_RefundsWhatWasPaid_AndIsRefunded()
    {
        var transaction = new PaymentTransaction {
            TransactionAmount = 100, PaidAmount = 30, TransactionStatus = TransactionStatus.PartialPaid
        };
        var order = new Order { OrderTotal = 100, PaidAmount = 30, CustomerLanguageId = "lang" };
        _mediatorMock.Setup(x => x.Send(It.IsAny<CanRefundOfflineQuery>(), default)).ReturnsAsync(true);
        _orderServiceMock.Setup(x => x.GetOrderByGuid(It.IsAny<Guid>())).ReturnsAsync(order);

        await _handler.Handle(new RefundOfflineCommand { PaymentTransaction = transaction }, default);

        Assert.AreEqual(30, transaction.RefundedAmount);
        Assert.AreEqual(TransactionStatus.Refunded, transaction.TransactionStatus);
        Assert.AreEqual(30, order.RefundedAmount);
        Assert.AreEqual(PaymentStatus.Refunded, order.PaymentStatusId);
        _messageProviderServiceMock.Verify(x => x.SendOrderRefundedCustomerMessage(order, 30, "lang"), Times.Once);
    }
}
