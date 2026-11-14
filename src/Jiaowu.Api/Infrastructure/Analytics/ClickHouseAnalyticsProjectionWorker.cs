using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Analytics;

/// <summary>
/// Projects MySQL facts to ClickHouse. The projection is deliberately
/// best-effort: business writes never depend on an analytics database.
/// Each batch is compared with the latest stored values before insertion.
/// </summary>
public sealed class ClickHouseAnalyticsProjectionWorker(
    IServiceScopeFactory scopeFactory,
    ClickHouseAnalyticsClient client,
    ClickHouseAnalyticsOptions options,
    ILogger<ClickHouseAnalyticsProjectionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) return;
        try
        {
            if (options.CreateSchemaOnStartup)
                await client.EnsureSchemaAsync(stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "ClickHouse 分析表初始化失败，将在下一轮重试。");
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.SyncIntervalSeconds));
        do
        {
            try
            {
                await ProjectAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "ClickHouse 分析投影失败，将在下一轮重试。");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ProjectAsync(CancellationToken cancellationToken)
    {
        var projectedAt = DateTime.UtcNow;
        var from = projectedAt.AddDays(-options.SourceLookbackDays);
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var auditCount = await ProjectAuditsAsync(db, from, projectedAt, cancellationToken);
        var attendanceCount = await ProjectAttendanceAsync(db, from.Date, projectedAt, cancellationToken);
        var gradeCount = await ProjectGradesAsync(db, projectedAt, cancellationToken);
        foreach (var table in new[] { "auditEvents", "attendanceRecords", "gradeStatistics" })
            await ReconcileDeletesAsync(db, table, projectedAt, cancellationToken);
        logger.LogInformation(
            "ClickHouse 分析投影完成：审计 {AuditCount}，考勤 {AttendanceCount}，成绩 {GradeCount}。",
            auditCount, attendanceCount, gradeCount);
    }

    private async Task ReconcileDeletesAsync(AppDbContext db, string table, DateTime cutoff, CancellationToken token)
    {
        var firstColumn = table switch { "auditEvents" => "id", "attendanceRecords" => "attendanceSheetId", "gradeStatistics" => "gradeSheetId", _ => throw new ArgumentOutOfRangeException(nameof(table)) };
        var pair = table == "attendanceRecords";
        var columns = pair ? $"{firstColumn},studentId" : firstColumn;
        (Guid First, Guid Second)? cursor = null;
        while (true)
        {
            var where = cursor is null ? "" : pair
                ? $"WHERE ({firstColumn},studentId) > (toUUID('{cursor.Value.First:D}'),toUUID('{cursor.Value.Second:D}'))"
                : $"WHERE {firstColumn} > toUUID('{cursor.Value.First:D}')";
            var second = pair ? ", toString(studentId) AS second" : "";
            var rows = await client.QueryAsync($"SELECT toString({firstColumn}) AS first{second} FROM {options.Database}.{table} {where} GROUP BY {columns} ORDER BY {columns} LIMIT {options.BatchSize}", token);
            if (rows.Length == 0) return;
            var keys = rows.Select(row => (First: Guid.Parse(row.GetProperty("first").GetString()!), Second: pair ? Guid.Parse(row.GetProperty("second").GetString()!) : Guid.Empty)).ToArray();
            var ids = keys.Select(x => x.First).Distinct().ToArray();
            HashSet<(Guid First, Guid Second)> existing;
            if (pair)
            {
                var students = keys.Select(x => x.Second).Distinct().ToArray();
                var found = await db.AttendanceRecords.AsNoTracking().Where(x => ids.Contains(x.AttendanceSheetId) && students.Contains(x.StudentId)).Select(x => new { x.AttendanceSheetId, x.StudentId }).ToListAsync(token);
                existing = found.Select(x => (x.AttendanceSheetId, x.StudentId)).ToHashSet();
            }
            else if (table == "auditEvents")
            {
                var found = await db.AuditLogs.AsNoTracking().Where(x => ids.Contains(x.Id)).Select(x => x.Id).ToListAsync(token);
                existing = found.Select(x => (x, Guid.Empty)).ToHashSet();
            }
            else
            {
                var found = await db.TeachingTaskGradeStatistics.AsNoTracking().Where(x => ids.Contains(x.GradeSheetId)).Select(x => x.GradeSheetId).ToListAsync(token);
                existing = found.Select(x => (x, Guid.Empty)).ToHashSet();
            }
            await client.DeleteMissingAsync(table, keys.Where(key => !existing.Contains(key)).ToArray(), cutoff, token);
            cursor = keys[^1];
        }
    }

    private async Task<int> ProjectAuditsAsync(AppDbContext db, DateTime from, DateTime projectedAt, CancellationToken cancellationToken)
    {
        var cursorAt = from;
        var cursorId = Guid.Empty;
        var count = 0;
        while (true)
        {
            var rows = await db.AuditLogs.AsNoTracking()
                .Where(x => x.CreatedAt > cursorAt || x.CreatedAt == cursorAt && x.Id.CompareTo(cursorId) > 0)
                .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Take(options.BatchSize)
                .Select(x => new { x.Id, OccurredAt = x.CreatedAt, x.UserId, x.Method, x.Path, x.StatusCode, x.IpAddress, ProjectedAt = projectedAt })
                .ToListAsync(cancellationToken);
            if (rows.Count == 0) return count;
            await client.InsertAsync("auditEvents", rows, cancellationToken);
            count += rows.Count;
            cursorAt = rows[^1].OccurredAt;
            cursorId = rows[^1].Id;
        }
    }

    private async Task<int> ProjectAttendanceAsync(AppDbContext db, DateTime from, DateTime projectedAt, CancellationToken cancellationToken)
    {
        var cursorDate = from;
        var cursorSheetId = Guid.Empty;
        var cursorStudentId = Guid.Empty;
        var count = 0;
        while (true)
        {
            var rows = await db.AttendanceRecords.AsNoTracking()
                .Where(x => x.AttendanceSheet!.AttendanceDate > cursorDate ||
                    x.AttendanceSheet.AttendanceDate == cursorDate &&
                    (x.AttendanceSheetId.CompareTo(cursorSheetId) > 0 ||
                     x.AttendanceSheetId == cursorSheetId && x.StudentId.CompareTo(cursorStudentId) > 0))
                .OrderBy(x => x.AttendanceSheet!.AttendanceDate).ThenBy(x => x.AttendanceSheetId).ThenBy(x => x.StudentId).Take(options.BatchSize)
                .Select(x => new { x.AttendanceSheetId, x.StudentId, AttendanceDate = x.AttendanceSheet!.AttendanceDate, TeachingTaskId = x.AttendanceSheet.TeachingTaskId, AcademicTermId = x.AttendanceSheet.TeachingTask!.AcademicTermId, CollegeId = x.AttendanceSheet.TeachingTask.Course!.CollegeId, x.Status, x.CheckInAt, x.CheckedInMethod, x.AppealStatus, ProjectedAt = projectedAt })
                .ToListAsync(cancellationToken);
            if (rows.Count == 0) return count;
            var analyticsRows = rows.Select(x => new AttendanceAnalyticsRow(
                x.AttendanceSheetId, x.StudentId, DateOnly.FromDateTime(x.AttendanceDate),
                x.TeachingTaskId, x.AcademicTermId, x.CollegeId, x.Status, x.CheckInAt,
                x.CheckedInMethod, x.AppealStatus, x.ProjectedAt)).ToList();
            await client.InsertAsync("attendanceRecords", analyticsRows, cancellationToken);
            count += rows.Count;
            cursorDate = rows[^1].AttendanceDate;
            cursorSheetId = rows[^1].AttendanceSheetId;
            cursorStudentId = rows[^1].StudentId;
        }
    }

    private sealed record AttendanceAnalyticsRow(
        Guid AttendanceSheetId,
        Guid StudentId,
        DateOnly AttendanceDate,
        Guid TeachingTaskId,
        Guid AcademicTermId,
        Guid CollegeId,
        AttendanceStatus Status,
        DateTime? CheckInAt,
        AttendanceCheckInMethod? CheckedInMethod,
        AttendanceAppealStatus AppealStatus,
        DateTime ProjectedAt);

    private async Task<int> ProjectGradesAsync(AppDbContext db, DateTime projectedAt, CancellationToken cancellationToken)
    {
        var cursorAt = DateTime.MinValue;
        var cursorSheetId = Guid.Empty;
        var count = 0;
        while (true)
        {
            var rows = await db.TeachingTaskGradeStatistics.AsNoTracking()
                .Where(x => x.CalculatedAt > cursorAt || x.CalculatedAt == cursorAt && x.GradeSheetId.CompareTo(cursorSheetId) > 0)
                .OrderBy(x => x.CalculatedAt).ThenBy(x => x.GradeSheetId).Take(options.BatchSize)
                .Select(x => new { x.GradeSheetId, x.TeachingTaskId, x.CourseId, x.AcademicTermId, CollegeId = x.TeachingTask!.Course!.CollegeId, AcademicTermName = x.TeachingTask.AcademicTerm!.Name, x.StudentCount, x.PassedCount, x.ExcellentCount, x.AverageScore, x.PassRate, x.ExcellentRate, x.CalculatedAt, ProjectedAt = projectedAt })
                .ToListAsync(cancellationToken);
            if (rows.Count == 0) return count;
            await client.InsertAsync("gradeStatistics", rows, cancellationToken);
            count += rows.Count;
            cursorAt = rows[^1].CalculatedAt;
            cursorSheetId = rows[^1].GradeSheetId;
        }
    }
}
