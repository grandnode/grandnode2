using Grand.Business.Core.Extensions;
using Grand.Business.Core.Interfaces.Catalog.Products;
using Grand.Business.Core.Interfaces.Common.Directory;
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
    IAdminDataScope<Product> scope,
    IDateTimeService dateTimeService)
    : BaseController
{
    #region Reservation

    [PermissionAuthorizeAction(PermissionActionName.Preview)]
    [HttpPost]
    public async Task<IActionResult> ListReservations(DataSourceRequest command, string productId)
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

        var reservations =
            await productReservationService.GetProductReservationsByProductId(productId, null, null, null,
                command.Page - 1, command.PageSize);
        //the slots are generated in the store's time, and shown in it
        var storeTimeZone = dateTimeService.CurrentTimeZone;
        var reservationModel = reservations
            .Select(x => new ProductModel.ReservationModel {
                ReservationId = x.Id,
                Date = x.Date.ToStoreTime(storeTimeZone),
                OrderId = x.OrderId,
                ProductId = x.ProductId,
                Parameter = x.Parameter,
                Resource = x.Resource,
                Duration = x.Duration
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

        //GenerateCalendarModelValidator: the dates are set, the unit is known and the interval is positive
        if (!ModelState.IsValid)
            return Json(new {
                errors = string.Join("\n", ModelState.Values.SelectMany(x => x.Errors).Select(x => x.ErrorMessage))
            });

        var intervalUnit = (IntervalUnit)model.IntervalUnit;
        var plan = new ReservationCalendarPlan(
            model.StartDate!.Value,
            model.EndDate!.Value,
            model.StartTime.TimeOfDay,
            model.EndTime.TimeOfDay,
            intervalUnit,
            model.Interval,
            WeekDays(model),
            model.Quantity,
            model.Resource,
            model.Parameter,
            model.Interval + " " + enumTranslationService.GetTranslationEnum(intervalUnit));

        var result = await productReservationService.GenerateCalendar(product, plan);
        if (result.IntervalUnitChanged)
            return Json(new {
                errors = translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Calendar.CannotChangeInterval")
            });
        if (result.LimitReached)
            return Json(new {
                errors = string.Format(
                    translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Calendar.LimitReached"),
                    ReservationCalendarPlan.MaxSlots)
            });

        //update fields on product
        await productService.UpdateProductField(product, x => x.Interval, model.Interval);
        await productService.UpdateProductField(product, x => x.IntervalUnitId, intervalUnit);
        await productService.UpdateProductField(product, x => x.IncBothDate, model.IncBothDate);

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
    public async Task<IActionResult> ClearCalendar(string productId)
    {
        var product = await productService.GetProductById(productId);
        if (product == null)
            throw new ArgumentException("No product found with the specified id");

        // Throw, not Json({errors}): unlike GenerateCalendar, this view's success callback never reads
        // the response body at all (see CreateOrUpdate.Calendar.cshtml on all three hosts - identical,
        // no else branch) - a 200 here would silently refresh the grid as if the clear had succeeded. A
        // thrown exception at least surfaces a generic error via the ajax error callback. The view not
        // reading a denial message is a pre-existing gap, out of scope for this migration.
        if (!await scope.HasAccess(product))
            throw new ArgumentException(translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Permissions"));

        var toDelete = await productReservationService.GetProductReservationsByProductId(productId, true, null, null);
        foreach (var record in toDelete) await productReservationService.DeleteProductReservation(record);

        return Json("");
    }

    [PermissionAuthorizeAction(PermissionActionName.Edit)]
    public async Task<IActionResult> ClearOld(string productId)
    {
        var product = await productService.GetProductById(productId);
        if (product == null)
            throw new ArgumentException("No product found with the specified id");

        // Throw, not Json({errors}): see the comment on ClearCalendar above - this view's success
        // callback doesn't read the response body either.
        if (!await scope.HasAccess(product))
            throw new ArgumentException(translationService.GetResource($"{scope.ResourceKeyPrefix}.Catalog.Products.Permissions"));

        var toDelete =
            await productReservationService.GetProductReservationsByProductId(productId, true, null, DateTime.UtcNow);
        foreach (var record in toDelete) await productReservationService.DeleteProductReservation(record);

        return Json("");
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
