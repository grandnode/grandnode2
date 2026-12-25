using FluentValidation;
using Grand.SharedKernel.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Grand.Infrastructure.Validators;

public class ValidationFilter : IAsyncActionFilter
{
    #region Fields

    private readonly IServiceProvider _serviceProvider;

    #endregion

    #region Ctor

    public ValidationFilter(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    #endregion

    #region Methods

    /// <summary>
    ///     Called before the action executes, after model binding is complete
    /// </summary>
    /// <param name="context">A context for action filters</param>
    /// <param name="next"></param>
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        //only in requests that carry a model: POST, PUT and PATCH
        var method = context.HttpContext.Request.Method;
        if (!HttpMethods.IsPost(method) && !HttpMethods.IsPut(method) && !HttpMethods.IsPatch(method))
        {
            await next();
            return;
        }

        foreach (var argument in context.ActionArguments.Where(x => !CommonHelper.IsSimpleType(x.Value?.GetType())))
            await ValidateModel(_serviceProvider, argument.Value!, context.ModelState,
                context.HttpContext.RequestAborted);

        var hasJsonData = context.HttpContext.Request.ContentType?.Contains("application/json") ?? false;
        if (hasJsonData && !context.ModelState.IsValid)
        {
            context.Result = new BadRequestObjectResult(context.ModelState);
            return;
        }

        await next();
    }

    /// <summary>
    ///     Runs the validators registered for the model's type and for each interface it implements, and adds their
    ///     errors to the model state
    /// </summary>
    public static async Task ValidateModel(IServiceProvider serviceProvider, object model,
        ModelStateDictionary modelState, CancellationToken cancellationToken)
    {
        var targetType = model.GetType();
        foreach (var interfaceType in new[] { targetType }.Concat(targetType.GetInterfaces()))
        {
            var genericType = typeof(IValidator<>).MakeGenericType(interfaceType);
            var validator = (IValidator?)serviceProvider.GetService(genericType);
            if (validator is null) continue;

            var result = await validator.ValidateAsync(new ValidationContext<object>(model), cancellationToken);
            foreach (var error in result.Errors)
                modelState.AddModelError(error.PropertyName, error.ErrorMessage);
        }
    }

    #endregion
}