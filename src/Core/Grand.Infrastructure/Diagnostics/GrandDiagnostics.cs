using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Grand.Infrastructure.Diagnostics;

/// <summary>
///     GrandNode's own spans and metrics. The ActivitySource and the Meter share one name, which the telemetry
///     pipeline subscribes to. Tags carry system identifiers only, never customer data.
/// </summary>
public static class GrandDiagnostics
{
    public const string Name = "Grandnode";

    public static readonly ActivitySource ActivitySource = new(Name);

    private static readonly Meter Meter = new(Name);

    /// <summary>
    ///     Duration of a scheduled task run; its count is the number of runs, split by outcome.
    /// </summary>
    public static readonly Histogram<double> ScheduleTaskDuration = Meter.CreateHistogram(
        "grandnode.schedule_task.duration", "s", "Duration of a scheduled task run", tags: null,
        //the default buckets are meant for milliseconds, and a task runs from milliseconds to hours
        new InstrumentAdvice<double> {
            HistogramBucketBoundaries = [0.01, 0.05, 0.1, 0.5, 1, 5, 10, 30, 60, 300, 900, 3600]
        });

    /// <summary>
    ///     Orders saved, paid or not yet.
    /// </summary>
    private static readonly Counter<long> OrdersPlaced =
        Meter.CreateCounter<long>("grandnode.orders.placed", "{order}", "Orders placed");

    /// <summary>
    ///     Payments refused or failed at checkout. A decline on a gateway's hosted page is not seen.
    /// </summary>
    private static readonly Counter<long> PaymentsFailed =
        Meter.CreateCounter<long>("grandnode.payments.failed", "{payment}", "Payments that failed at checkout");

    public static void OrderPlaced(string? storeId, string? paymentMethod)
    {
        OrdersPlaced.Add(1, StoreTag(storeId), PaymentMethodTag(paymentMethod));
    }

    public static void PaymentFailed(string? storeId, string? paymentMethod)
    {
        PaymentsFailed.Add(1, StoreTag(storeId), PaymentMethodTag(paymentMethod));
    }

    private static KeyValuePair<string, object?> StoreTag(string? storeId)
    {
        return new KeyValuePair<string, object?>("grandnode.store.id", storeId);
    }

    private static KeyValuePair<string, object?> PaymentMethodTag(string? paymentMethod)
    {
        return new KeyValuePair<string, object?>("grandnode.payment.method", paymentMethod);
    }
}
