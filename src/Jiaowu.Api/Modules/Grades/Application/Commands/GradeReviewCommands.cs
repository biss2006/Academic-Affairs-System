using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal sealed class GradeReviewCommands(
    AppDbContext db,
    GradeSheetAccess access,
    ICurrentUserDataScope currentUserDataScope,
    StudentAcademicStatisticsService? studentAcademicStatistics)
{
    public Task<GradeCommandResult> ReviewBatchAsync(
        Guid batchId, bool approve, string? comment, CancellationToken cancellationToken) =>
        GradeCommandTransaction.ExecuteAsync(db,
            () => ReviewBatchCoreAsync(batchId, approve, comment, cancellationToken), cancellationToken);

    private async Task<GradeCommandResult> ReviewBatchCoreAsync(
        Guid batchId, bool approve, string? comment, CancellationToken cancellationToken)
    {
        var batch = await db.GradeSubmissionBatches
            .Include(x => x.GradeSheet)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Course)
            .ThenInclude(x => x!.College)
            .FirstOrDefaultAsync(x => x.Id == batchId, cancellationToken);
        if (batch is null) return GradeEntryResult.NotFound;
        if (!access.IsReviewer()) return GradeEntryResult.Forbidden;
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.College &&
            batch.GradeSheet!.TeachingTask!.Course!.CollegeId != scope.RestrictedCollegeId)
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.YouCanOnlyReviewGradeBatchesForYourCollegeSCourses"));
        if (batch.Status != GradeSheetStatus.Submitted)
            return GradeEntryResult.Conflict(approve
                ? SharedResourceText.Get("Grades.Errors.OnlyPartialGradeBatchesAwaitingReviewCanBeApproved")
                : SharedResourceText.Get("Grades.Errors.OnlyPartialGradeBatchesAwaitingReviewCanBeReturned"));
        if (!approve && string.IsNullOrWhiteSpace(comment))
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.EnterRevisionCommentsWhenReturningGrades"));

        batch.Status = approve ? GradeSheetStatus.Approved : GradeSheetStatus.Returned;
        batch.ReviewedAt = DateTime.UtcNow;
        batch.ReviewedByUserId = scope.UserId;
        batch.ReviewComment = approve ? null : comment?.Trim();
        RecordReview("GradeSubmissionBatch", batch.Id, batch.ReviewedAt.Value, approve, batch.ReviewComment);
        if (!approve)
            db.GradeScoreSubmissions.RemoveRange(await db.GradeScoreSubmissions
                .Where(x => x.GradeSubmissionBatchId == batchId).ToListAsync(cancellationToken));

        var course = batch.GradeSheet!.TeachingTask!.Course!.Name;
        await NotifyGradeTeachersAsync(batch.GradeSheet.TeachingTaskId,
            approve ? NotificationText.Resource("Notifications.Templates.Grades.BatchApproved")
                : NotificationText.Resource("Notifications.Templates.Grades.BatchReturned"),
            approve ? NotificationText.Resource("Notifications.Templates.Grades.BatchApprovedDetail", course)
                : NotificationText.Resource("Notifications.Templates.Grades.BatchReturnedDetail", course, batch.ReviewComment),
            cancellationToken);
        return new GradeEntryResult(GradeEntryStatus.Updated);
    }

    public Task<GradeCommandResult> ReviewSheetAsync(
        Guid id, bool approve, string? comment, CancellationToken cancellationToken) =>
        GradeCommandTransaction.ExecuteAsync(db,
            () => ReviewSheetCoreAsync(id, approve, comment, cancellationToken), cancellationToken);

    private async Task<GradeCommandResult> ReviewSheetCoreAsync(
        Guid id, bool approve, string? comment, CancellationToken cancellationToken)
    {
        var sheet = await db.GradeSheets
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .ThenInclude(x => x!.College)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return GradeEntryResult.NotFound;
        if (!access.IsReviewer()) return GradeEntryResult.Forbidden;

        // College-specific check: CollegeAdmin must belong to the course's college
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.College &&
            sheet.TeachingTask!.Course!.CollegeId != scope.RestrictedCollegeId)
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Messages.CollegeScopeOnly", sheet.TeachingTask.Course.College!.Name));

        if (sheet.Status != GradeSheetStatus.Submitted)
            return GradeEntryResult.Conflict(approve
                ? SharedResourceText.Get("Grades.Errors.OnlyGradeSheetsAwaitingReviewCanBeApproved")
                : SharedResourceText.Get("Grades.Errors.OnlyGradeSheetsAwaitingReviewCanBeReturned"));
        if (!approve && string.IsNullOrWhiteSpace(comment))
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.EnterRevisionCommentsWhenReturningGrades"));

        sheet.Status = approve ? GradeSheetStatus.Approved : GradeSheetStatus.Returned;
        sheet.ReviewedAt = DateTime.UtcNow;
        sheet.ReviewedByUserId = scope.UserId;
        sheet.ReviewComment = approve ? null : comment?.Trim();
        RecordReview("GradeSheet", sheet.Id, sheet.ReviewedAt.Value, approve, sheet.ReviewComment);
        if (!approve)
            db.GradeScoreSubmissions.RemoveRange(await db.GradeScoreSubmissions
                .Where(x => x.GradeRecord!.GradeSheetId == id && x.GradeSubmissionBatchId == null)
                .ToListAsync(cancellationToken));

        var course = sheet.TeachingTask!.Course!.Name;
        await NotifyGradeTeachersAsync(sheet.TeachingTaskId,
            approve ? NotificationText.Resource("Notifications.Templates.Grades.Approved")
                : NotificationText.Resource("Notifications.Templates.Grades.Returned"),
            approve ? NotificationText.Resource("Notifications.Templates.Grades.ApprovedDetail", course)
                : NotificationText.Resource("Notifications.Templates.Grades.ReturnedDetail", course, sheet.ReviewComment),
            cancellationToken);
        return new GradeEntryResult(GradeEntryStatus.Updated);
    }

    private void RecordReview(string type, Guid id, DateTime reviewedAt, bool approved, string? comment) =>
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent
        {
            Type = type,
            ApprovalId = id,
            ReviewerUserId = currentUserDataScope.Current.UserId,
            ReviewedAt = reviewedAt,
            Approved = approved,
            Comment = comment
        });

    public async Task<GradeCommandResult> PublishBatchAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var result = await GradeCommandTransaction.ExecuteAsync(db,
            () => PublishBatchCoreAsync(batchId, cancellationToken), cancellationToken);
        if (result is GradeEntryResult { Status: GradeEntryStatus.Updated } && studentAcademicStatistics is not null)
            await studentAcademicStatistics.InvalidateCacheAsync(cancellationToken);
        return result;
    }

    private async Task<GradeCommandResult> PublishBatchCoreAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await db.GradeSubmissionBatches
            .Include(x => x.Records)
            .ThenInclude(x => x.GradeRecord)
            .ThenInclude(x => x!.Student)
            .Include(x => x.GradeSheet)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == batchId, cancellationToken);
        if (batch is null) return GradeEntryResult.NotFound;
        if (!access.IsPublisher()) return GradeEntryResult.Forbidden;
        if (batch.Status != GradeSheetStatus.Approved)
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.OnlyApprovedPartialGradeBatchesCanBePublished"));

        var now = DateTime.UtcNow;
        batch.Status = GradeSheetStatus.Published;
        batch.PublishedAt = now;
        foreach (var item in batch.Records)
            item.GradeRecord!.PublishedAt = now;

        if (studentAcademicStatistics is not null)
        {
            // Statistics must see the new timestamps before the transaction commits.
            await db.SaveChangesAsync(cancellationToken);
            await studentAcademicStatistics.RebuildAsync(
                batch.Records.Select(item => item.GradeRecord!.StudentId).ToArray(),
                cancellationToken);
        }

        var studentUserIds = batch.Records
            .Select(item => item.GradeRecord!.Student!.UserId)
            .Where(userId => userId.HasValue)
            .Select(userId => userId!.Value)
            .Distinct()
            .ToList();
        NotificationService.StageToUserIds(db, studentUserIds,
            NotificationText.Resource("Notifications.Templates.Grades.Published"),
            NotificationText.Resource("Notifications.Templates.Grades.PublishedDetail", batch.GradeSheet!.TeachingTask!.Course!.Name),
            "/grades", NotificationCategory.Grade);
        return new GradeEntryResult(GradeEntryStatus.Updated);
    }

    public Task<GradeCommandResult> PublishSheetAsync(Guid id, CancellationToken cancellationToken) =>
        GradeCommandTransaction.ExecuteAsync(db,
            () => PublishSheetCoreAsync(id, cancellationToken), cancellationToken);

    private async Task<GradeCommandResult> PublishSheetCoreAsync(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await access.AccessibleSheets()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .Include(x => x.Records)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return GradeEntryResult.NotFound;
        if (!access.IsPublisher()) return GradeEntryResult.Forbidden;
        if (sheet.Status != GradeSheetStatus.Approved)
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.OnlyApprovedGradeSheetsCanBePublished"));

        // Students already released through an earlier partial batch must not
        // receive a duplicate publication notification when the class finishes.
        var studentUserIds = await db.GradeRecords
            .Where(x => x.GradeSheetId == sheet.Id && x.PublishedAt == null)
            .Select(x => x.Student!.UserId)
            .Where(id => id != null)
            .Select(id => id!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        sheet.Status = GradeSheetStatus.Published;
        sheet.PublishedAt = DateTime.UtcNow;
        foreach (var record in sheet.Records)
            record.PublishedAt ??= sheet.PublishedAt;

        NotificationService.StageToUserIds(db, studentUserIds,
            NotificationText.Resource("Notifications.Templates.Grades.Published"),
            NotificationText.Resource("Notifications.Templates.Grades.PublishedDetail", sheet.TeachingTask!.Course!.Name),
            "/grades", NotificationCategory.Grade);
        return new GradeEntryResult(GradeEntryStatus.Updated);
    }

    private async Task NotifyGradeTeachersAsync(
        Guid teachingTaskId,
        NotificationText title,
        NotificationText content,
        CancellationToken cancellationToken)
    {
        var teacherUserIds = await db.TeachingTaskTeachers
            .Where(x => x.TeachingTaskId == teachingTaskId)
            .Select(x => x.Teacher!.UserId)
            .Where(id => id != null)
            .Select(id => id!.Value)
            .ToListAsync(cancellationToken);
        NotificationService.StageToUserIds(
            db,
            teacherUserIds,
            title,
            content,
            "/grades",
            NotificationCategory.Grade);
    }
}
