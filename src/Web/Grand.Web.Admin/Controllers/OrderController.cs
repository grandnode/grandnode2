using Grand.Business.Core.Commands.Checkout.Orders;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Payments;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Pdf;
using Grand.Business.Core.Interfaces.ExportImport;
using Grand.Domain.Orders;
using Grand.Domain.Permissions;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.Admin.Extensions;
using Grand.Web.AdminShared.Controllers;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Orders;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Grand.Web.Common.Localization;

namespace Grand.Web.Admin.Controllers;

[AuthorizeAdmin]
[AutoValidateAntiforgeryToken]
[Area(Constants.AreaAdmin)]
[AuthorizeMenu]
public class OrderController(
    IOrderViewModelService orderViewModelService,
    IOrderService orderService,
    IOrderStatusService orderStatusService,
    IRequestTranslationService translationService,
    IContextAccessor contextAccessor,
    IPdfService pdfService,
    IMediator mediator,
    IAdminDataScope<Order> scope,
    IOrderNoteViewModelService orderNoteViewModelService,
    IOrderAddressViewModelService orderAddressViewModelService,
    IOrderProductViewModelService orderProductViewModelService,
    IExportManager<Order> exportManager,
    IPaymentTransactionService paymentTransactionService)
    : BaseOrderManagementController(orderViewModelService, orderService, orderStatusService,
        translationService, contextAccessor, pdfService, mediator, scope, orderNoteViewModelService,
        orderAddressViewModelService, orderProductViewModelService, paymentTransactionService)
{
    // Admin-exclusive: Store already holds the Export/Delete PermissionActionName grants (used by
    // PdfInvoiceAll/PdfInvoiceSelected/Delete today), so these three stay off both base classes -
    // see plan's Global Constraints and spec §3.6.

    [PermissionAuthorizeAction(PermissionActionName.Export)]
    [HttpPost]
    [AuditExport("Order")]
    public async Task<IActionResult> ExportExcelAll(OrderListModel model)
    {
        var orders = await OrderViewModelService.PrepareOrders(model);
        try
        {
            var bytes = await exportManager.Export(orders, HttpContext.RequestAborted);
            return File(bytes, "text/xls", "orders.xlsx");
        }
        catch (Exception exc) when (!IsRequestAborted(exc))
        {
            Error(exc);
            return RedirectToAction("List");
        }
    }

    [PermissionAuthorizeAction(PermissionActionName.Export)]
    [HttpPost]
    [AuditExport("Order")]
    public async Task<IActionResult> ExportExcelSelected(string selectedIds)
    {
        var orders = new List<Order>();
        if (selectedIds != null)
        {
            var ids = selectedIds.Split([','], StringSplitOptions.RemoveEmptyEntries).ToArray();
            orders.AddRange(await GetAccessibleOrders(ids));
        }

        var bytes = await exportManager.Export(orders, HttpContext.RequestAborted);
        return File(bytes, "text/xls", "orders.xlsx");
    }

    [PermissionAuthorizeAction(PermissionActionName.Delete)]
    [HttpPost]
    public async Task<IActionResult> DeleteSelected(
        ICollection<string> selectedIds,
        [FromServices] IShipmentService shipmentService)
    {
        if (selectedIds != null)
        {
            var orders = new List<Order>();
            orders.AddRange(await GetAccessibleOrders(selectedIds.ToArray()));
            foreach (var order in orders)
            {
                var shipments = await shipmentService.GetShipmentsByOrder(order.Id);
                if (shipments.Any())
                    Error("Some orders is in associated with shipments. Please delete it first.");
                else
                    await Mediator.Send(new DeleteOrderCommand { Order = order });
            }
        }

        return Json(new { Result = true });
    }

    //the ids come from the request and GetOrdersByIds does not filter them, so an order outside the
    //staff member's scope (a Sales Manager's other sales employees) is skipped, as in PdfInvoiceSelected
    private async Task<List<Order>> GetAccessibleOrders(string[] ids)
    {
        var orders = new List<Order>();
        foreach (var order in await OrderService.GetOrdersByIds(ids))
            if (await Scope.HasAccess(order))
                orders.Add(order);
        return orders;
    }
}
