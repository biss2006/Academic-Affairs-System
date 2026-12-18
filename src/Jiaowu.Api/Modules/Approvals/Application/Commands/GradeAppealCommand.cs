using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Grades.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed class GradeAppealCommand(AppDbContext db, CurrentUserScope current, IGradeCorrectionPolicy policy)
{
    private readonly GradeAppealAccess access = new(db, current);

    public Task<ApprovalCommandResult> WithdrawAsync(Guid id, CancellationToken cancellationToken) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            var studentId = await access.CurrentStudentIdAsync(cancellationToken);
            var appeal = await db.GradeAppeals.FirstOrDefaultAsync(
                x => x.Id == id && x.StudentId == studentId, cancellationToken);
            if (appeal is null) return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
            if (appeal.Status != GradeAppealStatus.Submitted)
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("GradeAppeals.Messages.OnlyPendingCanWithdraw"));
            appeal.Status = GradeAppealStatus.Withdrawn;
            appeal.WithdrawnAt = DateTime.UtcNow;
            return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
        }, cancellationToken);

    public Task<ApprovalCommandResult> ReviewAsync(
        Guid id,
        bool accepted, string teacherResponse, decimal? requestedScore, GradeResult? requestedResult,
        CancellationToken cancellationToken) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            var appeal = await access.ScopedReviewQuery()
                .Include(x => x.Student)
                .Include(x => x.GradeRecord).ThenInclude(x => x!.GradeSheet)
                .ThenInclude(x => x!.TeachingTask).ThenInclude(x => x!.Course)
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (appeal is null) return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
            if (appeal.Status != GradeAppealStatus.Submitted)
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("GradeAppeals.Messages.AlreadyProcessed"));
            if (appeal.GradeRecord!.GradeSheet!.TeachingTask!.Status == TeachingTaskStatus.Closed)
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("GradeAppeals.Messages.ArchivedGradeCannotEdit"));

            var response = teacherResponse.Trim();
            GradeModification? modification = null;
            if (accepted)
            {
                var sheet = appeal.GradeRecord.GradeSheet;
                if (sheet.EvaluationMethod == GradeEvaluationMethod.Percentage)
                {
                    if (requestedScore is < 0 or > 100)
                        return ApprovalCommandResult.Invalid(SharedResourceText.Get("GradeAppeals.Messages.AdjustedScoreOutOfRange"));
                }
                else if (!requestedResult.HasValue ||
                         !policy.IsResultValid(sheet.EvaluationMethod, requestedResult))
                {
                    return ApprovalCommandResult.Invalid(SharedResourceText.Get("GradeAppeals.Messages.AdjustedRatingRequired"));
                }

                modification = new GradeModification
                {
                    GradeRecordId = appeal.GradeRecordId,
                    CurrentScore = appeal.GradeRecord.TotalScore ?? 0,
                    RequestedScore = requestedScore ?? appeal.GradeRecord.TotalScore ?? 0,
                    CurrentResult = appeal.GradeRecord.Result,
                    RequestedResult = requestedResult,
                    Reason = SharedResourceText.Get("GradeAppeals.Messages.ModificationReason", appeal.Reason, response),
                    ApplicantUserId = current.UserId
                };
                db.GradeModifications.Add(modification);
            }

            var writer = new ApprovalReviewWriter(db, current.UserId);
            writer.Record(appeal, modification, response);
            if (appeal.Student!.UserId is Guid userId)
            {
                var title = modification is null
                    ? NotificationText.Resource("Notifications.Templates.GradeAppeals.Completed")
                    : NotificationText.Resource("Notifications.Templates.GradeAppeals.GradeReviewStarted");
                writer.Notify(userId, title, response, "/grades", NotificationCategory.Grade);
            }
            if (modification is not null)
            {
                await NotificationService.StageToRoleAsync(db, SystemRoles.CollegeAdmin,
                    NotificationText.Resource("Notifications.Templates.GradeAppeals.Forwarded"), NotificationText.Resource("Notifications.Templates.GradeAppeals.ForwardedDetail", appeal.Student!.Name),
                    collegeId: appeal.GradeRecord.GradeSheet.TeachingTask.Course!.CollegeId,
                    linkUrl: $"/approvals?tab=pending&type=GradeModification&id={modification.Id}",
                    cancellationToken: cancellationToken,
                    category: NotificationCategory.Grade);
            }
            return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
        }, cancellationToken);
}
