using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Attendance.Domain;

namespace Jiaowu.Api.Modules.Attendance.Application.Queries;

internal sealed class ExamEligibilityQuery(AppDbContext db, ICurrentUserDataScope currentUserDataScope, AttendanceTaskAccess access)
{
    internal async Task<AttendanceRecordResult> Get(Guid taskId, CancellationToken ct)
    {
        var task = await AcademicDataScopeQueries.ForGradesAndAttendance(db, currentUserDataScope.Current).AsNoTracking().Where(x => x.Id == taskId)
            .Select(x => new { x.Id, x.Course!.TotalHours }).FirstOrDefaultAsync(ct);
        if (task is null) return new AttendanceRecordResult.Missing();
        if (!await access.CanManageTaskAsync(taskId, ct)) return new AttendanceRecordResult.Denied();
        var roster = await TeachingTaskRosterQuery.LoadForTasksAsync(db, [taskId], ct);
        var records = await db.AttendanceRecords.AsNoTracking()
            .Where(x => x.AttendanceSheet!.TeachingTaskId == taskId && x.AttendanceSheet.Status == AttendanceSheetStatus.Submitted)
            .Select(x => new { x.StudentId, x.Status, x.AttendanceSheet!.PeriodCount }).ToListAsync(ct);
        var totals = records.GroupBy(x => x.StudentId).ToDictionary(group => group.Key, group => new
        {
            Absent = group.Where(x => x.Status == AttendanceStatus.Absent).Sum(x => x.PeriodCount),
            Leave = group.Where(x => x.Status == AttendanceStatus.Leave).Sum(x => x.PeriodCount)
        });
        var decisions = await db.ExamEligibilityDecisions.AsNoTracking().Where(x => x.TeachingTaskId == taskId)
            .ToDictionaryAsync(x => x.StudentId, ct);
        return new AttendanceRecordResult.Records(roster.Select(student => {
            totals.TryGetValue(student.StudentId, out var total);
            var absent = total?.Absent ?? 0;
            var leave = total?.Leave ?? 0;
            decisions.TryGetValue(student.StudentId, out var decision);
            return new { student.StudentId, student.StudentNumber, student.Name, student.ClassName, AbsentPeriods = absent,
                LeavePeriods = leave, TotalHours = task.TotalHours, EligibleForReview = ExamEligibilityRules.EligibleForReview(absent, leave, task.TotalHours),
                Cancelled = (bool?)decision?.Cancelled, decision?.Comment, decision?.ReviewedAt };
        }).ToList());
    }
}
