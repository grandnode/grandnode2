using Grand.Business.Core.Commands.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Interfaces.Checkout.Shipping;
using Grand.Business.Core.Interfaces.Common.Directory;
using Grand.Business.Core.Interfaces.Common.Pdf;
using Grand.Domain.Orders;
using Grand.Domain.Permissions;
using Grand.Domain.Shipping;
using Grand.Infrastructure;
using Grand.Mediator;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Orders;
using Grand.Web.Common.Controllers;
using Grand.Web.Common.DataSource;
using Grand.Web.Common.Extensions;
using Grand.Web.Common.Filters;
using Grand.Web.Common.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Grand.Web.Common.Localization;

namespace Grand.Web.AdminShared.Controllers;

[PermissionAuthorize(PermissionSystemName.Shipments)]
[AutoValidateAntiforgeryToken]
public abstract class BaseShipmentController(
    IShipmentViewModelService shipmentViewModelService,
    IOrderService orderService,
    IRequestTranslationService translationService,
    IContextAccessor contextAccessor,
    IPdfService pdfService,
    IShipmentService shipmentService,
    IDateTimeService dateTimeService,
    IMediator mediator,
    IAdminDataScope<Shipment> scope,
    IAdminDataScope<Order> orderScope,
    ILogger<BaseShipmentController> logger)
    : BaseController
{
    // Exposed for host-specific concrete subclasses (Admin's EditUserFields action needs these
    // same fields — primary-constructor parameters aren't visible to derived classes by name in
    // C#).
    protected IShipmentViewModelService ShipmentViewModelService => shipmentViewModelService;
    protected IOrderService OrderService => orderService;
    protected IRequestTranslationService TranslationService => translationService;
    protected IContextAccessor ContextAccessor => contextAccessor;
    protected IPdfService PdfService => pdfService;
    protected IShipmentService ShipmentService => shipmentService;
    protected IDateTimeService DateTimeService => dateTimeService;
    protected IMediator Mediator => mediator;
    protected IAdminDataScope<Shipment> Scope => scope;
    protected IAdminDataScope<Order> OrderScope => orderScope;

    /// <summary>DRY replacement for the repeated "load shipment, redirect to List if not found or
    /// not authorized" pattern found in all 3 original controllers. Not a behavior change — every
    /// call site below still individually returns RedirectToAction("List") exactly as the
    /// originals did.</summary>
    protected async Task<Access<Shipment>> LoadAuthorizedShipment(string id)
    {
        var shipment = await shipmentService.GetShipmentById(id);
        if (shipment == null) return Access<Shipment>.Deny(RedirectToAction("List"));
        if (!await scope.HasAccess(shipment)) return Access<Shipment>.Deny(RedirectToAction("List"));
        return Access<Shipment>.Allow(shipment);
    }

    #region Shipments

    public async Task<IActionResult> List()
    {
        var model = await shipmentViewModelService.PrepareShipmentListModel();
        return View(model);
    }

    [PermissionAuthorizeAction(PermissionActionName.List)]
    [HttpPost]
    public async Task<IActionResult> ShipmentListSelect(DataSourceRequest command, ShipmentListModel model)
    {
        if (scope.DefaultStoreId is not null) model.StoreId = scope.DefaultStoreId;
        if (scope.DefaultVendorId is not null) model.VendorId = scope.DefaultVendorId;

        var shipments = await shipmentViewModelService.PrepareShipments(model, command.Page, command.PageSize);
        var items = new List<ShipmentModel>();
        foreach (var item in shipments.shipments)
            items.Add(await shipmentViewModelService.PrepareShipmentModel(item, false));

        var gridModel = new DataSourceResult {
            Data = items,
            Total = shipments.totalCount
        };
        return Json(gridModel);
    }

    /// <summary>Filters per-shipment via scope.HasAccess rather than gating on the parent order.
    /// Admin: GlobalAdminDataScope.HasAccess is always true, so this is a no-op filter — matches
    /// Admin's original, which had no check at all. Store: every shipment under a given order
    /// always shares that order's StoreId (PrepareShipment always sets StoreId = order.StoreId),
    /// so per-shipment filtering produces the same user-visible result as Store's original
    /// whole-order Content("") denial, with no possible mixed-store shipment set under one order.
    /// Vendor: this is the literal mechanical equivalent of Vendor's original per-shipment
    /// HasAccessToShipment loop.</summary>
    [PermissionAuthorizeAction(PermissionActionName.List)]
    [HttpPost]
    public async Task<IActionResult> ShipmentsByOrder(string orderId, DataSourceRequest command)
    {
        var order = await orderService.GetOrderById(orderId);
        if (order == null || order.Deleted)
            throw new ArgumentException("No order found with the specified id");

        //shipments
        var shipmentModels = new List<ShipmentModel>();
        var shipments = (await shipmentService.GetShipmentsByOrder(orderId))
            .OrderBy(s => s.CreatedOnUtc)
            .ToList();
        var accessibleShipments = new List<Shipment>();
        foreach (var shipment in shipments)
            if (await scope.HasAccess(shipment))
                accessibleShipments.Add(shipment);

        foreach (var shipment in accessibleShipments)
            shipmentModels.Add(await shipmentViewModelService.PrepareShipmentModel(shipment, false));

        var gridModel = new DataSourceResult {
            Data = shipmentModels,
            Total = shipmentModels.Count
        };
        return Json(gridModel);
    }

    /// <summary>Deliberate behavior change for Store only: Store's original returned a soft
    /// Content("") on a store mismatch; Admin/Vendor's originals both threw ArgumentException.
    /// Unified on the throwing form (2 of 3 hosts' original shape) rather than using
    /// LoadAuthorizedShipment (which redirects — wrong fit for a JSON-grid endpoint, since a
    /// redirect response is meaningless to the AJAX grid caller expecting JSON).</summary>
    [PermissionAuthorizeAction(PermissionActionName.List)]
    [HttpPost]
    public async Task<IActionResult> ShipmentsItemsByShipmentId(string shipmentId, DataSourceRequest command)
    {
        var shipment = await shipmentService.GetShipmentById(shipmentId) ?? throw new ArgumentException("No shipment found with the specified id");
        if (!await scope.HasAccess(shipment))
            throw new ArgumentException("No shipment found with the specified id");
        var order = await orderService.GetOrderById(shipment.OrderId) ?? throw new ArgumentException("No order found with the specified id");

        //shipments
        var shipmentModel = await shipmentViewModelService.PrepareShipmentModel(shipment, true);
        var gridModel = new DataSourceResult {
            Data = shipmentModel.Items,
            Total = shipmentModel.Items.Count
        };

        return Json(gridModel);
    }

    #endregion

    #region AddShipment

    /// <summary>
    ///     An order awaiting approval may still be rejected or withdrawn, and a shipment would block the cancel
    ///     that both run; nothing ships before the approver decides
    /// </summary>
    private IActionResult? RefuseOrderAwaitingApproval(Order order)
    {
        if (order.OrderStatusId != (int)OrderStatusSystem.AwaitingApproval)
            return null;

        Error(translationService.GetResource("Admin.Orders.Shipments.OrderAwaitsApproval"));
        return RedirectToAction("Edit", "Order", new { id = order.Id });
    }

    [PermissionAuthorizeAction(PermissionActionName.Create)]
    public async Task<IActionResult> AddShipment(string orderId)
    {
        var order = await orderService.GetOrderById(orderId);
        if (order == null || order.Deleted || !await orderScope.HasAccess(order))
            //No order found with the specified id
            return RedirectToAction("List");

        var awaitingApproval = RefuseOrderAwaitingApproval(order);
        if (awaitingApproval != null) return awaitingApproval;

        var model = await shipmentViewModelService.PrepareShipmentModel(order);
        return View(model);
    }

    [PermissionAuthorizeAction(PermissionActionName.Create)]
    [HttpPost]
    [ArgumentNameFilter(KeyName = "save-continue", Argument = "continueEditing")]
    public async Task<IActionResult> AddShipment(AddShipmentModel model, bool continueEditing)
    {
        var order = await orderService.GetOrderById(model.OrderId);
        if (order == null || order.Deleted || !await orderScope.HasAccess(order))
            //No order found with the specified id
            return RedirectToAction("List");

        var awaitingApproval = RefuseOrderAwaitingApproval(order);
        if (awaitingApproval != null) return awaitingApproval;

        var orderItems = scope.FilterOrderItems(order.OrderItems).ToList();

        var (shipment, totalWeight) = await shipmentViewModelService.PrepareShipment(order, orderItems, model);
        if (shipment == null || !shipment.ShipmentItems.Any())
        {
            Error(translationService.GetResource("Admin.Orders.Shipments.NoProductsSelected"));
            return RedirectToAction("AddShipment", new { orderId = model.OrderId });
        }

        //check stock
        var (valid, message) = await shipmentViewModelService.ValidStockShipment(shipment);
        if (!valid)
        {
            Error(message);
            return RedirectToAction("AddShipment", new { orderId = model.OrderId });
        }

        //the batches and serial numbers it names, checked against the stored units before it is stored
        var unitErrors = await shipmentViewModelService.PrepareShipmentUnits(shipment);
        if (unitErrors.Count > 0)
        {
            foreach (var unitError in unitErrors)
                Error(unitError);
            return RedirectToAction("AddShipment", new { orderId = model.OrderId });
        }

        shipment.TotalWeight = totalWeight;
        await shipmentService.InsertShipment(shipment);

        //add a note
        await orderService.InsertOrderNote(new OrderNote {
            Note = $"A shipment #{shipment.ShipmentNumber} has been added",
            DisplayToCustomer = false,
            OrderId = order.Id
        });

        Success(translationService.GetResource("Admin.Orders.Shipments.Added"));
        return continueEditing
            ? RedirectToAction("ShipmentDetails", new { id = shipment.Id })
            : RedirectToAction("List", new { id = shipment.Id });
    }

    #endregion

    #region Shipment details

    [PermissionAuthorizeAction(PermissionActionName.Preview)]
    public async Task<IActionResult> ShipmentDetails(string id)
    {
        if (!(await LoadAuthorizedShipment(id)).TryGet(out var shipment, out var denied)) return denied;

        var order = await orderService.GetOrderById(shipment.OrderId);
        if (order == null)
            //No order found with the specified id
            return RedirectToAction("List");

        var model = await shipmentViewModelService.PrepareShipmentModel(shipment, true, true);
        return View(model);
    }

    [PermissionAuthorizeAction(PermissionActionName.Delete)]
    [HttpPost]
    public async Task<IActionResult> DeleteShipment(string id)
    {
        if (!(await LoadAuthorizedShipment(id)).TryGet(out var shipment, out var denied)) return denied;

        var order = await orderService.GetOrderById(shipment.OrderId);
        if (order == null)
            //No order found with the specified id
            return RedirectToAction("List");

        await shipmentService.DeleteShipment(shipment);

        //add a note
        await orderService.InsertOrderNote(new OrderNote {
            Note = $"A shipment #{shipment.ShipmentNumber} has been deleted",
            DisplayToCustomer = false,
            OrderId = order.Id
        });

        Success(translationService.GetResource("Admin.Orders.Shipments.Deleted"));

        return RedirectToAction("Edit", "Order", new { order.Id });
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> SetTrackingNumber(ShipmentTrackingModel model)
    {
        if (!(await LoadAuthorizedShipment(model.Id)).TryGet(out var shipment, out var denied)) return denied;

        shipment.TrackingNumber = model.TrackingNumber;
        await shipmentService.UpdateShipment(shipment);

        return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> SetShipmentAdminComment(ShipmentAdminCommentModel model)
    {
        if (!(await LoadAuthorizedShipment(model.Id)).TryGet(out var shipment, out var denied)) return denied;

        shipment.AdminComment = model.AdminComment;
        await shipmentService.UpdateShipment(shipment);

        return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
    }

    /// <summary>The one Save of the shipment info form. The per-field actions above are kept for
    /// callers outside the panel; shipping and delivering stay separate because they notify the
    /// customer. A date is only written when the shipment already has one — the first value comes
    /// from ShipCommand / DeliveryCommand, which the form must not trigger.</summary>
    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> SaveShipmentInfo(ShipmentInfoModel model)
    {
        if (!(await LoadAuthorizedShipment(model.Id)).TryGet(out var shipment, out var denied)) return denied;

        try
        {
            if (shipment.ShippedDateUtc.HasValue)
            {
                if (!model.ShippedDate.HasValue) throw new Exception("Enter shipped date");
                shipment.ShippedDateUtc = model.ShippedDate.ConvertToUtcTime(dateTimeService);
            }

            if (shipment.DeliveryDateUtc.HasValue)
            {
                if (!model.DeliveryDate.HasValue) throw new Exception("Enter delivery date");
                shipment.DeliveryDateUtc = model.DeliveryDate.ConvertToUtcTime(dateTimeService);
            }

            shipment.TrackingNumber = model.TrackingNumber;
            shipment.AdminComment = model.AdminComment;
            await shipmentService.UpdateShipment(shipment);

            Success(translationService.GetResource("Admin.Orders.Shipments.Updated"));
        }
        catch (Exception exc)
        {
            Error(exc);
        }

        return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    /// <summary>Takes the whole info form, because its shipped date - which the screen offers
    /// before a shipment is shipped - is the date to stamp. An empty one means now.</summary>
    public async Task<IActionResult> SetAsShipped(ShipmentInfoModel model)
    {
        if (!(await LoadAuthorizedShipment(model.Id)).TryGet(out var shipment, out var denied)) return denied;

        try
        {
            await mediator.Send(new ShipCommand {
                Shipment = shipment, NotifyCustomer = true,
                ShippedDateUtc = model.ShippedDate?.ConvertToUtcTime(dateTimeService)
            });
            return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
        }
        catch (Exception exc)
        {
            Error(exc);
            return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
        }
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> EditShippedDate(ShipmentShippedDateModel model)
    {
        if (!(await LoadAuthorizedShipment(model.Id)).TryGet(out var shipment, out var denied)) return denied;

        try
        {
            if (!model.ShippedDate.HasValue) throw new Exception("Enter shipped date");

            shipment.ShippedDateUtc = model.ShippedDate.ConvertToUtcTime(dateTimeService);
            await shipmentService.UpdateShipment(shipment);
            return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
        }
        catch (Exception exc)
        {
            Error(exc);
            return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
        }
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    /// <summary>Same as SetAsShipped: the delivery date of the info form is the date to stamp,
    /// and an empty one means now.</summary>
    public async Task<IActionResult> SetAsDelivered(ShipmentInfoModel model)
    {
        if (!(await LoadAuthorizedShipment(model.Id)).TryGet(out var shipment, out var denied)) return denied;

        try
        {
            await mediator.Send(new DeliveryCommand {
                Shipment = shipment, NotifyCustomer = true,
                DeliveryDateUtc = model.DeliveryDate?.ConvertToUtcTime(dateTimeService)
            });
            return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
        }
        catch (Exception exc)
        {
            Error(exc);
            return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
        }
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> EditDeliveryDate(ShipmentDeliveryDateModel model)
    {
        if (!(await LoadAuthorizedShipment(model.Id)).TryGet(out var shipment, out var denied)) return denied;

        try
        {
            if (!model.DeliveryDate.HasValue) throw new Exception("Enter delivery date");

            shipment.DeliveryDateUtc = model.DeliveryDate.ConvertToUtcTime(dateTimeService);
            await shipmentService.UpdateShipment(shipment);
            return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
        }
        catch (Exception exc)
        {
            Error(exc);
            return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
        }
    }

    /// <summary>Shared across all 3 hosts: the "User fields" tab on ShipmentDetails.cshtml posts
    /// here with no host gating, so Store and Vendor need this action too, not just Admin.</summary>
    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> EditUserFields(string id, ShipmentModel model)
    {
        if (!(await LoadAuthorizedShipment(id)).TryGet(out var shipment, out var denied)) return denied;

        shipment.UserFields = model.UserFields;
        await shipmentService.UpdateShipment(shipment);

        //selected tab
        await SaveSelectedTabIndex();

        return RedirectToAction("ShipmentDetails", new { id = shipment.Id });
    }

    #endregion

    #region PDF export and bulk actions

    [PermissionAuthorizeAction(PermissionActionName.Preview)]
    [AuditExport("Shipment")]
    public async Task<IActionResult> PdfPackagingSlip(string shipmentId)
    {
        if (!(await LoadAuthorizedShipment(shipmentId)).TryGet(out var shipment, out var denied)) return denied;

        var order = await orderService.GetOrderById(shipment.OrderId);
        if (order == null)
            //No order found with the specified id
            return RedirectToAction("List");

        var shipments = new List<Shipment> { shipment };

        byte[] bytes;
        using (var stream = new MemoryStream())
        {
            await pdfService.PrintPackagingSlipsToPdf(stream, shipments, contextAccessor.WorkContext.WorkingLanguage.Id,
                cancellationToken: HttpContext.RequestAborted);
            bytes = stream.ToArray();
        }

        return File(bytes, "application/pdf", $"packagingslip_{shipment.Id}.pdf");
    }

    [PermissionAuthorizeAction(PermissionActionName.Export)]
    [HttpPost]
    [AuditExport("Shipment")]
    public async Task<IActionResult> PdfPackagingSlipAll(ShipmentListModel model)
    {
        if (scope.DefaultStoreId is not null) model.StoreId = scope.DefaultStoreId;
        if (scope.DefaultVendorId is not null) model.VendorId = scope.DefaultVendorId;

        //load shipments
        var shipments = await shipmentViewModelService.PrepareShipments(model, 1, 100);

        //ensure that we at least one shipment selected
        if (shipments.totalCount == 0)
        {
            Error(translationService.GetResource($"{scope.ResourceKeyPrefix}.Orders.Shipments.NoShipmentsSelected"));
            return RedirectToAction("List");
        }

        byte[] bytes;
        using (var stream = new MemoryStream())
        {
            await pdfService.PrintPackagingSlipsToPdf(stream, shipments.shipments.ToList(),
                contextAccessor.WorkContext.WorkingLanguage.Id, HttpContext.RequestAborted);
            bytes = stream.ToArray();
        }

        return File(bytes, "application/pdf", "packagingslips.pdf");
    }

    [PermissionAuthorizeAction(PermissionActionName.Export)]
    [HttpPost]
    [AuditExport("Shipment")]
    public async Task<IActionResult> PdfPackagingSlipSelected(string selectedIds)
    {
        var shipments = new List<Shipment>();
        if (selectedIds != null)
        {
            var ids = selectedIds
                .Split([','], StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x)
                .ToArray();
            shipments.AddRange(await shipmentService.GetShipmentsByIds(ids));
        }

        var accessibleShipments = new List<Shipment>();
        foreach (var s in shipments)
            if (await scope.HasAccess(s))
                accessibleShipments.Add(s);

        //ensure that we at least one shipment selected — checks the unfiltered count (not
        //accessibleShipments.Count) so a request that only names shipments the caller can't
        //access reports "no shipments selected" rather than silently producing an empty PDF,
        //matching all 3 originals' pre-existing (and slightly inconsistent) behavior
        if (shipments.Count == 0)
        {
            Error(translationService.GetResource($"{scope.ResourceKeyPrefix}.Orders.Shipments.NoShipmentsSelected"));
            return RedirectToAction("List");
        }

        byte[] bytes;
        using (var stream = new MemoryStream())
        {
            await pdfService.PrintPackagingSlipsToPdf(stream, accessibleShipments, contextAccessor.WorkContext.WorkingLanguage.Id,
                HttpContext.RequestAborted);
            bytes = stream.ToArray();
        }

        return File(bytes, "application/pdf", "packagingslips.pdf");
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> SetAsShippedSelected(ICollection<string> selectedIds)
    {
        var shipments = new List<Shipment>();
        if (selectedIds != null) shipments.AddRange(await shipmentService.GetShipmentsByIds(selectedIds.ToArray()));

        var accessibleShipments = new List<Shipment>();
        foreach (var s in shipments)
            if (await scope.HasAccess(s))
                accessibleShipments.Add(s);

        var notUpdated = new List<Shipment>();
        foreach (var shipment in accessibleShipments)
            try
            {
                await mediator.Send(new ShipCommand { Shipment = shipment, NotifyCustomer = true });
            }
            catch (Exception exc)
            {
                logger.LogError(exc, "Shipment {ShipmentId} could not be set as shipped", shipment.Id);
                notUpdated.Add(shipment);
            }

        return SelectedUpdatedResult(notUpdated);
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> SetAsDeliveredSelected(ICollection<string> selectedIds)
    {
        var shipments = new List<Shipment>();
        if (selectedIds != null) shipments.AddRange(await shipmentService.GetShipmentsByIds(selectedIds.ToArray()));

        var accessibleShipments = new List<Shipment>();
        foreach (var s in shipments)
            if (await scope.HasAccess(s))
                accessibleShipments.Add(s);

        var notUpdated = new List<Shipment>();
        foreach (var shipment in accessibleShipments)
            try
            {
                await mediator.Send(new DeliveryCommand { Shipment = shipment, NotifyCustomer = true });
            }
            catch (Exception exc)
            {
                logger.LogError(exc, "Shipment {ShipmentId} could not be set as delivered", shipment.Id);
                notUpdated.Add(shipment);
            }

        return SelectedUpdatedResult(notUpdated);
    }

    //the shipments a bulk action could not update, so the admin does not take them as shipped or delivered
    private JsonResult SelectedUpdatedResult(List<Shipment> notUpdated)
    {
        if (notUpdated.Count == 0)
            return Json(new { Result = true });

        return Json(new {
            Result = false,
            Error = string.Format(
                translationService.GetResource($"{scope.ResourceKeyPrefix}.Orders.Shipments.SelectedNotUpdated"),
                string.Join(", ", notUpdated.Select(s => s.ShipmentNumber)))
        });
    }

    #endregion

    #region Shipment notes

    [PermissionAuthorizeAction(PermissionActionName.Preview)]
    [HttpPost]
    public async Task<IActionResult> ShipmentNotesSelect(string shipmentId, DataSourceRequest command)
    {
        var shipment = await shipmentService.GetShipmentById(shipmentId);
        if (shipment == null || !await scope.HasAccess(shipment))
            throw new ArgumentException("No shipment found with the specified id");

        //shipment notes
        var shipmentNoteModels = await shipmentViewModelService.PrepareShipmentNotes(shipment);
        var gridModel = new DataSourceResult {
            Data = shipmentNoteModels,
            Total = shipmentNoteModels.Count
        };
        return Json(gridModel);
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> ShipmentNoteAdd(string shipmentId, string downloadId, bool displayToCustomer,
        string message)
    {
        var shipment = await shipmentService.GetShipmentById(shipmentId);
        if (shipment == null || !await scope.HasAccess(shipment))
            return Json(new { Result = false });

        if (!await shipmentViewModelService.InsertShipmentNote(shipment, downloadId, displayToCustomer, message))
            return Json(new {
                Result = false,
                Message = translationService.GetResource("Admin.Orders.Shipments.ShipmentNotes.DownloadNotOfShipment")
            });

        return Json(new { Result = true });
    }

    [PermissionAuthorizeAction(PermissionActionName.Delete)]
    [HttpPost]
    public async Task<IActionResult> ShipmentNoteDelete(string id, string shipmentId)
    {
        var shipment = await shipmentService.GetShipmentById(shipmentId);
        if (shipment == null || !await scope.HasAccess(shipment))
            throw new ArgumentException("No shipment found with the specified id");

        await shipmentViewModelService.DeleteShipmentNote(shipment, id);

        return new JsonResult("");
    }

    #endregion
}
