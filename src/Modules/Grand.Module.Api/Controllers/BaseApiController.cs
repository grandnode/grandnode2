using Grand.Domain.Customers;
using Grand.Domain.Audit;
using Grand.Infrastructure;
using Grand.Infrastructure.Audit;
using Grand.Infrastructure.Validators;
using Grand.Module.Api.Attributes;
using Grand.Module.Api.Constants;
using Grand.Module.Api.Filters;
using Grand.Module.Api.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Grand.Module.Api.Controllers;

[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[AuthorizeApiAdmin]
[ServiceFilter(typeof(ModelValidationAttribute))]
[Route($"{Configurations.RestRoutePrefix}/[controller]")]
[ApiExplorerSettings(IgnoreApi = false, GroupName = "v1")]
[Produces("application/json")]
[AuditSource(AuditSource.Api)]
public abstract class BaseApiController : ControllerBase
{
    /// <summary>
    ///     Customer of the current request
    /// </summary>
    protected Customer CurrentCustomer =>
        HttpContext.RequestServices.GetRequiredService<IContextAccessor>().WorkContext.CurrentCustomer;

    /// <summary>
    ///     Applies the patch to the record; an operation it cannot apply, such as an unknown path or a value of the
    ///     wrong type, becomes a model error and the record must not be saved. The patched record is then validated
    ///     like a PUT body, because the validation filter only sees the patch document. The key stays the one of the
    ///     route, so a patch cannot move the update onto another record
    /// </summary>
    protected async Task<bool> TryApplyPatch<T>(JsonPatchDocument<T> patch, T record) where T : BaseApiEntityModel
    {
        var key = record.Id;
        patch.ApplyTo(record, error => ModelState.AddModelError(error.Operation?.path ?? "", error.ErrorMessage));
        if (record.Id != key) ModelState.AddModelError(nameof(record.Id), "The key of the record cannot be changed");
        if (!ModelState.IsValid) return false;

        await ValidationFilter.ValidateModel(HttpContext.RequestServices, record, ModelState,
            HttpContext.RequestAborted);
        return ModelState.IsValid;
    }

    public override ForbidResult Forbid()
    {
        return new ForbidResult(JwtBearerDefaults.AuthenticationScheme);
    }
}