using Grand.Infrastructure;
using Microsoft.AspNetCore.Http;
using System.Diagnostics;

namespace Grand.Web.Common.Middleware;

public class ContextLoggingMiddleware
{
    private const string CustomerPropertyName = "Customer";
    private const string StorePropertyName = "Store";
    private const string CurrencyPropertyName = "Currency";
    private const string LanguagePropertyName = "Language";
    private readonly RequestDelegate _next;

    public ContextLoggingMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IContextAccessor contextAccessor)
    {
        var workContext = contextAccessor.CurrentWorkContext;
        var storeContext = contextAccessor.CurrentStoreContext;
        Activity? activity = Activity.Current;
        if (activity != null)
        {
            //the id, never the e-mail: tags leave the shop with the telemetry, to an exporter like OTLP or Azure Monitor
            activity.AddTag(CustomerPropertyName, workContext?.CurrentCustomer?.Id);
            activity.AddTag(StorePropertyName, storeContext?.CurrentStore?.Name);
            activity.AddTag(CurrencyPropertyName, workContext?.WorkingCurrency?.Name);
            activity.AddTag(LanguagePropertyName, workContext?.WorkingLanguage?.Name);
        }
        await _next(context);
    }
}