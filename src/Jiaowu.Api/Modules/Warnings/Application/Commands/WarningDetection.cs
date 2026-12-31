using System.Globalization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Plugins;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Warnings.Application.Commands;

internal sealed record DetectionSummary(int RuleCount, int Generated, int FollowUpTasks);

internal sealed class WarningDetection(AppDbContext db)
{
    private const int BatchSize = 500;
    private const int FollowUpDays = 7;

    internal Task<DetectionSummary> DetectAsync(Guid termId, CancellationToken ct) =>
        CommandTransaction.ExecuteAsync(db, async () =>
        {
            var rules = await db.WarningRules.AsNoTracking()
                .Where(r => r.AcademicTermId == termId && r.IsEnabled)
                .OrderBy(r => r.Type).ToListAsync(ct);
            return await GenerateAsync(rules, DateTime.UtcNow, false, ct);
        }, _ => true, null, ct);

    internal async Task RunDueAsync(PluginRuntimeService plugins, DateTime nowUtc, CancellationToken ct)
    {
        var local = new DateTimeOffset(nowUtc).ToOffset(TimeSpan.FromHours(8));
        var day = local.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)local.DayOfWeek;
        var minute = nowUtc.AddTicks(-(nowUtc.Ticks % TimeSpan.TicksPerMinute));
        var due = db.WarningRules.Where(r => r.IsEnabled && r.AutoCheckEnabled &&
            r.CheckHour == local.Hour && r.CheckMinute == local.Minute &&
            (r.CheckDayOfWeek == null || r.CheckDayOfWeek == day) &&
            (r.LastCheckAt == null || r.LastCheckAt < minute));
        var ids = await due.OrderBy(r => r.Id).Select(r => r.Id).ToListAsync(ct);
        foreach (var id in ids)
        {
            await CommandTransaction.ExecuteAsync(db, async () =>
            {
                if (!await plugins.IsEnabledAsync("mingxu.student-services", ct)) return false;
                // Claim the minute inside the transaction so a failed batch leaves the rule eligible.
                var claimed = await due.Where(r => r.Id == id)
                    .ExecuteUpdateAsync(set => set.SetProperty(r => r.LastCheckAt, nowUtc), ct);
                if (claimed == 0) return false;
                var rule = await db.WarningRules.AsNoTracking().SingleAsync(r => r.Id == id, ct);
                await GenerateAsync([rule], nowUtc, true, ct);
                return true;
            }, claimed => claimed, null, ct);
        }
    }

    private async Task<DetectionSummary> GenerateAsync(
        IReadOnlyList<WarningRule> rules, DateTime nowUtc, bool scheduled, CancellationToken ct)
    {
        var generated = 0;
        var followUps = 0;
        var dueDate = DateOnly.FromDateTime(nowUtc.AddDays(FollowUpDays));
        foreach (var rule in rules)
        {
            if (!Enum.IsDefined(rule.Type)) continue;
            Guid? after = null;
            while (true)
            {
                var batch = await Candidates(rule, after)
                    .Select(s => new { s.Id, s.UserId, s.Name, s.AdministrativeClass!.CounselorUserId })
                    .ToListAsync(ct);
                if (batch.Count == 0) break;
                var values = await MeasureAsync(rule, batch.Select(s => s.Id).ToArray(), ct);
                foreach (var student in batch)
                {
                    var hasValue = values.TryGetValue(student.Id, out var value);
                    // Legacy scheduled count rules include zero counts. Manual checks require a matching row.
                    if (!hasValue && (!scheduled || rule.Type == WarningType.LowGPA)) continue;
                    if (rule.Type == WarningType.LowGPA ? value >= rule.Threshold : value < rule.Threshold) continue;
                    var detail = NotificationText.Resource(DetailKey(rule.Type), value, rule.Threshold);
                    var warning = new WarningRecord
                    {
                        AcademicTermId = rule.AcademicTermId, StudentId = student.Id, Type = rule.Type,
                        TriggerValue = Math.Round(value, 2), Detail = detail.Render(CultureInfo.InvariantCulture)
                    };
                    db.WarningRecords.Add(warning);
                    generated++;
                    if (rule.NotifyStudent && student.UserId is { } userId)
                        db.Notifications.Add(NotificationText.Create(userId,
                            NotificationText.Resource("Notifications.Templates.Warnings.Academic"),
                            detail, "/warnings", NotificationCategory.Warning));
                    if (student.CounselorUserId is not { } counselorId) continue;
                    db.AcademicRiskCases.Add(new AcademicRiskCase
                    {
                        WarningRecord = warning, StudentId = student.Id,
                        AssignedCounselorUserId = counselorId, FollowUpDueDate = dueDate
                    });
                    followUps++;
                    if (rule.NotifyCounselor)
                        db.Notifications.Add(NotificationText.Create(counselorId,
                            NotificationText.Resource("Notifications.Templates.Warnings.StudentAcademic"),
                            NotificationText.Resource("Notifications.Templates.Warnings.StudentDetail", student.Name, detail),
                            "/warnings", NotificationCategory.Warning));
                }
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
                if (batch.Count < BatchSize) break;
                after = batch[^1].Id;
            }
        }
        return new DetectionSummary(rules.Count, generated, followUps);
    }

    internal IQueryable<Student> Candidates(WarningRule rule, Guid? after)
    {
        var students = db.Students.AsNoTracking().Where(s => s.Status == StudentStatus.Active &&
            !db.WarningRecords.Any(w => w.StudentId == s.Id &&
                w.AcademicTermId == rule.AcademicTermId && w.Type == rule.Type));
        if (after.HasValue) students = students.Where(s => s.Id.CompareTo(after.Value) > 0);
        return students.OrderBy(s => s.Id).Take(BatchSize);
    }

    private async Task<Dictionary<Guid, decimal>> MeasureAsync(WarningRule rule, Guid[] ids, CancellationToken ct)
    {
        var termId = rule.AcademicTermId;
        if (rule.Type == WarningType.Absenteeism)
            return await db.AttendanceRecords.AsNoTracking().WhereIn(ids, x => x.StudentId)
                .Where(x => x.AttendanceSheet!.Status == AttendanceSheetStatus.Submitted &&
                    x.AttendanceSheet.TeachingTask!.AcademicTermId == termId &&
                    (x.Status == AttendanceStatus.Absent || x.Status == AttendanceStatus.Late))
                .GroupBy(x => x.StudentId).Select(g => new { Id = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Id, x => (decimal)x.Count, ct);

        var grades = db.GradeRecords.AsNoTracking().WhereIn(ids, x => x.StudentId)
            .Where(x => x.PublishedAt != null || x.GradeSheet!.Status == GradeSheetStatus.Published);
        if (rule.Type != WarningType.GraduationDelay)
            grades = grades.Where(x => x.GradeSheet!.TeachingTask!.AcademicTermId == termId);
        if (rule.Type == WarningType.LowGPA)
            return await grades.Where(x => x.GradePoint != null)
                .GroupBy(x => x.StudentId).Select(g => new { Id = g.Key, Gpa = g.Average(x => x.GradePoint!.Value) })
                .ToDictionaryAsync(x => x.Id, x => x.Gpa, ct);
        return await grades.Where(x => x.IsPassed == false || x.IsPassed == null && x.TotalScore < 60)
            .GroupBy(x => x.StudentId).Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => (decimal)x.Count, ct);
    }

    private static string DetailKey(WarningType type) => type switch
    {
        WarningType.FailedCredits => "Warnings.Detail.FailedCourses",
        WarningType.LowGPA => "Warnings.Detail.LowGpa",
        WarningType.Absenteeism => "Warnings.Detail.Absenteeism",
        WarningType.GraduationDelay => "Warnings.Detail.GraduationDelay",
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };
}
