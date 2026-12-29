using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Attendance.Domain;
using static Jiaowu.Api.Modules.Attendance.Application.Commands.SheetCommandResult;
using Jiaowu.Api.Modules.Grades.Contracts;

namespace Jiaowu.Api.Modules.Attendance.Application.Commands;

internal sealed class ExamEligibilityCommand(AppDbContext db, ICurrentUserDataScope currentUserDataScope, AttendanceTaskAccess access,
    IEligibilityGradeChange grades)
{
    internal async Task<SheetCommandResult> Review(Guid taskId, Guid studentId,
        bool cancelled, string? comment, CancellationToken ct)
    {
        var task = await AcademicDataScopeQueries.ForGradesAndAttendance(db, currentUserDataScope.Current).AsNoTracking().Where(x => x.Id == taskId)
            .Select(x => new { x.Id, x.Course!.TotalHours }).FirstOrDefaultAsync(ct);
        if (task is null) return new Missing();
        if (!await access.CanManageTaskAsync(taskId, ct)) return new Denied();
        if (!await TeachingTaskRosterQuery.ForTask(db, taskId).AnyAsync(x => x.Id == studentId, ct)) return new Missing();
        var records = await db.AttendanceRecords.AsNoTracking().Where(x => x.StudentId == studentId &&
            x.AttendanceSheet!.TeachingTaskId == taskId && x.AttendanceSheet.Status == AttendanceSheetStatus.Submitted)
            .Select(x => new { x.Status, x.AttendanceSheet!.PeriodCount }).ToListAsync(ct);
        var absent = records.Where(x => x.Status == AttendanceStatus.Absent).Sum(x => x.PeriodCount);
        var leave = records.Where(x => x.Status == AttendanceStatus.Leave).Sum(x => x.PeriodCount);
        if (cancelled && !(ExamEligibilityRules.EligibleForReview(absent, leave, task.TotalHours)))
            return new Conflict("Attendance.Messages.DisqualificationCriteriaNotMet");
        if (cancelled && await db.MakeupExamEnrollments.AnyAsync(x => x.StudentId == studentId && x.MakeupExamSession!.TeachingTaskId == taskId && x.MakeupExamSession.MakeupExamPlan!.Status != MakeupExamPlanStatus.Archived, ct))
            return new Conflict("Attendance.Messages.MakeupExamAlreadyScheduled");
        var existing = await db.ExamEligibilityDecisions.FindAsync([taskId, studentId], ct);
        var decision = existing ?? new ExamEligibilityDecision { TeachingTaskId = taskId, StudentId = studentId };
        var error = await grades.ApplyAsync(decision, cancelled, ct);
        if (error is not null) return new Conflict(error);
        if (existing is null) db.ExamEligibilityDecisions.Add(decision);
        decision.Cancelled = cancelled;
        decision.Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        decision.ReviewedByUserId = currentUserDataScope.Current.UserId;
        decision.ReviewedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return new Saved();
    }
}
