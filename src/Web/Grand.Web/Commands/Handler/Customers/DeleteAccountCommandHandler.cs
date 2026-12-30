using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Domain.Localization;
using Grand.Web.Commands.Models.Customers;
using Grand.Mediator;

namespace Grand.Web.Commands.Handler.Customers;

public class DeleteAccountCommandHandler : IRequestHandler<DeleteAccountCommand, bool>
{
    private readonly ICustomerService _customerService;
    private readonly LanguageSettings _languageSettings;
    private readonly ICustomerMessageProviderService _customerMessageProviderService;

    public DeleteAccountCommandHandler(
        ICustomerService customerService,
        ICustomerMessageProviderService customerMessageProviderService,
        LanguageSettings languageSettings)
    {
        _customerService = customerService;
        _customerMessageProviderService = customerMessageProviderService;
        _languageSettings = languageSettings;
    }

    public async Task<bool> Handle(DeleteAccountCommand request, CancellationToken cancellationToken)
    {
        //send notification to customer
        await _customerMessageProviderService.SendCustomerDeleteStoreOwnerMessage(request.Customer,
            _languageSettings.DefaultAdminLanguageId, host: request.Host);

        //delete account
        await _customerService.DeleteCustomer(request.Customer);

        return true;
    }
}