using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace Jiaowu.Api.Infrastructure.Observability;

public sealed partial class PerformanceReportService
{
    private async Task<double?> QueryScalarAsync(
        string query,
        DateTime time,
        CancellationToken cancellationToken)
    {
        var vector = await QueryVectorAsync(
            query,
            time,
            cancellationToken);
        return vector.FirstOrDefault()?.Value;
    }

    private async Task<IReadOnlyList<PrometheusSample>> QueryVectorAsync(
        string query,
        DateTime time,
        CancellationToken cancellationToken)
    {
        var uri = BuildUri(
            "api/v1/query",
            ("query", query),
            ("time", ToUnixSeconds(time).ToString(
                CultureInfo.InvariantCulture)));
        using var document = await SendAsync(uri, cancellationToken);
        var data = document.RootElement.GetProperty("data");
        var result = data.GetProperty("result");
        var samples = new List<PrometheusSample>();
        foreach (var item in result.EnumerateArray())
        {
            var labels = ReadLabels(item.GetProperty("metric"));
            if (!TryReadValue(item.GetProperty("value"), out var value))
                continue;
            samples.Add(new PrometheusSample(labels, value));
        }
        return samples;
    }

    private async Task<IReadOnlyList<PerformanceSeriesPoint>> QueryRangeAsync(
        string query,
        DateTime from,
        DateTime to,
        int stepSeconds,
        CancellationToken cancellationToken)
    {
        var uri = BuildUri(
            "api/v1/query_range",
            ("query", query),
            ("start", ToUnixSeconds(from).ToString(
                CultureInfo.InvariantCulture)),
            ("end", ToUnixSeconds(to).ToString(
                CultureInfo.InvariantCulture)),
            ("step", stepSeconds.ToString(CultureInfo.InvariantCulture)));
        using var document = await SendAsync(uri, cancellationToken);
        var result = document.RootElement
            .GetProperty("data")
            .GetProperty("result");
        var first = result.EnumerateArray().FirstOrDefault();
        if (first.ValueKind == JsonValueKind.Undefined ||
            !first.TryGetProperty("values", out var values))
            return [];

        var points = new List<PerformanceSeriesPoint>();
        foreach (var value in values.EnumerateArray())
        {
            if (!TryReadValue(value, out var measurement)) continue;
            var timestamp = value[0].GetDouble();
            points.Add(new PerformanceSeriesPoint(
                DateTimeOffset.FromUnixTimeMilliseconds(
                    checked((long)(timestamp * 1000))).UtcDateTime,
                measurement));
        }
        return points;
    }

    private async Task<JsonDocument> SendAsync(
        Uri uri,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (!string.IsNullOrWhiteSpace(options.BearerToken))
        {
            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", options.BearerToken);
        }
        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(
            cancellationToken);
        var document = await JsonDocument.ParseAsync(
            stream,
            cancellationToken: cancellationToken);
        if (!document.RootElement.TryGetProperty("status", out var status) ||
            status.GetString() != "success")
        {
            document.Dispose();
            throw new InvalidOperationException(
                "Prometheus 返回了非成功查询状态。");
        }
        return document;
    }

    private Uri BuildUri(
        string relativePath,
        params (string Key, string Value)[] parameters)
    {
        var baseUri = new Uri(
            options.PrometheusBaseUrl.TrimEnd('/') + "/",
            UriKind.Absolute);
        var query = string.Join(
            "&",
            parameters.Select(parameter =>
                $"{Uri.EscapeDataString(parameter.Key)}=" +
                $"{Uri.EscapeDataString(parameter.Value)}"));
        return new Uri(baseUri, $"{relativePath}?{query}");
    }

    private static string Selector(
        string metric,
        params (string Label, string Operator, string Value)[] filters)
    {
        var matchers = string.Join(
            ",",
            filters.Select(filter =>
                $"{filter.Label}{filter.Operator}\"" +
                $"{EscapePrometheusValue(filter.Value)}\""));
        return $"{metric}{{{matchers}}}";
    }

    private static string EscapePrometheusValue(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    private static IReadOnlyDictionary<string, string> ReadLabels(
        JsonElement metric)
    {
        var result = new Dictionary<string, string>(
            StringComparer.Ordinal);
        foreach (var property in metric.EnumerateObject())
            result[property.Name] = property.Value.GetString() ?? "";
        return result;
    }

    private static bool TryReadValue(
        JsonElement value,
        out double measurement)
    {
        measurement = 0;
        if (value.ValueKind != JsonValueKind.Array ||
            value.GetArrayLength() < 2)
            return false;
        var raw = value[1].GetString();
        return double.TryParse(
                   raw,
                   NumberStyles.Float,
                   CultureInfo.InvariantCulture,
                   out measurement) &&
               double.IsFinite(measurement);
    }

    private static double ToUnixSeconds(DateTime value) =>
        new DateTimeOffset(
            DateTime.SpecifyKind(value, DateTimeKind.Utc)).ToUnixTimeMilliseconds()
        / 1000d;

    private sealed record PrometheusSample(
        IReadOnlyDictionary<string, string> Labels,
        double Value);

    private sealed record PerformanceSeriesPoint(
        DateTime Timestamp,
        double Value);
}
