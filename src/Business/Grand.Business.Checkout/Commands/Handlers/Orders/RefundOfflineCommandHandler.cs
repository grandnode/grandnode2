using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Events.Checkout.Orders;
using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Domain.Localization;
using Grand.Domain.Payments;
using Grand.SharedKernel;
using Grand.Mediator;

namespace Grand.Business.Checkout.Commands.Handlers.Orders;

public class RefundOfflineCommandHandler : IRequestHandler<RefundOfflineCommand, bool>
{
    private readonly LanguageSettings _languageSettings;
    private readonly IMediator _mediator;
    private readonly IOrderMessageProviderService _orderMessageProviderService;
    private readonly IOrderService _orderService;
    private readonly IPaymentTransactionService _paymentTransactionService;
    private readonly IPaymentTransactionHistoryService _paymentTransactionHistoryService;

    public RefundOfflineCommandHandler(
        IMediator mediator,
        IOrderService orderService,
        IPaymentTransactionService paymentTransactionService,
        IOrderMessageProviderService orderMessageProviderService,
        LanguageSettings languageSettings,
        IPaymentTransactionHistoryService paymentTransactionHistoryService)
    {
        _mediator = mediator;
        _orderService = orderService;
        _paymentTransactionService = paymentTransactionService;
        _orderMessageProviderService = orderMessageProviderService;
        _languageSettings = languageSettings;
        _paymentTransactionHistoryService = paymentTransactionHistoryService;
    }

    public async Task<bool> Handle(RefundOfflineCommand request, CancellationToken cancellationToken)
    {
        var paymentTransaction = request.PaymentTransaction;
        ArgumentNullException.ThrowIfNull(paymentTransaction);

        var canRefundOffline =
            await _mediator.Send(new CanRefundOfflineQuery { PaymentTransaction = paymentTransaction },
                cancellationToken);
        if (!canRefundOffline)
            throw new GrandException("You can't refund this payment transaction");

        //only what was paid goes back, as the online refund gives it back
        var amountToRefund = paymentTransaction.PaidAmount;

        paymentTransaction.RefundedAmount += amountToRefund;
        paymentTransaction.TransactionStatus = paymentTransaction.AmountLeftToRefund() > 0
            ? TransactionStatus.PartiallyRefunded
            : TransactionStatus.Refunded;
        await _paymentTransactionService.UpdatePaymentTransaction(paymentTransaction);


        var order = await _orderService.GetOrderByGuid(paymentTransaction.OrderGuid);
        ArgumentNullException.ThrowIfNull(order);

        //update order info
        order.RefundedAmount += amountToRefund;
        order.PaymentStatusId = paymentTransaction.AmountLeftToRefund() > 0
            ? PaymentStatus.PartiallyRefunded
            : PaymentStatus.Refunded;

        await _orderService.UpdateOrder(order);
        await _paymentTransactionHistoryService.Record(paymentTransaction, order, PaymentTransactionEntryType.Refund,
            amountToRefund, request.CreatedBy, request.Reference, request.Note);


        //check order status
        await _mediator.Send(new CheckOrderStatusCommand { Order = order }, cancellationToken);

        //notifications for store owner
        await _orderMessageProviderService.SendOrderRefundedStoreOwnerMessage(order, amountToRefund,
            _languageSettings.DefaultAdminLanguageId);

        //notifications for customer
        await _orderMessageProviderService.SendOrderRefundedCustomerMessage(order, amountToRefund, order.CustomerLanguageId);

        //raise event       
        await _mediator.Publish(new PaymentTransactionRefundedEvent(paymentTransaction, amountToRefund),
            cancellationToken);
        return true;
    }
}