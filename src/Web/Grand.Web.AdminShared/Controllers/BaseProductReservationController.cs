using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Checkout.Orders;
using Grand.Business.Core.Utilities.Catalog;
using Grand.Domain.Catalog;
using Grand.Domain.Permissions;
using Grand.Web.AdminShared.Interfaces;
using Grand.Web.AdminShared.Models.Catalog;
using Grand.Web.Common.Controllers;
using Grand.Web.Common.DataSource;
using Grand.Web.Common.Localization;
using Grand.Web.Common.Security.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Grand.Web.AdminShared.Controllers;

[PermissionAuthorize(PermissionSystemName.Products)]
[AutoValidateAntiforgeryToken]
public abstract class BaseProductReservationController(
    IProductService productService,
    IRequestTranslationService translationService,
    IProductReservationService productReservationService,
    IEnumTranslationService enumTranslationService,
    IOrderService orderService,
    IAdminDataScope<Product> scope)
    : BaseController
{
    #region Reservation

    [PermissionAuthorizeAction(PermissionActionName.Preview)]
    [HttpPost]
    public async Task<IActionResult> ListReservations(DataSourceRequest command, string productId,
        ProductModel.ReservationListModel model)
    {
        var product = await productService.GetProductById(productId);

        // CanView on this read: a product shared with other stores opens read-only on Store, so its
        // tabs must load; the mutating actions below keep the strict HasAccess. History:
        // HasAccess (strict): mirrors Store's CanAccessProduct and Vendor's CheckAccessToProduct checks;
        // Admin's original had no check at all - normalized to scope.HasAccess for all three hosts.
        if (product == null || !await scope.CanView(product))
            return ErrorForKendoGridJson(translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Permissions"));

        //a product shared with other stores is shown read-only; its bids and reservations carry
        //other stores' customers and orders, so they are listed only for a product this store owns
        if (!await scope.HasAccess(product))
            return Json(new DataSourceResult { Data = Array.Empty<object>(), Total = 0 });

        //the slots are generated in the store's time, and shown and filtered by its days
        var storeTimeZone = await productReservationService.GetTimeZone(product);
        var reservations = await productReservationService.SearchProductReservations(productId,
            model.SearchFrom?.Date.StoreTimeToUtc(storeTimeZone),
            model.SearchTo?.Date.AddDays(1).StoreTimeToUtc(storeTimeZone),
            (ReservationState?)model.SearchState,
            model.SearchResource?.Trim(),
            model.SearchParameter?.Trim(),
            command.Page - 1, command.PageSize);

        var orderIds = reservations.Select(x => x.OrderId).OfType<string>().Where(x => x != "").Distinct().ToArray();
        var orderNumbers = orderIds.Length > 0
            ? (await orderService.GetOrdersByIds(orderIds)).ToDictionary(x => x.Id, x => x.OrderNumber)
            : [];

        var now = DateTime.UtcNow;
        var reservationModel = reservations
            .Select(x => {
                var state = x.State(now);
                return new ProductModel.ReservationModel {
                    ReservationId = x.Id,
                    Date = x.Date.ToStoreTime(storeTimeZone),
                    OrderId = x.OrderId,
                    OrderNumber = x.OrderId != null && orderNumbers.TryGetValue(x.OrderId, out var number)
                        ? number
                        : null,
                    ProductId = x.ProductId,
                    Parameter = x.Parameter,
                    Resource = x.Resource,
                    Duration = x.Duration,
                    State = (int)state,
                    HeldUntil = state == ReservationState.Held ? x.HeldUntilUtc!.Value.ToStoreTime(storeTimeZone) : null,
                    BlockedNote = x.BlockedNote
                };
            }).ToList();

        var gridModel = new DataSourceResult {
            Data = reservationModel,
            Total = reservations.TotalCount
        };

        return Json(gridModel);
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> GenerateCalendar(string productId, ProductModel.GenerateCalendarModel model)
    {
        var product = await productService.GetProductById(productId);
        if (product == null)
            throw new ArgumentException("No product found with the specified id");

        // HasAccess (strict), returning the same {errors:...} JSON shape as Store's CanAccessProduct
        // check (the client's ajax success handler reads data.errors on denial). Vendor's original threw
        // ArgumentException for the combined null-or-access-denied case instead, which the client's
        // Kendo/ajax error callback only surfaces as a generic "Error" alert - returning the JSON errors
        // message here is strictly more informative and closes Admin's original gap (no check at all).
        if (!await scope.HasAccess(product))
            return Json(new { errors = translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Permissions") });

        //GenerateCalendarModelValidator: the dates are set and a week day is chosen
        if (!ModelState.IsValid)
            return Json(new {
                errors = string.Join("\n", ModelState.Values.SelectMany(x => x.Errors).Select(x => x.ErrorMessage))
            });

        //the interval is the product's, saved with it; a product saved before it was a reservation may have none
        if (product.Interval <= 0)
            return Json(new {
                errors = translationService.GetResource("Admin.Catalog.Products.Fields.Calendar.Interval.Positive")
            });

        var plan = new ReservationCalendarPlan(
            model.StartDate!.Value,
            model.EndDate!.Value,
            model.StartTime.TimeOfDay,
            model.EndTime.TimeOfDay,
            product.IntervalUnitId,
            product.Interval,
            WeekDays(model),
            model.Quantity,
            model.Resource,
            model.Parameter,
            product.Interval + " " + enumTranslationService.GetTranslationEnum(product.IntervalUnitId));

        var result = await productReservationService.GenerateCalendar(product, plan);
        if (result.LimitReached)
            return Json(new {
                errors = string.Format(
                    translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Calendar.LimitReached"),
                    ReservationCalendarPlan.MaxSlots)
            });

        return Json(new {
            success = true,
            message = string.Format(
                translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Calendar.Generated"),
                result.Created, result.Skipped)
        });
    }

    private static List<DayOfWeek> WeekDays(ProductModel.GenerateCalendarModel model)
    {
        var weekDays = new List<DayOfWeek>();
        if (model.Monday) weekDays.Add(DayOfWeek.Monday);
        if (model.Tuesday) weekDays.Add(DayOfWeek.Tuesday);
        if (model.Wednesday) weekDays.Add(DayOfWeek.Wednesday);
        if (model.Thursday) weekDays.Add(DayOfWeek.Thursday);
        if (model.Friday) weekDays.Add(DayOfWeek.Friday);
        if (model.Saturday) weekDays.Add(DayOfWeek.Saturday);
        if (model.Sunday) weekDays.Add(DayOfWeek.Sunday);
        return weekDays;
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> ClearCalendar(string productId)
    {
        var product = await productService.GetProductById(productId);
        if (product == null)
            throw new ArgumentException("No product found with the specified id");

        //the same {errors} JSON as GenerateCalendar: the view shows it
        if (!await scope.HasAccess(product))
            return Json(new { errors = translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Permissions") });

        var vacant = await productReservationService.GetProductReservationsByProductId(productId, true, null, null);
        //a slot staff blocked stays until they unblock it: clearing the calendar would lose their note unnoticed
        var toDelete = vacant.Where(x => !x.IsBlocked()).ToList();
        foreach (var record in toDelete) await productReservationService.DeleteProductReservation(record);

        var kept = vacant.Count - toDelete.Count;
        var message = DeletedMessage(toDelete.Count);
        if (kept > 0)
            message += "\n" + string.Format(
                translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Calendar.BlockedKept"),
                kept);

        return Json(new { success = true, message });
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> ClearOld(string productId)
    {
        var product = await productService.GetProductById(productId);
        if (product == null)
            throw new ArgumentException("No product found with the specified id");

        if (!await scope.HasAccess(product))
            return Json(new { errors = translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Permissions") });

        var toDelete =
            await productReservationService.GetProductReservationsByProductId(productId, true, null, DateTime.UtcNow);
        foreach (var record in toDelete) await productReservationService.DeleteProductReservation(record);

        return Json(new { success = true, message = DeletedMessage(toDelete.Count) });
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> DeleteSelectedReservations(string productId, ICollection<string>? selectedIds)
    {
        var product = await productService.GetProductById(productId);
        if (product == null)
            throw new ArgumentException("No product found with the specified id");

        if (!await scope.HasAccess(product))
            return Json(new { errors = translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Permissions") });

        //the access check covers this product only, so only its slots are deleted; a booked slot belongs to its
        //order and stays, the free ones and those in a cart go
        var ids = selectedIds?.Distinct().ToList() ?? [];
        var deleted = await productReservationService.DeleteVacantReservations(product.Id, ids);

        return Json(new {
            success = true,
            message = DeletedMessage(deleted),
            errors = deleted < ids.Count
                ? translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.ProductReservations.CantDeleteWithOrder")
                : null
        });
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> BlockSelectedReservations(string productId, ICollection<string>? selectedIds,
        string? note)
    {
        var product = await productService.GetProductById(productId);
        if (product == null)
            throw new ArgumentException("No product found with the specified id");

        if (!await scope.HasAccess(product))
            return Json(new { errors = translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Permissions") });

        note = note?.Trim();
        if (string.IsNullOrEmpty(note))
            return Json(new {
                errors = translationService.GetResource(
                    $"{scope.ResourceKeyPrefix}.Catalog.Products.Calendar.BlockedNote.Required")
            });
        if (note.Length > ProductReservationExtensions.MaxBlockedNoteLength)
            return Json(new {
                errors = string.Format(
                    translationService.GetResource(
                        $"{scope.ResourceKeyPrefix}.Catalog.Products.Calendar.BlockedNote.TooLong"),
                    ProductReservationExtensions.MaxBlockedNoteLength)
            });

        //as DeleteSelectedReservations: only this product's slots; a booked one belongs to its order and stays
        var ids = selectedIds?.Distinct().ToList() ?? [];
        var blocked = await productReservationService.BlockReservations(product.Id, ids, note);

        //the grid keeps its selection across pages, so a slot left out may be booked or deleted meanwhile
        return Json(new {
            success = true,
            message = string.Format(
                translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Calendar.Blocked"),
                blocked),
            errors = blocked < ids.Count
                ? string.Format(
                    translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Calendar.CantBlockSome"),
                    ids.Count - blocked)
                : null
        });
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> UnblockSelectedReservations(string productId, ICollection<string>? selectedIds)
    {
        var product = await productService.GetProductById(productId);
        if (product == null)
            throw new ArgumentException("No product found with the specified id");

        if (!await scope.HasAccess(product))
            return Json(new { errors = translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Permissions") });

        var ids = selectedIds?.Distinct().ToList() ?? [];
        var unblocked = await productReservationService.UnblockReservations(product.Id, ids);

        return Json(new {
            success = true,
            message = string.Format(
                translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Calendar.Unblocked"),
                unblocked)
        });
    }

    private string DeletedMessage(int count)
    {
        return string.Format(
            translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Calendar.Deleted"), count);
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    [HttpPost]
    public async Task<IActionResult> ProductReservationDelete(ProductModel.ReservationModel model)
    {
        var product = await productService.GetProductById(model.ProductId);
        if (product == null)
            throw new ArgumentException("No product found with the specified id");

        if (!await scope.HasAccess(product))
            return ErrorForKendoGridJson(translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Permissions"));

        var toDelete = await productReservationService.GetProductReservation(model.ReservationId);

        // Cross-product IDOR closed here: none of the three original hosts verified that the reservation
        // being deleted (looked up purely by model.ReservationId) actually belongs to the product just
        // access-checked (model.ProductId). Both are independent, attacker-supplied POST fields - Store
        // and Vendor's original code let a caller who owns/has-access-to *any* product pass the access
        // check with that product's id while supplying a ReservationId belonging to a different, unowned
        // product, deleting a reservation on a product they have no access to.
        if (toDelete != null && toDelete.ProductId != product.Id)
            return ErrorForKendoGridJson(translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Permissions"));

        if (toDelete != null)
        {
            if (string.IsNullOrEmpty(toDelete.OrderId))
                await productReservationService.DeleteProductReservation(toDelete);
            else
                return Json(new DataSourceResult {
                    Errors = translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.ProductReservations.CantDeleteWithOrder")
                });
        }

        return Json("");
    }

    #endregion
}
