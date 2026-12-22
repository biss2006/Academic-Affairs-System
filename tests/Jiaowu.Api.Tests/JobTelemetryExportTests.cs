using System.Collections.Concurrent;
using System.Text;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.BackgroundJobs;
using Jiaowu.Api.Infrastructure.Observability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Jiaowu.Api.Tests;

public sealed class JobTelemetryExportTests
{
    [Fact]
    public void Export_requires_explicit_endpoint_and_enabled_observability()
    {
        var services = new ServiceCollection();
        services.AddJobTelemetryExport(new());
        services.AddJobTelemetryExport(new() { Enabled = false, JobOtlpEndpoint = "https://example.org" });
        Assert.Empty(services);
    }

    [Theory]
    [InlineData("http://example.org")]
    [InlineData("https://user@example.org")]
    [InlineData("https://example.org?key=example")]
    [InlineData("file:///tmp/collector")]
    public void Rejects_invalid_collector_addresses(string endpoint) =>
        Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddJobTelemetryExport(new() { JobOtlpEndpoint = endpoint }));

    [Fact]
    public async Task Exports_job_traces_and_metrics_over_loopback_http_protobuf()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var receiver = builder.Build();
        var payloads = new ConcurrentBag<(string Path, string? Type, string Data)>();
        receiver.MapPost("/collector/v1/{signal}", async (HttpContext context) =>
        {
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body);
            payloads.Add((context.Request.Path.Value!, context.Request.ContentType,
                Encoding.UTF8.GetString(body.ToArray())));
            context.Response.ContentType = "application/x-protobuf";
        });
        await receiver.StartAsync();
        try
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddJobTelemetryExport(new()
            {
                ServiceName = "job-export-test",
                JobOtlpEndpoint = receiver.Urls.Single() + "/collector/"
            });
            await using var provider = services.BuildServiceProvider();
            var traces = provider.GetRequiredService<TracerProvider>();
            var metrics = provider.GetRequiredService<MeterProvider>();
            using var telemetry = new BackgroundJobTelemetry();
            var envelope = new BackgroundJobEnvelope(Guid.NewGuid(), BackgroundJobKind.ExamPublish, Guid.NewGuid());
            using (var activity = telemetry.StartPublish(envelope, false))
            {
                Assert.NotNull(activity);
                BackgroundJobTelemetry.Finish(activity, "published");
                telemetry.RecordPublish(envelope.JobKind, false, "published", TimeSpan.FromMilliseconds(1));
            }
            Assert.True(traces.ForceFlush(10000));
            Assert.True(metrics.ForceFlush(10000));
            Assert.Contains(payloads, x => x.Path == "/collector/v1/traces" && x.Data.Contains("background.publish"));
            Assert.Contains(payloads, x => x.Path == "/collector/v1/metrics" && x.Data.Contains("jiaowu.background_jobs.published"));
            Assert.All(payloads, x =>
            {
                Assert.Equal("application/x-protobuf", x.Type);
                Assert.Contains("job-export-test", x.Data);
                Assert.DoesNotContain(envelope.JobId.ToString(), x.Data);
            });
        }
        finally
        {
            await receiver.StopAsync();
        }
    }
}
