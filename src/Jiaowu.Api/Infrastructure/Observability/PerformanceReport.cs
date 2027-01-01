using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace Jiaowu.Api.Infrastructure.Observability;

public sealed record PerformanceHeadline(
    double? RequestCount,
    double? RequestP95Milliseconds,
    double? ServerErrorRatePercent,
    double? DatabaseP95Milliseconds,
    double? SlowDatabaseCommandCount,
    double? FailedDatabaseCommandCount);

public sealed record PerformanceTimelinePoint(
    DateTime Timestamp,
    double? RequestsPerSecond,
    double? RequestP95Milliseconds);

public sealed record PerformanceRankingItem(
    string Name,
    double? P95Milliseconds,
    double? RequestCount,
    double? ExceptionalCount);

public sealed record PerformanceReport(
    string Status,
    string Range,
    DateTime? From,
    DateTime? To,
    DateTime GeneratedAt,
    string DataSource,
    string? DashboardUrl,
    string? Detail,
    PerformanceHeadline? Headline,
    IReadOnlyList<PerformanceTimelinePoint> Timeline,
    IReadOnlyList<PerformanceRankingItem> Endpoints,
    IReadOnlyList<PerformanceRankingItem> DatabaseQueries)
{
    public static PerformanceReport NotConfigured(
        string range,
        string? dashboardUrl) =>
        Empty(
            "not_configured",
            range,
            dashboardUrl,
            "尚未配置 Prometheus 数据源。请先部署指标存储并设置 " +
            "PerformanceReporting__PrometheusBaseUrl。");

    public static PerformanceReport Unavailable(
        string range,
        string? dashboardUrl) =>
        Empty(
            "unavailable",
            range,
            dashboardUrl,
            "性能数据源暂时不可用。系统业务不受影响，请检查 Prometheus 与网络配置。");

    private static PerformanceReport Empty(
        string status,
        string range,
        string? dashboardUrl,
        string detail) =>
        new(
            status,
            range,
            null,
            null,
            DateTime.UtcNow,
            "prometheus",
            string.IsNullOrWhiteSpace(dashboardUrl) ? null : dashboardUrl,
            detail,
            null,
            [],
            [],
            []);
}

internal sealed record PerformanceRange(
    string Key,
    TimeSpan Duration,
    string PrometheusRange,
    string RateWindow,
    int StepSeconds)
{
    public static PerformanceRange? TryParse(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "15m" => new("15m", TimeSpan.FromMinutes(15), "15m", "1m", 30),
            "1h" => new("1h", TimeSpan.FromHours(1), "1h", "5m", 60),
            "24h" => new("24h", TimeSpan.FromHours(24), "24h", "15m", 900),
            "7d" => new("7d", TimeSpan.FromDays(7), "7d", "1h", 3600),
            _ => null
        };
}
