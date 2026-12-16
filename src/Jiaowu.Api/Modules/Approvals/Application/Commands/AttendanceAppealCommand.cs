using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed class AttendanceAppealCommand(AppDbContext db, CurrentUserScope current)
{
    public Task<ApprovalCommandResult> ReviewAsync(
        Guid sheetId, Guid studentId, bool approve, string? comment, CancellationToken ct) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            var target = await db.AttendanceRecords
                .Where(x => x.AttendanceSheetId == sheetId && x.StudentId == studentId)
                .Select(x => new
                {
                    Record = x,
                    TaskStatus = x.AttendanceSheet!.TeachingTask!.Status,
                    Assigned = x.AttendanceSheet.TeachingTask.Teachers.Any(t => t.Teacher!.UserId == current.UserId),
                    StudentUserId = x.Student!.UserId
                }).FirstOrDefaultAsync(ct);
            if (target is null) return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
            if (!AttendanceSheetAccess.CanManage(current, target.TaskStatus, target.Assigned))
                return new ApprovalCommandResult(ApprovalCommandStatus.Forbidden);
            if (target.Record.AppealStatus != AttendanceAppealStatus.Pending)
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("Attendance.Appeal.NotPending"));

            var writer = new ApprovalReviewWriter(db, current.UserId);
            writer.Record(target.Record, approve, comment);
            if (target.StudentUserId is Guid userId)
            {
                var result = approve
                    ? NotificationText.Resource("Notifications.Templates.Attendance.OutcomeApproved")
                    : NotificationText.Resource("Notifications.Templates.Attendance.OutcomeRejected");
                var detail = string.IsNullOrWhiteSpace(target.Record.AppealReviewComment)
                    ? NotificationText.Resource("Notifications.Templates.Attendance.AppealOutcomeDetail", result)
                    : NotificationText.Resource("Notifications.Templates.Attendance.AppealOutcomeDetailWithComment", result, target.Record.AppealReviewComment);
                writer.Notify(userId, NotificationText.Resource("Notifications.Templates.Attendance.AppealOutcome", result),
                    detail, null, NotificationCategory.Attendance);
            }
            return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
        }, ct);
}
