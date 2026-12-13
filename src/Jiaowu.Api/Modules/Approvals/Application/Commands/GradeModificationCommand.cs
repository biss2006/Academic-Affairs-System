using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Application.Queries;
using Jiaowu.Api.Modules.Grades.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal abstract record GradeChangeResult
{
    public sealed record Created(Guid Id) : GradeChangeResult;
    public sealed record Saved : GradeChangeResult;
    public sealed record Missing : GradeChangeResult;
    public sealed record Conflict(string Detail) : GradeChangeResult;
    public sealed record Invalid(string Detail) : GradeChangeResult;
}

internal sealed class GradeModificationCommand(AppDbContext db, ApprovalQueryScope scope,
    IGradeCorrectionPolicy policy, StudentAcademicStatisticsService? studentAcademicStatistics)
{
    private Task<GradeChangeResult> ExecuteAsync(Func<Task<GradeChangeResult>> change, CancellationToken ct)
    {
        var retry = false;
        return db.ExecuteInRetriableTransactionAsync(async transaction =>
        {
            // A rolled-back attempt can leave saved grades and review events in the identity map.
            if (retry) db.ChangeTracker.Clear();
            retry = true;
            var result = await change();
            if (result is GradeChangeResult.Created or GradeChangeResult.Saved)
                await transaction.CommitAsync(ct);
            return result;
        }, ct, IsolationLevel.Serializable);
    }

    private Task<GradeModification?> FindWithRecordAsync(Guid id, CancellationToken ct) =>
        scope.GradeModifications.AsTracking()
            .Include(x => x.GradeRecord).ThenInclude(x => x!.Student)
            .Include(x => x.GradeRecord).ThenInclude(x => x!.GradeSheet).ThenInclude(x => x!.TeachingTask).ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<GradeChangeResult> ApplyAsync(Guid recordId, decimal? score, GradeResult? result, string reason, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            if (!await ApprovalWindowQueries.IsOpenAsync(db, "GradeModification", DateTime.UtcNow, ct))
                return new GradeChangeResult.Conflict(SharedResourceText.Get("ApprovalApplicationWindows.Messages.WindowClosed"));

            var record = await scope.GradeChangeRecords.AsNoTracking()
                .Include(x => x.Student)
                .Include(x => x.GradeSheet).ThenInclude(x => x!.TeachingTask).ThenInclude(x => x!.Course)
                .FirstOrDefaultAsync(x => x.Id == recordId, ct);
            if (record is null) return new GradeChangeResult.Missing();
            if (!record.PublishedAt.HasValue &&
                record.GradeSheet!.Status != GradeSheetStatus.Published)
                return new GradeChangeResult.Conflict(SharedResourceText.Get("Approvals.GradeModification.PublishedOnly"));
            if (record.GradeSheet!.EvaluationMethod == GradeEvaluationMethod.Percentage &&
                score is not (>= 0 and <= 100))
                return new GradeChangeResult.Invalid(SharedResourceText.Get("Approvals.GradeModification.ScoreRange"));
            if (record.GradeSheet.EvaluationMethod != GradeEvaluationMethod.Percentage &&
                (!result.HasValue ||
                 !policy.IsResultValid(record.GradeSheet.EvaluationMethod, result)))
                return new GradeChangeResult.Invalid(SharedResourceText.Get("Approvals.GradeModification.FinalResultRequired"));
            if (await db.GradeModifications.AnyAsync(x => x.GradeRecordId == recordId &&
                (x.Status == GradeModificationStatus.TeacherSubmitted ||
                 x.Status == GradeModificationStatus.CollegeApproved), ct))
                return new GradeChangeResult.Conflict(SharedResourceText.Get("Approvals.GradeModification.AlreadyPending"));
            var gm = new GradeModification
            {
                GradeRecordId = recordId,
                CurrentScore = record.TotalScore ?? 0,
                RequestedScore = score ?? record.TotalScore ?? 0,
                CurrentResult = record.Result,
                RequestedResult = result,
                Reason = reason.Trim(),
                ApplicantUserId = scope.Current.UserId
            };
            db.GradeModifications.Add(gm);
            await db.SaveChangesAsync(ct);
            var course = record.GradeSheet.TeachingTask!.Course!;
            await NotificationService.SendToRoleAsync(db, SystemRoles.CollegeAdmin,
                NotificationText.Resource("Notifications.Templates.Approvals.GradeChangePending"),
                NotificationText.Resource("Notifications.Templates.Approvals.GradeChangePendingDetail",
                    record.Student!.Name, course.Name, gm.CurrentScore, gm.RequestedScore),
                collegeId: course.CollegeId,
                linkUrl: $"/approvals?tab=pending&type=GradeModification&id={gm.Id}",
                cancellationToken: ct,
                category: NotificationCategory.Grade);
            return new GradeChangeResult.Created(gm.Id);
        }, ct);

    public Task<GradeChangeResult> CollegeApproveAsync(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var gm = await FindWithRecordAsync(id, ct);
            if (gm is null) return new GradeChangeResult.Missing();
            if (gm.Status != GradeModificationStatus.TeacherSubmitted) return new GradeChangeResult.Conflict(SharedResourceText.Get("Approvals.GradeModification.InvalidState"));
            RecordReview(gm, GradeModificationStatus.CollegeApproved);
            await db.SaveChangesAsync(ct);
            await NotificationService.SendToRoleAsync(
                db,
                SystemRoles.AcademicAdmin,
                NotificationText.Resource("Notifications.Templates.Approvals.GradeChangePendingFinal"),
                NotificationText.Resource("Notifications.Templates.Approvals.GradeChangePendingFinalDetail",
                    gm.GradeRecord!.Student!.Name, gm.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name),
                linkUrl: $"/approvals?tab=pending&type=GradeModification&id={gm.Id}",
                cancellationToken: ct,
                category: NotificationCategory.Grade);
            return new GradeChangeResult.Saved();
        }, ct);

    public Task<GradeChangeResult> FinalApproveAsync(Guid id, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var gm = await FindWithRecordAsync(id, ct);
            if (gm is null) return new GradeChangeResult.Missing();
            if (gm.Status != GradeModificationStatus.CollegeApproved) return new GradeChangeResult.Conflict(SharedResourceText.Get("Approvals.GradeModification.CollegeApprovalRequired"));
            RecordReview(gm, GradeModificationStatus.Approved);
            policy.Apply(gm.GradeRecord!, gm.RequestedScore, gm.RequestedResult);
            var linkedAppeal = await db.GradeAppeals.FirstOrDefaultAsync(
                x => x.GradeModificationId == gm.Id, ct);
            if (linkedAppeal is not null) linkedAppeal.Status = GradeAppealStatus.Resolved;
            await db.SaveChangesAsync(ct);
            await RefreshGradeChangeImpactsAsync(gm.GradeRecord!, ct);
            await NotificationService.SendAsync(
                db,
                gm.ApplicantUserId,
                NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeApproved"),
                NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeApprovedDetail"),
                "/approvals",
                ct,
                NotificationCategory.Grade);
            var studentUserId = gm.GradeRecord!.Student?.UserId;
            if (studentUserId.HasValue &&
                studentUserId.Value != gm.ApplicantUserId)
            {
                await NotificationService.SendAsync(
                    db,
                    studentUserId.Value,
                    NotificationText.Resource("Notifications.Templates.Approvals.GradeUpdated"),
                    NotificationText.Resource("Notifications.Templates.Approvals.GradeUpdatedDetail", gm.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, gm.CurrentScore, gm.RequestedScore),
                    "/grades",
                    ct,
                    NotificationCategory.Grade);
            }
            return new GradeChangeResult.Saved();
        }, ct);

    public Task<GradeChangeResult> RejectAsync(Guid id, string? comment, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var gm = await scope.GradeModifications.Where(x => x.Id == id).AsTracking().FirstOrDefaultAsync(ct);
            if (gm is null) return new GradeChangeResult.Missing();
            if (gm.Status != GradeModificationStatus.TeacherSubmitted &&
                (gm.Status != GradeModificationStatus.CollegeApproved ||
                 !(scope.Current.IsInRole(SystemRoles.AcademicAdmin) || scope.Current.IsInRole(SystemRoles.SuperAdmin))))
                return new GradeChangeResult.Conflict(SharedResourceText.Get("Approvals.Request.RejectionNotAllowed"));
            gm.ReviewComment = comment?.Trim();
            RecordReview(gm, GradeModificationStatus.Rejected);
            var linkedAppeal = await db.GradeAppeals.FirstOrDefaultAsync(
                x => x.GradeModificationId == gm.Id, ct);
            if (linkedAppeal is not null) linkedAppeal.Status = GradeAppealStatus.ModificationRejected;
            await db.SaveChangesAsync(ct);
            await NotificationService.SendAsync(
                db,
                gm.ApplicantUserId,
                NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeRejected"),
                gm.ReviewComment ?? NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeRejectedDetail"),
                "/approvals",
                ct,
                NotificationCategory.Grade);
            if (linkedAppeal is not null)
            {
                var studentUserId = await db.Students.AsNoTracking()
                    .Where(x => x.Id == linkedAppeal.StudentId)
                    .Select(x => x.UserId)
                    .FirstOrDefaultAsync(ct);
                if (studentUserId.HasValue)
                    await NotificationService.SendAsync(db, studentUserId.Value,
                        NotificationText.Resource("Notifications.Templates.Approvals.GradeAppealCorrectionRejected"), gm.ReviewComment ?? NotificationText.Resource("Notifications.Templates.Approvals.GradeAppealCorrectionRejectedDetail"),
                        "/grades", ct, NotificationCategory.Grade);
            }
            return new GradeChangeResult.Saved();
        }, ct);

    private void RecordReview(GradeModification change, GradeModificationStatus decision)
    {
        var college = change.Status == GradeModificationStatus.TeacherSubmitted;
        var now = DateTime.UtcNow;
        var reviewer = scope.Current.UserId;
        change.Status = decision;
        if (college)
        {
            change.CollegeReviewedAt = now;
            change.CollegeReviewedByUserId = reviewer;
        }
        else
        {
            change.FinalReviewedAt = now;
            change.FinalReviewedByUserId = reviewer;
        }
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent
        {
            Type = "GradeModification", ApprovalId = change.Id, ReviewerUserId = reviewer,
            ReviewedAt = now, Stage = college ? "college" : "final",
            Approved = decision != GradeModificationStatus.Rejected,
            Comment = decision == GradeModificationStatus.Rejected ? change.ReviewComment : null
        });
    }

    private async Task RefreshGradeChangeImpactsAsync(
        GradeRecord record,
        CancellationToken cancellationToken)
    {
        if (studentAcademicStatistics is not null)
            await studentAcademicStatistics.RefreshAsync([record.StudentId], cancellationToken);

        var existingRefresh = await db.CourseGradeStatisticsRefreshJobs
            .FirstOrDefaultAsync(x => x.GradeSheetId == record.GradeSheetId &&
                x.Status != CourseGradeStatisticsRefreshJobStatus.Succeeded &&
                x.Status != CourseGradeStatisticsRefreshJobStatus.Failed, cancellationToken);
        if (existingRefresh is null)
        {
            var job = new CourseGradeStatisticsRefreshJob
            {
                GradeSheetId = record.GradeSheetId,
                Status = CourseGradeStatisticsRefreshJobStatus.Queued
            };
            db.CourseGradeStatisticsRefreshJobs.Add(job);
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.CourseGradeStatisticsRefresh, job.Id));
        }

        var enrollmentYear = await db.Students.AsNoTracking()
            .Where(x => x.Id == record.StudentId)
            .Select(x => x.EnrollmentYear)
            .FirstAsync(cancellationToken);
        var graduationBatches = await db.GraduationAuditBatches
            .Where(x => x.EnrollmentYear == enrollmentYear &&
                x.Status == GraduationAuditBatchStatus.Draft &&
                x.CalculationStatus != AuditCalculationStatus.Queued &&
                x.CalculationStatus != AuditCalculationStatus.Running)
            .ToListAsync(cancellationToken);
        foreach (var batch in graduationBatches)
        {
            batch.CalculationStatus = AuditCalculationStatus.Queued;
            batch.CalculationError = null;
            await ResetOutboxAsync(BackgroundJobKind.GraduationAuditCalculation, batch.Id,
                cancellationToken);
        }
        var degreeBatches = await db.DegreeAwardBatches
            .Where(x => x.EnrollmentYear == enrollmentYear &&
                x.Status == DegreeAwardBatchStatus.Draft &&
                x.CalculationStatus != AuditCalculationStatus.Queued &&
                x.CalculationStatus != AuditCalculationStatus.Running)
            .ToListAsync(cancellationToken);
        foreach (var batch in degreeBatches)
        {
            batch.CalculationStatus = AuditCalculationStatus.Queued;
            batch.CalculationError = null;
            await ResetOutboxAsync(BackgroundJobKind.DegreeAwardCalculation, batch.Id,
                cancellationToken);
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task ResetOutboxAsync(
        BackgroundJobKind kind,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var existing = await db.BackgroundJobOutboxMessages.FirstOrDefaultAsync(x =>
            x.JobKind == kind && x.JobId == jobId, cancellationToken);
        if (existing is null)
        {
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(kind, jobId));
            return;
        }
        existing.State = BackgroundJobOutboxState.Pending;
        existing.CompletedAt = null;
        existing.ProcessingToken = null;
        existing.LeaseExpiresAt = null;
        existing.LastError = null;
    }
}
