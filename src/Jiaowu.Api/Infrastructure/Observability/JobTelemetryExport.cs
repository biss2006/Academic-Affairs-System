using Jiaowu.Api.Infrastructure.BackgroundJobs;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Jiaowu.Api.Infrastructure.Observability;

internal static class JobTelemetryExport
{
    internal static void AddJobTelemetryExport(this IServiceCollection services, ObservabilityOptions options)
    {
        if (!options.Enabled || string.IsNullOrWhiteSpace(options.JobOtlpEndpoint))
            return;

        if (!Uri.TryCreate(options.JobOtlpEndpoint.Trim(), UriKind.Absolute, out var endpoint) ||
            !(endpoint.Scheme == Uri.UriSchemeHttps || (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback)) ||
            endpoint.UserInfo.Length > 0 || endpoint.Query.Length > 0 || endpoint.Fragment.Length > 0)
            throw new InvalidOperationException("Observability:JobOtlpEndpoint requires an HTTPS or loopback HTTP base URI without credentials, query or fragment.");

        void Configure(OtlpExporterOptions exporter, string signal)
        {
            exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
            exporter.Endpoint = new Uri($"{endpoint.AbsoluteUri.TrimEnd('/')}/v1/{signal}");
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(options.ServiceName))
            .WithTracing(traces => traces.AddSource(BackgroundJobTelemetry.MeterName)
                .AddOtlpExporter(exporter => Configure(exporter, "traces")))
            .WithMetrics(metrics => metrics.AddMeter(BackgroundJobTelemetry.MeterName)
                .AddOtlpExporter(exporter => Configure(exporter, "metrics")));
    }
}
