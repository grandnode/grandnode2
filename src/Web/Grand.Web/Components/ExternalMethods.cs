using Grand.Business.Core.Interfaces.Authentication;
using Grand.Infrastructure;
using Grand.Web.Common.Components;
using Grand.Web.Models.Customer;
using Microsoft.AspNetCore.Mvc;

namespace Grand.Web.Components;

public class ExternalMethodsViewComponent : BaseViewComponent
{
    private readonly IExternalAuthenticationService _externalAuthenticationService;
    private readonly IContextAccessor _contextAccessor;

    public ExternalMethodsViewComponent(
        IExternalAuthenticationService externalAuthenticationService,
        IContextAccessor contextAccessor)
    {
        _externalAuthenticationService = externalAuthenticationService;
        _contextAccessor = contextAccessor;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var models = _externalAuthenticationService
            .LoadActiveAuthenticationProviders(_contextAccessor.WorkContext.CurrentCustomer, _contextAccessor.StoreContext.CurrentStore);

        var linked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (HttpContext.User.Identity?.IsAuthenticated == true)
        {
            var records = await _externalAuthenticationService.GetExternalIdentifiers(_contextAccessor.WorkContext.CurrentCustomer);
            foreach (var record in records)
                if (!string.IsNullOrEmpty(record.ProviderSystemName))
                    linked.Add(record.ProviderSystemName);
        }

        var model = new List<ExternalAuthenticationMethodModel>();
        foreach (var item in models)
        {
            if (linked.Contains(item.SystemName))
                continue;

            var viewComponentName = await item.GetPublicViewComponentName();
            model.Add(new ExternalAuthenticationMethodModel {
                ViewComponentName = viewComponentName
            });
        }

        return View(model);
    }
}