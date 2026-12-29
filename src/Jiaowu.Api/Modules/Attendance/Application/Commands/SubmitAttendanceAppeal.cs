using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Notifications;
using static Jiaowu.Api.Modules.Attendance.Application.Commands.SheetCommandResult;

namespace Jiaowu.Api.Modules.Attendance.Application.Commands;

internal sealed class SubmitAttendanceAppeal(AppDbContext db, AttendanceTaskAccess access)
{
    internal async Task<SheetCommandResult> Submit(Guid sheetId, string reason, CancellationToken cancellationToken)
    {
        var studentId = await access.GetCurrentStudentIdAsync(cancellationToken);
        if (!studentId.HasValue)
            return new Conflict("Attendance.StudentProfile.NotLinked");

        var record = await db.AttendanceRecords
            .Include(r => r.AttendanceSheet)
            .ThenInclude(s => s!.TeachingTask)
            .ThenInclude(t => t!.Course)
            .FirstOrDefaultAsync(r =>
                r.AttendanceSheetId == sheetId &&
                r.StudentId == studentId.Value,
                cancellationToken);
        if (record is null) return new Missing();
        if (record.AttendanceSheet!.TeachingTask!.Status != TeachingTaskStatus.Published)
            return new Conflict("Attendance.Appeal.TaskArchived");
        if (record.AppealStatus == AttendanceAppealStatus.Pending)
            return new Conflict("Attendance.Appeal.AlreadyPending");
        if (record.AppealStatus == AttendanceAppealStatus.Approved)
            return new Conflict("Attendance.Appeal.AlreadyApproved");

        record.AppealStatus = AttendanceAppealStatus.Pending;
        record.AppealReason = reason.Trim();
        record.AppealSubmittedAt = DateTime.UtcNow;
        record.AppealReviewComment = null;
        record.AppealReviewedAt = null;
        record.AppealReviewedByUserId = null;
        await db.SaveChangesAsync(cancellationToken);

        // Notify the course teacher
        var teacherUserIds = await db.TeachingTaskTeachers
            .Where(x => x.TeachingTaskId == record.AttendanceSheet!.TeachingTaskId)
            .Select(x => x.Teacher!.UserId)
            .Where(id => id != null)
            .Select(id => id!.Value)
            .ToListAsync(cancellationToken);
        if (teacherUserIds.Count > 0)
        {
            var studentName = await db.Students
                .Where(s => s.Id == studentId.Value)
                .Select(s => s.Name)
                .FirstOrDefaultAsync(cancellationToken);
            var courseName = record.AttendanceSheet!.TeachingTask?.Course?.Name ?? "";
            await NotificationService.SendToUserIdsAsync(db, teacherUserIds,
                NotificationText.Resource("Notifications.Templates.Attendance.AppealPending"),
                NotificationText.Resource("Notifications.Templates.Attendance.AppealPendingDetail", studentName, courseName),
                $"/approvals?tab=pending&type=AttendanceAppeal&id={record.StudentId}&secondaryId={record.AttendanceSheetId}", cancellationToken,
                NotificationCategory.Attendance);
        }

        return new Saved();
    }
}
