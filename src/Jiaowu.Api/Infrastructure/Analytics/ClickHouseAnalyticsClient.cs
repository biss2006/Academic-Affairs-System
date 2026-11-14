using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Jiaowu.Api.Infrastructure.Analytics;

public sealed class ClickHouseAnalyticsClient(
    HttpClient httpClient,
    ClickHouseAnalyticsOptions options)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public bool IsEnabled => options.Enabled;

    public async Task EnsureSchemaAsync(CancellationToken cancellationToken)
    {
        await ExecuteAsync($"CREATE DATABASE IF NOT EXISTS {options.Database}", cancellationToken);

        await ExecuteAsync($"""
            CREATE TABLE IF NOT EXISTS {options.Database}.auditEvents
            (
                id UUID,
                occurredAt DateTime64(3, 'UTC'),
                userId Nullable(UUID),
                method LowCardinality(String),
                path String,
                statusCode UInt16,
                ipAddress Nullable(String),
                projectedAt DateTime64(3, 'UTC')
            ) ENGINE = ReplacingMergeTree(projectedAt)
            PARTITION BY toYYYYMM(occurredAt)
            ORDER BY (id)
            """, cancellationToken);

        await ExecuteAsync($"""
            CREATE TABLE IF NOT EXISTS {options.Database}.attendanceRecords
            (
                attendanceSheetId UUID,
                studentId UUID,
                attendanceDate Date,
                teachingTaskId UUID,
                academicTermId UUID,
                collegeId UUID,
                status UInt8,
                checkInAt Nullable(DateTime64(3, 'UTC')),
                checkedInMethod Nullable(UInt8),
                appealStatus UInt8,
                projectedAt DateTime64(3, 'UTC')
            ) ENGINE = ReplacingMergeTree(projectedAt)
            PARTITION BY toYYYYMM(attendanceDate)
            ORDER BY (attendanceSheetId, studentId)
            """, cancellationToken);

        await ExecuteAsync($"""
            CREATE TABLE IF NOT EXISTS {options.Database}.gradeStatistics
            (
                gradeSheetId UUID,
                teachingTaskId UUID,
                courseId UUID,
                academicTermId UUID,
                collegeId UUID,
                academicTermName LowCardinality(String),
                studentCount UInt32,
                passedCount UInt32,
                excellentCount UInt32,
                averageScore Decimal(8, 2),
                passRate Decimal(8, 4),
                excellentRate Decimal(8, 4),
                calculatedAt DateTime64(3, 'UTC'),
                projectedAt DateTime64(3, 'UTC')
            ) ENGINE = ReplacingMergeTree(projectedAt)
            PARTITION BY toYYYYMM(calculatedAt)
            ORDER BY (gradeSheetId)
            """, cancellationToken);
    }

    public async Task InsertAsync<T>(string table, IReadOnlyCollection<T> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0) return;
        var payload = JsonSerializer.Serialize(rows, JsonOptions);
        // Compare against ClickHouse itself, rather than a process-local cache. A
        // failed insert, application restart, or a rebuilt analytics database is
        // therefore retried naturally on the next projection pass.
        var (schema, columns, keys) = table switch
        {
            "auditEvents" => (
                "id UUID, occurredAt DateTime64(3, 'UTC'), userId Nullable(UUID), method String, path String, statusCode UInt16, ipAddress Nullable(String), projectedAt DateTime64(3, 'UTC')",
                "id,occurredAt,userId,method,path,statusCode,ipAddress", "id"),
            "attendanceRecords" => (
                "attendanceSheetId UUID, studentId UUID, attendanceDate Date, teachingTaskId UUID, academicTermId UUID, collegeId UUID, status UInt8, checkInAt Nullable(DateTime64(3, 'UTC')), checkedInMethod Nullable(UInt8), appealStatus UInt8, projectedAt DateTime64(3, 'UTC')",
                "attendanceSheetId,studentId,attendanceDate,teachingTaskId,academicTermId,collegeId,status,checkInAt,checkedInMethod,appealStatus", "attendanceSheetId,studentId"),
            "gradeStatistics" => (
                "gradeSheetId UUID, teachingTaskId UUID, courseId UUID, academicTermId UUID, collegeId UUID, academicTermName String, studentCount UInt32, passedCount UInt32, excellentCount UInt32, averageScore Decimal(8,2), passRate Decimal(8,4), excellentRate Decimal(8,4), calculatedAt DateTime64(3, 'UTC'), projectedAt DateTime64(3, 'UTC')",
                "gradeSheetId,teachingTaskId,courseId,academicTermId,collegeId,academicTermName,studentCount,passedCount,excellentCount,averageScore,passRate,excellentRate,calculatedAt", "gradeSheetId"),
            _ => throw new ArgumentOutOfRangeException(nameof(table))
        };
        var fields = columns.Split(',');
        var join = string.Join(" AND ", keys.Split(',').Select(key => $"incoming.{key} = existing.{key}"));
        var projectedFields = string.Join(",", fields.Select(field => $"incoming.{field}"));
        await ExecuteAsync(
            $"""
            INSERT INTO {options.Database}.{table} ({columns},projectedAt)
            SELECT {projectedFields},incoming.projectedAt
            FROM (SELECT *, cityHash64(tuple({columns})) AS fingerprint FROM input('{schema.Replace("'", "\\'")}')) AS incoming
            LEFT ANTI JOIN
            (SELECT {keys}, cityHash64(argMax(tuple({columns}), projectedAt)) AS fingerprint FROM {options.Database}.{table} GROUP BY {keys}) AS existing
            ON {join} AND incoming.fingerprint = existing.fingerprint
            FORMAT JSONEachRow
            {ToJsonLines(payload)}
            """,
            cancellationToken);
    }

    public async Task<JsonElement[]> QueryAsync(string sql, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(sql + " FORMAT JSON", cancellationToken);
        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"ClickHouse 查询失败 ({(int)response.StatusCode})：{content}");
        using var document = JsonDocument.Parse(content);
        return document.RootElement.GetProperty("data")
            .EnumerateArray().Select(x => x.Clone()).ToArray();
    }

    public Task DeleteMissingAsync(string table, IReadOnlyCollection<(Guid First, Guid Second)> keys,
        DateTime cutoff, CancellationToken cancellationToken)
    {
        if (keys.Count == 0) return Task.CompletedTask;
        var predicate = table switch
        {
            "auditEvents" => $"id IN ({string.Join(',', keys.Select(x => $"toUUID('{x.First:D}')"))})",
            "gradeStatistics" => $"gradeSheetId IN ({string.Join(',', keys.Select(x => $"toUUID('{x.First:D}')"))})",
            "attendanceRecords" => $"(attendanceSheetId, studentId) IN ({string.Join(',', keys.Select(x => $"(toUUID('{x.First:D}'),toUUID('{x.Second:D}'))"))})",
            _ => throw new ArgumentOutOfRangeException(nameof(table))
        };
        return ExecuteAsync($"ALTER TABLE {options.Database}.{table} DELETE WHERE ({predicate}) AND projectedAt < toDateTime64('{cutoff:yyyy-MM-dd HH:mm:ss.fff}', 3, 'UTC') SETTINGS mutations_sync = 1", cancellationToken);
    }

    private async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(sql, cancellationToken);
        if (response.IsSuccessStatusCode) return;
        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new HttpRequestException($"ClickHouse 写入失败 ({(int)response.StatusCode})：{content}");
    }

    private Task<HttpResponseMessage> SendAsync(string sql, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "")
        {
            Content = new StringContent(sql, Encoding.UTF8, "text/plain")
        };
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes(
            $"{options.UserName}:{options.Password}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        return httpClient.SendAsync(request, cancellationToken);
    }

    private static string ToJsonLines(string json)
    {
        using var document = JsonDocument.Parse(json);
        return string.Join('\n', document.RootElement.EnumerateArray().Select(x => x.GetRawText()));
    }
}
