using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed class ExperimentGradeReviewCommand(AppDbContext db, CurrentUserScope current)
{
    public Task<ApprovalCommandResult> ReviewAsync(Guid id, bool approve, string? comment, CancellationToken ct) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            var access = new ExperimentGradeAccess(db, current);
            var target = await access.ScopedSheets().Where(x => x.Id == id)
                .Select(x => new
                {
                    Sheet = x,
                    x.ExperimentProject!.Name,
                    x.ExperimentProject.TeachingTaskId,
                    TaskStatus = x.ExperimentProject.TeachingTask!.Status,
                    x.ExperimentProject.TeachingTask.Course!.CollegeId
                }).FirstOrDefaultAsync(ct);
            if (target is null) return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
            if (!ExperimentGradeAccess.IsTaskOperable(target.TaskStatus))
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("ExperimentGrades.Task.ArchivedReadOnly"));
            if (!access.CanReviewCollege(target.CollegeId))
                return new ApprovalCommandResult(ApprovalCommandStatus.Forbidden);
            if (target.Sheet.Status != ExperimentGradeSheetStatus.Submitted)
                return ApprovalCommandResult.Conflict(approve
                    ? SharedResourceText.Get("ExperimentGrades.Review.PendingOnlyApprove")
                    : SharedResourceText.Get("ExperimentGrades.Review.PendingOnlyReturn"));
            if (!approve && string.IsNullOrWhiteSpace(comment))
                return ApprovalCommandResult.Invalid(SharedResourceText.Get("ExperimentGrades.Review.CommentRequired"));

            var writer = new ApprovalReviewWriter(db, current.UserId);
            writer.Record(target.Sheet, approve, approve ? null : comment);
            var title = approve
                ? NotificationText.Resource("Notifications.Templates.ExperimentGrades.Approved")
                : NotificationText.Resource("Notifications.Templates.ExperimentGrades.Returned");
            var content = approve
                ? NotificationText.Resource("Notifications.Templates.ExperimentGrades.ApprovedDetail", target.Name)
                : NotificationText.Resource("Notifications.Templates.ExperimentGrades.ReturnedDetail", target.Name, target.Sheet.ReviewComment);
            var userIds = await db.TeachingTaskTeachers
                .Where(x => x.TeachingTaskId == target.TeachingTaskId && x.Teacher!.UserId != null)
                .Select(x => x.Teacher!.UserId!.Value)
                .Distinct()
                .ToListAsync(ct);
            foreach (var userId in userIds)
                writer.Notify(userId, title, content, "/experiment-grades", NotificationCategory.Grade);
            return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
        }, ct);
}
