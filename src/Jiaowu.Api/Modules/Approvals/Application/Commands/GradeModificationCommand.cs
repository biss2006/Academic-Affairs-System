using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Common;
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

    private readonly ApprovalReviewWriter review = new(db, scope.Current.UserId);

    private async Task<GradeModification?> FindPendingAsync(Guid id, bool includeRecord, CancellationToken ct)
    {
        var query = scope.PendingGradeModifications;
        if (includeRecord)
            query = query.Include(x => x.GradeRecord).ThenInclude(x => x!.Student)
                .Include(x => x.GradeRecord).ThenInclude(x => x!.GradeSheet).ThenInclude(x => x!.TeachingTask).ThenInclude(x => x!.Course);

        // Use the authorized database snapshot even if an earlier read tracked a different stage.
        var change = await query.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (change is null) return null;
        // Attach the principal first so relationship fixup cannot substitute an old tracked grade.
        if (change.GradeRecord is { } record) TrackSnapshot(record);
        TrackSnapshot(change);
        return change;
    }

    private void TrackSnapshot<T>(T snapshot) where T : EntityBase
    {
        var previous = db.Set<T>().Local.FindEntry(snapshot.Id);
        if (previous is not null)
        {
            if (previous.State != EntityState.Unchanged)
                throw new InvalidOperationException("Cannot replace a grade review snapshot with unsaved changes.");
            previous.State = EntityState.Detached;
        }
        db.Entry(snapshot).State = EntityState.Unchanged;
    }

    private async Task<GradeChangeResult> UnavailableAsync(Guid id, string reason, CancellationToken ct) =>
        await scope.GradeModifications.AnyAsync(x => x.Id == id, ct)
            ? new GradeChangeResult.Conflict(SharedResourceText.Get(reason))
            : new GradeChangeResult.Missing();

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
            var gm = await FindPendingAsync(id, true, ct);
            if (gm?.Status != GradeModificationStatus.TeacherSubmitted)
                return await UnavailableAsync(id, "Approvals.GradeModification.InvalidState", ct);
            review.Record(gm, true);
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
            var gm = await FindPendingAsync(id, true, ct);
            if (gm?.Status != GradeModificationStatus.CollegeApproved)
                return await UnavailableAsync(id, "Approvals.GradeModification.CollegeApprovalRequired", ct);
            review.Record(gm, true);
            policy.Apply(gm.GradeRecord!, gm.RequestedScore, gm.RequestedResult);
            var linkedAppeal = await db.GradeAppeals.FirstOrDefaultAsync(
                x => x.GradeModificationId == gm.Id, ct);
            if (linkedAppeal is not null) linkedAppeal.Status = GradeAppealStatus.Resolved;
            await db.SaveChangesAsync(ct);
            review.Notify(gm.ApplicantUserId,
                NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeApproved"),
                NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeApprovedDetail"),
                "/approvals", NotificationCategory.Grade);
            var studentUserId = gm.GradeRecord!.Student?.UserId;
            if (studentUserId.HasValue &&
                studentUserId.Value != gm.ApplicantUserId)
            {
                review.Notify(studentUserId.Value,
                    NotificationText.Resource("Notifications.Templates.Approvals.GradeUpdated"),
                    NotificationText.Resource("Notifications.Templates.Approvals.GradeUpdatedDetail", gm.GradeRecord.GradeSheet!.TeachingTask!.Course!.Name, gm.CurrentScore, gm.RequestedScore),
                    "/grades", NotificationCategory.Grade);
            }
            await RefreshGradeChangeImpactsAsync(gm.GradeRecord!, ct);
            return new GradeChangeResult.Saved();
        }, ct);

    public Task<GradeChangeResult> RejectAsync(Guid id, string? comment, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var gm = await FindPendingAsync(id, false, ct);
            if (gm is null) return await UnavailableAsync(id, "Approvals.Request.RejectionNotAllowed", ct);
            review.Record(gm, false, comment);
            var linkedAppeal = await db.GradeAppeals.FirstOrDefaultAsync(
                x => x.GradeModificationId == gm.Id, ct);
            if (linkedAppeal is not null) linkedAppeal.Status = GradeAppealStatus.ModificationRejected;
            review.Notify(gm.ApplicantUserId,
                NotificationText.Resource("Notifications.Templates.Approvals.GradeChangeRejected"),
                ApprovalReviewWriter.RejectionDetail(gm.ReviewComment),
                "/approvals", NotificationCategory.Grade);
            if (linkedAppeal is not null)
            {
                var studentUserId = await db.Students.AsNoTracking()
                    .Where(x => x.Id == linkedAppeal.StudentId)
                    .Select(x => x.UserId)
                    .FirstOrDefaultAsync(ct);
                if (studentUserId.HasValue)
                    review.Notify(studentUserId.Value,
                        NotificationText.Resource("Notifications.Templates.Approvals.GradeAppealCorrectionRejected"),
                        ApprovalReviewWriter.RejectionDetail(gm.ReviewComment, "Notifications.Templates.Approvals.GradeAppealCorrectionRejectedDetail"),
                        "/grades", NotificationCategory.Grade);
            }
            await db.SaveChangesAsync(ct);
            return new GradeChangeResult.Saved();
        }, ct);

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
