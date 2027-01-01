using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace Jiaowu.Api.Infrastructure.Observability;

public sealed partial class PerformanceReportService(
    HttpClient httpClient,
    IMemoryCache cache,
    PerformanceReportingOptions options,
    ObservabilityOptions observability,
    ILogger<PerformanceReportService> logger)
{
    public async Task<PerformanceReport> GetAsync(
        string? range,
        CancellationToken cancellationToken)
    {
        var rangeSpec = PerformanceRange.TryParse(range);
        if (rangeSpec is null)
            throw new ArgumentOutOfRangeException(
                nameof(range),
                "性能报表范围仅支持 15m、1h、24h 或 7d。");

        if (!options.Enabled ||
            string.IsNullOrWhiteSpace(options.PrometheusBaseUrl))
        {
            return PerformanceReport.NotConfigured(
                rangeSpec.Key,
                options.GrafanaBaseUrl);
        }

        var cacheKey = $"performance-report:{rangeSpec.Key}";
        if (cache.TryGetValue<PerformanceReport>(cacheKey, out var cached))
            return cached!;

        PerformanceReport report;
        try
        {
            report = await LoadAsync(rangeSpec, cancellationToken);
        }
        catch (Exception exception) when (
            !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                exception,
                "Performance report source is unavailable for range {Range}.",
                rangeSpec.Key);
            report = PerformanceReport.Unavailable(
                rangeSpec.Key,
                options.GrafanaBaseUrl);
        }

        cache.Set(
            cacheKey,
            report,
            TimeSpan.FromSeconds(options.CacheSeconds));
        return report;
    }

    private async Task<PerformanceReport> LoadAsync(
        PerformanceRange range,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var from = now - range.Duration;
        var requestCountSelector = Selector(
            options.RequestDurationMetric + "_count",
            (options.ServiceLabel, "=", observability.ServiceName));
        var requestBucketSelector = Selector(
            options.RequestDurationMetric + "_bucket",
            (options.ServiceLabel, "=", observability.ServiceName));
        var errorCountSelector = Selector(
            options.RequestDurationMetric + "_count",
            (options.ServiceLabel, "=", observability.ServiceName),
            ("http_response_status_code", "=~", "5.."));
        var databaseCountSelector = Selector(
            options.DatabaseDurationMetric + "_count",
            (options.ServiceLabel, "=", observability.ServiceName));
        var databaseBucketSelector = Selector(
            options.DatabaseDurationMetric + "_bucket",
            (options.ServiceLabel, "=", observability.ServiceName));
        var slowDatabaseSelector = Selector(
            options.SlowDatabaseMetric,
            (options.ServiceLabel, "=", observability.ServiceName));
        var failedDatabaseSelector = Selector(
            options.FailedDatabaseMetric,
            (options.ServiceLabel, "=", observability.ServiceName));

        var requestCountTask = QueryScalarAsync(
            $"sum(increase({requestCountSelector}[{range.PrometheusRange}]))",
            now,
            cancellationToken);
        var serverErrorCountTask = QueryScalarAsync(
            $"sum(increase({errorCountSelector}[{range.PrometheusRange}]))",
            now,
            cancellationToken);
        var requestP95Task = QueryScalarAsync(
            "histogram_quantile(0.95, " +
            $"sum by (le) (rate({requestBucketSelector}[{range.RateWindow}]))) " +
            "* 1000",
            now,
            cancellationToken);
        var databaseP95Task = QueryScalarAsync(
            "histogram_quantile(0.95, " +
            $"sum by (le) (rate({databaseBucketSelector}[{range.RateWindow}])))",
            now,
            cancellationToken);
        var slowCountTask = QueryScalarAsync(
            $"sum(increase({slowDatabaseSelector}[{range.PrometheusRange}]))",
            now,
            cancellationToken);
        var failedCountTask = QueryScalarAsync(
            $"sum(increase({failedDatabaseSelector}[{range.PrometheusRange}]))",
            now,
            cancellationToken);
        var requestTimelineTask = QueryRangeAsync(
            $"sum(rate({requestCountSelector}[{range.RateWindow}]))",
            from,
            now,
            range.StepSeconds,
            cancellationToken);
        var latencyTimelineTask = QueryRangeAsync(
            "histogram_quantile(0.95, " +
            $"sum by (le) (rate({requestBucketSelector}[{range.RateWindow}]))) " +
            "* 1000",
            from,
            now,
            range.StepSeconds,
            cancellationToken);
        var routeLatencyTask = QueryVectorAsync(
            "histogram_quantile(0.95, " +
            $"sum by (le, http_route) (rate({requestBucketSelector}" +
            $"[{range.RateWindow}]))) * 1000",
            now,
            cancellationToken);
        var routeCountTask = QueryVectorAsync(
            $"sum by (http_route) (increase({requestCountSelector}" +
            $"[{range.PrometheusRange}]))",
            now,
            cancellationToken);
        var routeErrorTask = QueryVectorAsync(
            $"sum by (http_route) (increase({errorCountSelector}" +
            $"[{range.PrometheusRange}]))",
            now,
            cancellationToken);
        var queryLatencyTask = QueryVectorAsync(
            "histogram_quantile(0.95, " +
            $"sum by (le, db_query_name) (rate({databaseBucketSelector}" +
            $"[{range.RateWindow}])))",
            now,
            cancellationToken);
        var queryCountTask = QueryVectorAsync(
            $"sum by (db_query_name) (increase({databaseCountSelector}" +
            $"[{range.PrometheusRange}]))",
            now,
            cancellationToken);
        var querySlowTask = QueryVectorAsync(
            $"sum by (db_query_name) (increase({slowDatabaseSelector}" +
            $"[{range.PrometheusRange}]))",
            now,
            cancellationToken);

        await Task.WhenAll(
            requestCountTask,
            serverErrorCountTask,
            requestP95Task,
            databaseP95Task,
            slowCountTask,
            failedCountTask,
            requestTimelineTask,
            latencyTimelineTask,
            routeLatencyTask,
            routeCountTask,
            routeErrorTask,
            queryLatencyTask,
            queryCountTask,
            querySlowTask);

        var requestCount = await requestCountTask;
        var serverErrorCount = await serverErrorCountTask;
        double? errorRate = requestCount is > 0 && serverErrorCount.HasValue
            ? serverErrorCount.Value / requestCount.Value * 100
            : requestCount == 0
                ? 0
                : null;
        var timeline = MergeTimeline(
            await requestTimelineTask,
            await latencyTimelineTask);
        var endpoints = MergeRanking(
            await routeLatencyTask,
            await routeCountTask,
            await routeErrorTask,
            "http_route");
        var databaseQueries = MergeRanking(
            await queryLatencyTask,
            await queryCountTask,
            await querySlowTask,
            "db_query_name");

        return new PerformanceReport(
            "ready",
            range.Key,
            from,
            now,
            DateTime.UtcNow,
            "prometheus",
            EmptyToNull(options.GrafanaBaseUrl),
            null,
            new PerformanceHeadline(
                Round(requestCount),
                Round(await requestP95Task),
                Round(errorRate),
                Round(await databaseP95Task),
                Round(await slowCountTask),
                Round(await failedCountTask)),
            timeline,
            endpoints,
            databaseQueries);
    }

    private static IReadOnlyList<PerformanceTimelinePoint> MergeTimeline(
        IReadOnlyList<PerformanceSeriesPoint> requestRate,
        IReadOnlyList<PerformanceSeriesPoint> latency)
    {
        var points = new SortedDictionary<DateTime, PerformanceTimelinePoint>();
        foreach (var point in requestRate)
        {
            points[point.Timestamp] = new PerformanceTimelinePoint(
                point.Timestamp,
                Math.Round(point.Value, 3),
                null);
        }
        foreach (var point in latency)
        {
            points.TryGetValue(point.Timestamp, out var existing);
            points[point.Timestamp] = new PerformanceTimelinePoint(
                point.Timestamp,
                existing?.RequestsPerSecond,
                Math.Round(point.Value, 2));
        }
        return points.Values.ToArray();
    }

    private static IReadOnlyList<PerformanceRankingItem> MergeRanking(
        IReadOnlyList<PrometheusSample> latency,
        IReadOnlyList<PrometheusSample> count,
        IReadOnlyList<PrometheusSample> exceptional,
        string label)
    {
        var names = latency
            .Concat(count)
            .Concat(exceptional)
            .Select(item => item.Labels.GetValueOrDefault(label))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var items = names.Select(name =>
        {
            var latencyValue = FindValue(latency, label, name);
            var countValue = FindValue(count, label, name);
            var exceptionalValue = FindValue(exceptional, label, name);
            return new PerformanceRankingItem(
                name!,
                Round(latencyValue),
                Round(countValue),
                Round(exceptionalValue));
        });
        return items
            .OrderByDescending(item => item.P95Milliseconds ?? -1)
            .ThenByDescending(item => item.RequestCount ?? -1)
            .Take(10)
            .ToArray();
    }

    private static double? FindValue(
        IReadOnlyList<PrometheusSample> samples,
        string label,
        string? name) =>
        samples.FirstOrDefault(item =>
            item.Labels.GetValueOrDefault(label) == name)?.Value;

    private static double? Round(double? value) =>
        value.HasValue && double.IsFinite(value.Value)
            ? Math.Round(value.Value, 2)
            : null;

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
