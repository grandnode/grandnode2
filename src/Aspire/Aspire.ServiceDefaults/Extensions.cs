using System.Diagnostics;
using Aspire.ServiceDefaults.Telemetry;
using Azure.Monitor.OpenTelemetry.Exporter;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

// Adds common .NET Aspire services: service discovery, resilience, health checks, and OpenTelemetry.
// This project should be referenced by each service project in your solution.
// To learn more about using this project, see https://aka.ms/dotnet/aspire/service-defaults
public static class Extensions
{
    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureOpenTelemetry();

        builder.Services.AddServiceDiscovery();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            // Turn on resilience by default
            //a POST or PATCH is not retried: when the response is lost the server may have done the work already - a
            //rotated OIDC refresh token is spent, an email is sent - so a retry fails or repeats it;
            //PUT and DELETE are idempotent and keep their retries
            http.AddStandardResilienceHandler(options => options.Retry.DisableFor(HttpMethod.Post, HttpMethod.Patch));

            // Turn on service discovery by default
            http.AddServiceDiscovery();
        });

        // Uncomment the following to restrict the allowed schemes for service discovery.
        // builder.Services.Configure<ServiceDiscoveryOptions>(options =>
        // {
        //     options.AllowedSchemes = ["https"];
        // });

        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        var settings = TelemetrySettings.Resolve(builder.Configuration, builder.Environment);
        if (!settings.Enabled)
            return builder;

        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(settings.ServiceName, serviceNamespace: "grandnode", serviceVersion: settings.ServiceVersion,
                    autoGenerateServiceInstanceId: false, serviceInstanceId: Environment.MachineName)
                .AddAttributes([new("deployment.environment.name", builder.Environment.EnvironmentName)])
                //added last so OTEL_SERVICE_NAME and OTEL_RESOURCE_ATTRIBUTES win over the values above
                .AddEnvironmentVariableDetector())
            .WithLogging(logging =>
            {
                if (settings.AzureMonitorConnectionString is not null)
                    logging.AddAzureMonitorLogExporter(o => o.ConnectionString = settings.AzureMonitorConnectionString);
                if (settings.Console)
                    logging.AddConsoleExporter();
            }, options =>
            {
                options.IncludeFormattedMessage = true;
                options.IncludeScopes = true;
            })
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter(TelemetrySettings.GrandNodeSourceName);

                if (settings.AzureMonitorConnectionString is not null)
                    metrics.AddAzureMonitorMetricExporter(o => o.ConnectionString = settings.AzureMonitorConnectionString);
                if (settings.Console)
                    metrics.AddConsoleExporter();
            })
            .WithTracing(tracing =>
            {
                tracing.AddSource(builder.Environment.ApplicationName, TelemetrySettings.GrandNodeSourceName)
                    .AddAspNetCoreInstrumentation(options =>
                    {
                        options.Filter = context =>
                            TelemetryPathFilter.ShouldTrace(context.Request.Path, settings.ExcludePaths, settings.ExcludeExtensions);
                        options.RecordException = true;
                    })
                    .AddHttpClientInstrumentation(options =>
                    {
                        //an Azure SDK call already has its own HTTP span (Azure.Core.Http) around the HttpClient one
                        options.FilterHttpRequestMessage = _ =>
                            Activity.Current?.Parent?.Source.Name != TelemetrySettings.AzureSdkHttpActivitySourceName;
                    });

                //the driver traces every client unless Telemetry:Instrumentation:MongoDb:Enabled turns it off where the
                //client is built; with no listener on its source it creates no activities - two per database call, so
                //with nothing to export them to the source is left alone
                if (settings.HasAnySink)
                    tracing.AddSource(TelemetrySettings.MongoDbActivitySourceName);

                if (settings.AzureSdkTracing && settings.HasAnySink)
                {
                    //Azure.Core reads the switch once per process, when its first client is used - nothing in the
                    //hosts uses one before AddServiceDefaults
                    AppContext.SetSwitch(TelemetrySettings.AzureSdkActivitySourceSwitch, true);
                    tracing.AddSource(TelemetrySettings.AzureSdkActivitySourceName);
                }

                if (settings.AzureMonitorConnectionString is not null)
                    tracing.AddAzureMonitorTraceExporter(o => o.ConnectionString = settings.AzureMonitorConnectionString);
                if (settings.Console)
                    tracing.AddConsoleExporter();

                //after the exporters: the Azure Monitor trace exporter sets its own sampler and the last one wins
                var sampler = settings.CreateSampler();
                if (sampler is not null)
                    tracing.SetSampler(sampler);
            });

        if (settings.OtlpEndpoint is not null)
        {
            builder.Configuration.AddOtlpSettings(settings);

            //the exporter reads the OTEL_EXPORTER_OTLP_* keys itself
            telemetry.UseOtlpExporter();
        }

        return builder;
    }

    /// <summary>
    ///     Exposes Telemetry:Otlp under the standard OTEL_EXPORTER_OTLP_* keys, skipping any key an environment
    ///     variable already sets, so the variables keep winning.
    /// </summary>
    private static void AddOtlpSettings(this IConfigurationManager configuration, TelemetrySettings settings)
    {
        var values = new Dictionary<string, string?> {
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = settings.OtlpEndpoint,
            ["OTEL_EXPORTER_OTLP_PROTOCOL"] = settings.OtlpProtocol == OtlpExportProtocol.HttpProtobuf ? "http/protobuf" : "grpc",
            ["OTEL_EXPORTER_OTLP_HEADERS"] = settings.OtlpHeaders
        };

        configuration.AddInMemoryCollection(values
            .Where(pair => pair.Value is not null && string.IsNullOrWhiteSpace(configuration[pair.Key])));
    }
}
