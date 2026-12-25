using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Localization;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Business.Core.Queries.Checkout.Orders;
using Grand.Business.Core.Utilities.Checkout;
using Grand.Domain.Localization;
using Grand.Domain.Orders;
using Grand.Mediator;
using Grand.Web.Commands.Models.Orders;

namespace Grand.Web.Commands.Handler.Orders;

public class ContractWithdrawalCommandHandler(
    IMediator mediator,
    IMerchandiseReturnWorkflowService merchandiseReturnWorkflowService,
    IMerchandiseReturnMessageProviderService merchandiseReturnMessageProviderService,
    IOrderService orderService,
    ICustomerService customerService,
    IGroupService groupService,
    ITranslationService translationService,
    LanguageSettings languageSettings)
    : IRequestHandler<ContractWithdrawalCommand, MerchandiseReturnSubmitResult>
{
    public async Task<MerchandiseReturnSubmitResult> Handle(ContractWithdrawalCommand request,
        CancellationToken cancellationToken)
    {
        var order = request.Order;

        //every item still returnable, all of it: the return period, products that cannot be returned and what
        //other returns took already are left out
        var returnable = await mediator.Send(new GetReturnableQuantitiesQuery { Order = order }, cancellationToken);
        var items = order.OrderItems
            .Where(x => returnable.GetValueOrDefault(x.Id) > 0)
            .Select(x => new MerchandiseReturnSubmitItem(x.Id, returnable[x.Id], null, null))
            .ToList();

        //the return is the order's customer's, whoever filled in the form: the order's number and address proved it
        var customer = await customerService.GetCustomerById(order.CustomerId);
        var result = await merchandiseReturnWorkflowService.Submit(new MerchandiseReturnSubmitRequest {
            Order = order,
            StoreId = order.StoreId,
            CustomerId = order.CustomerId ?? string.Empty,
            OwnerId = customer == null ? null : await groupService.IsOwner(customer) ? customer.Id : customer.OwnerId,
            LanguageId = request.LanguageId,
            Comments = string.Format(
                translationService.GetResource("MerchandiseReturns.Withdrawal.Comments", request.LanguageId),
                request.Name, request.Email),
            Items = items,
            //no reason is asked for, and no return method: the store tells the customer how to send the items back
            WithoutReturnShipping = true,
            ContractWithdrawal = true
        });

        foreach (var merchandiseReturn in result.MerchandiseReturns)
        {
            //the staff find the declaration on the order as well, with the return to handle it by
            await orderService.InsertOrderNote(new OrderNote {
                Note = $"Withdrawal from the contract declared online - merchandise return #{merchandiseReturn.ReturnNumber}",
                DisplayToCustomer = false,
                OrderId = order.Id
            });
            await merchandiseReturnMessageProviderService.SendNewMerchandiseReturnStoreOwnerMessage(merchandiseReturn,
                order, languageSettings.DefaultAdminLanguageId, request.Host);
            //the acknowledgement of the withdrawal, with the items it covers, to the address it named
            await merchandiseReturnMessageProviderService.SendContractWithdrawalCustomerMessage(merchandiseReturn,
                order, request.Email, order.CustomerLanguageId, request.Host);
        }

        return result;
    }
}
