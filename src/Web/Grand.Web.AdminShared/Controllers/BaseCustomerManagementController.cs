using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Customers;
using Grand.Business.Core.Interfaces.ExportImport;
using Grand.Business.Core.Interfaces.Messages;
using Grand.Domain.Common;
using Grand.Domain.Customers;
using Grand.Domain.Permissions;
using Grand.Infrastructure;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Customers;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Audit;
using Grand.Web.Common.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Grand.Web.Common.Localization;

namespace Grand.Web.AdminShared.Controllers;

public abstract class BaseCustomerManagementController(
    ICustomerService customerService,
    ICustomerViewModelService customerViewModelService,
    ICustomerManagerService customerManagerService,
    ICustomerAttributeParser customerAttributeParser,
    ICustomerAttributeService customerAttributeService,
    ICustomerMessageProviderService customerMessageProviderService,
    IGroupService groupService,
    IRequestTranslationService translationService,
    IContextAccessor contextAccessor,
    CustomerSettings customerSettings,
    IAdminDataScope<Customer> scope,
    IRequestPermissionService permissionService,
    IExportManager<Customer> exportManager)
    : BaseCustomerController(customerService, customerViewModelService, customerManagerService,
        customerAttributeParser, customerAttributeService, customerMessageProviderService, groupService,
        translationService, contextAccessor, customerSettings, scope)
{
    protected override void CheckTwoFactorEnabledWarning(Customer? existingCustomer, CustomerModel model)
    {
        var wasEnabled = existingCustomer is not null &&
            existingCustomer.GetUserFieldFromEntity<bool>(SystemCustomerFieldNames.TwoFactorEnabled);
        if (!wasEnabled && model.TwoFactorEnabled)
            Warning(TranslationService.GetResource("Admin.Customers.Customers.CannotTwoFactorEnabled"));
    }

    #region Impersonate / affiliate / bulk delete

    [PermissionAuthorizeAction(PermissionActionName.Preview)]
    [HttpPost]
    public async Task<IActionResult> Impersonate(string id, [FromServices] IAuditEventRecorder auditEventRecorder)
    {
        if (!(await LoadAuthorizedCustomer(id)).TryGet(out var customer, out var denied)) return denied;

        if (!await permissionService.Authorize(StandardPermission.AllowCustomerImpersonation))
        {
            Error("User does not have permission for the impersonate session");
            return RedirectToAction("Edit", new { id = customer.Id });
        }

        if (await IsAdministratorOutOfReach(customer))
        {
            Error("A non-admin user cannot impersonate as an administrator");
            return RedirectToAction("Edit", new { id = customer.Id });
        }

        await CustomerService.UpdateUserField(ContextAccessor.WorkContext.CurrentCustomer,
            SystemCustomerFieldNames.ImpersonatedCustomerId, customer.Id);
        await auditEventRecorder.ImpersonationStart(customer);
        return RedirectToAction("Index", "Home", new { area = "" });
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> RemoveAffiliate(string id)
    {
        if (!(await LoadAuthorizedCustomer(id)).TryGet(out var customer, out var denied)) return denied;

        customer.AffiliateId = "";
        await CustomerService.UpdateCustomerField(customer.Id, x => x.AffiliateId, customer.AffiliateId);
        return RedirectToAction("Edit", new { id = customer.Id });
    }

    [PermissionAuthorizeAction(PermissionActionName.Delete)]
    [HttpPost]
    public async Task<IActionResult> DeleteSelected(ICollection<string> selectedIds)
    {
        if (selectedIds == null || selectedIds.Count == 0) return Json(new { Result = true });

        var allowedIds = (await LoadAuthorizedCustomers(selectedIds)).Select(x => x.Id).ToList();
        if (allowedIds.Count > 0) await CustomerViewModelService.DeleteSelected(allowedIds);
        return Json(new { Result = true });
    }

    /// <summary>
    ///     The customers among <paramref name="ids" /> the caller may act on in bulk: those inside the
    ///     data scope, minus administrators when the caller is not one (as Delete and Impersonate).
    ///     Others are skipped silently, like BaseProductController's bulk actions.
    /// </summary>
    private async Task<IList<Customer>> LoadAuthorizedCustomers(IEnumerable<string> ids)
    {
        var customers = await CustomerService.GetCustomersByIds(ids.ToArray());

        var allowed = new List<Customer>();
        foreach (var customer in customers)
        {
            if (!await Scope.HasAccess(customer)) continue;
            if (await IsAdministratorOutOfReach(customer)) continue;
            allowed.Add(customer);
        }

        return allowed;
    }

    #endregion

    #region Export

    [PermissionAuthorizeAction(PermissionActionName.Export)]
    [HttpPost]
    [AuditExport("Customer")]
    public async Task<IActionResult> ExportExcelAll(CustomerListModel model)
    {
        var salesEmployeeId = await GroupService.IsSalesManager(ContextAccessor.WorkContext.CurrentCustomer)
            ? ContextAccessor.WorkContext.CurrentCustomer.SeId
            : "";

        var customers = await CustomerService.GetAllCustomers(
            customerGroupIds: model.SearchCustomerGroupIds.ToArray(),
            salesEmployeeId: salesEmployeeId,
            email: model.SearchEmail,
            username: model.SearchUsername,
            firstName: model.SearchFirstName,
            lastName: model.SearchLastName,
            company: model.SearchCompany,
            phone: model.SearchPhone,
            zipPostalCode: model.SearchZipPostalCode,
            loadOnlyWithShoppingCart: false);

        //the same rule as the selected export: administrators stay out of a non-administrator's file
        var exported = new List<Customer>();
        foreach (var customer in customers)
            if (!await IsAdministratorOutOfReach(customer))
                exported.Add(customer);

        try
        {
            var bytes = await exportManager.Export(exported, HttpContext.RequestAborted);
            return File(bytes, "text/xls", "customers.xlsx");
        }
        catch (Exception exc) when (!IsRequestAborted(exc))
        {
            Error(exc);
            return RedirectToAction("List");
        }
    }

    [PermissionAuthorizeAction(PermissionActionName.Export)]
    [HttpPost]
    [AuditExport("Customer")]
    public async Task<IActionResult> ExportExcelSelected(string selectedIds)
    {
        IList<Customer> customers = [];
        if (selectedIds != null)
        {
            var ids = selectedIds.Split([','], StringSplitOptions.RemoveEmptyEntries);
            customers = await LoadAuthorizedCustomers(ids);
        }

        var bytes = await exportManager.Export(customers, HttpContext.RequestAborted);
        return File(bytes, "text/xls", "customers.xlsx");
    }

    #endregion
}
