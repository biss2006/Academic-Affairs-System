using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Modules.Grades.Domain;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Grades.Domain.GradeRecordRules;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal sealed record ComponentsSubmitted(int SubmittedRecordCount, int SubmittedComponentCount) : GradeCommandResult;
internal sealed record BatchSubmitted(Guid Id, int StudentCount) : GradeCommandResult;

internal sealed class GradeSubmissionCommands(
    AppDbContext db, GradeSheetAccess access, ICurrentUserDataScope currentUserDataScope)
{
    public Task<GradeCommandResult> PartialSubmitAsync(
        Guid id,
        GradePartialSubmitRequest request,
        CancellationToken cancellationToken) =>
        GradeCommandTransaction.ExecuteAsync(db,
            () => PartialSubmitCoreAsync(id, request, cancellationToken), cancellationToken);

    private async Task<GradeCommandResult> PartialSubmitCoreAsync(
        Guid id,
        GradePartialSubmitRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await access.ForEditing()
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return GradeEntryResult.NotFound;
        if (!access.CanEditScores(sheet.TeachingTask!)) return GradeEntryResult.Forbidden;
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.OnlyDraftOrReturnedGradeSheetsCanBeSubmittedInBatches"));

        var recordIds = request.RecordIds.Distinct().ToHashSet();
        if (recordIds.Count == 0 || recordIds.Count != request.RecordIds.Count)
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.SelectDistinctStudentGradeRecords"));
        var records = sheet.Records.Where(x => recordIds.Contains(x.Id)).ToList();
        if (records.Count != recordIds.Count)
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.SomeStudentRecordsDoNotBelongToThisGradeSheet"));

        var gradeItemIds = (request.GradeItemIds ?? []).Distinct().ToHashSet();
        if (gradeItemIds.Count != (request.GradeItemIds?.Count ?? 0) ||
            gradeItemIds.Any(itemId => sheet.Items.All(item => item.Id != itemId)))
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.TheRequestContainsInvalidOrDuplicateGradeComponents"));
        if (!request.RegularScore && !request.FinalScore &&
            !request.FinalEvaluation && gradeItemIds.Count == 0)
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.SelectAtLeastOneGradeComponentToSubmit"));
        if (request.FinalEvaluation &&
            sheet.EvaluationMethod == GradeEvaluationMethod.Percentage)
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.PercentageGradingHasNoSeparateFinalEvaluationComponent"));

        foreach (var record in records)
        {
            if (request.RegularScore &&
                record.ExamStatus == GradeExamStatus.Normal &&
                sheet.RegularWeight > 0 && !record.RegularScore.HasValue)
                return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Messages.CourseworkRequired", record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent")));
            if (request.FinalScore &&
                record.ExamStatus == GradeExamStatus.Normal &&
                sheet.FinalWeight > 0 && !record.FinalScore.HasValue)
                return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Messages.FinalExamRequired", record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent")));
            foreach (var gradeItemId in gradeItemIds)
            {
                var gradeItem = sheet.Items.Single(item => item.Id == gradeItemId);
                var score = record.ItemScores.Single(item => item.GradeItemId == gradeItemId);
                if (record.ExamStatus == GradeExamStatus.Normal &&
                    gradeItem.Weight > 0 && !score.Score.HasValue)
                    return GradeEntryResult.Conflict(
                        SharedResourceText.Get("Grades.Messages.ItemGradeRequired", record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent"), gradeItem.Name));
            }
            if (request.FinalEvaluation &&
                record.ExamStatus == GradeExamStatus.Normal &&
                !GradeCalculator.IsResultValid(sheet.EvaluationMethod, record.Result))
                return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Messages.FinalEvaluationRequired", record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent")));
        }

        var now = DateTime.UtcNow;
        var submittedBy = currentUserDataScope.Current.UserId;
        var added = 0;
        foreach (var record in records)
        {
            added += AddSubmission(record, GradeScoreComponentType.RegularScore,
                Guid.Empty, request.RegularScore, submittedBy, now);
            foreach (var gradeItemId in gradeItemIds)
                added += AddSubmission(record, GradeScoreComponentType.GradeItemScore,
                    gradeItemId, true, submittedBy, now);
            added += AddSubmission(record, GradeScoreComponentType.FinalScore,
                Guid.Empty, request.FinalScore, submittedBy, now);
            added += AddSubmission(record, GradeScoreComponentType.FinalEvaluation,
                Guid.Empty, request.FinalEvaluation, submittedBy, now);
        }

        return new ComponentsSubmitted(records.Count, added);
    }

    public Task<GradeCommandResult> SubmitRecordsAsync(
        Guid id,
        GradeRecordBatchRequest request,
        CancellationToken cancellationToken) =>
        GradeCommandTransaction.ExecuteAsync(db,
            () => SubmitRecordsCoreAsync(id, request, cancellationToken), cancellationToken);

    private async Task<GradeCommandResult> SubmitRecordsCoreAsync(
        Guid id,
        GradeRecordBatchRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await access.ForEditing()
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return GradeEntryResult.NotFound;
        if (!access.CanEditScores(sheet.TeachingTask!)) return GradeEntryResult.Forbidden;
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.SelectedStudentGradesCannotBeSubmittedInTheCurrentState"));

        var recordIds = request.RecordIds.Distinct().ToHashSet();
        if (recordIds.Count == 0 || recordIds.Count != request.RecordIds.Count)
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.SelectDistinctStudentGradeRecords"));
        var records = sheet.Records.Where(record => recordIds.Contains(record.Id)).ToList();
        if (records.Count != recordIds.Count)
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.SomeStudentRecordsDoNotBelongToThisGradeSheet"));
        if (records.Any(record => record.PublishedAt.HasValue))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.SelectedStudentsIncludePublishedGradesThatCannotBeResubmitted"));
        if (records.Any(record => record.ScoreSubmissions.Any(
                submission => submission.GradeSubmissionBatchId.HasValue)))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.ASelectedStudentSGradeBatchIsAlreadyUnderReviewOrPublished"));

        var totals = records.Select(record => (Record: record, Score: CalculateTotal(sheet, record))).ToList();
        foreach (var (record, score) in totals)
        {
            if (record.ExamStatus != GradeExamStatus.Normal) continue;
            if (sheet.EvaluationMethod == GradeEvaluationMethod.Percentage && !score.HasValue)
                return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Messages.RequiredItemMissing",
                    record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent")));
            if (sheet.EvaluationMethod != GradeEvaluationMethod.Percentage &&
                !GradeCalculator.IsResultValid(sheet.EvaluationMethod, record.Result))
                return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Messages.FinalEvaluationMissing",
                    record.Student?.Name ?? SharedResourceText.Get("Grades.Messages.SelectedStudent")));
        }

        foreach (var (record, score) in totals)
            ApplyTotal(sheet, record, score);

        var now = DateTime.UtcNow;
        var batch = new GradeSubmissionBatch
        {
            GradeSheetId = sheet.Id,
            Status = GradeSheetStatus.Submitted,
            SubmittedByUserId = currentUserDataScope.Current.UserId,
            SubmittedAt = now
        };
        db.GradeSubmissionBatches.Add(batch);
        foreach (var record in records)
        {
            db.GradeSubmissionBatchRecords.Add(new GradeSubmissionBatchRecord
            {
                GradeSubmissionBatchId = batch.Id,
                GradeRecordId = record.Id
            });
            AddSubmission(record, GradeScoreComponentType.RegularScore,
                Guid.Empty, true, batch.SubmittedByUserId, now, batch.Id);
            foreach (var gradeItem in sheet.Items)
                AddSubmission(record, GradeScoreComponentType.GradeItemScore,
                    gradeItem.Id, true, batch.SubmittedByUserId, now, batch.Id);
            AddSubmission(record, GradeScoreComponentType.FinalScore,
                Guid.Empty, true, batch.SubmittedByUserId, now, batch.Id);
            AddSubmission(record, GradeScoreComponentType.FinalEvaluation,
                Guid.Empty,
                sheet.EvaluationMethod != GradeEvaluationMethod.Percentage,
                batch.SubmittedByUserId,
                now,
                batch.Id);
        }

        await NotificationService.StageToRoleAsync(db,
            SystemRoles.CollegeAdmin,
            NotificationText.Resource("Notifications.Templates.Grades.BatchPending"),
            NotificationText.Resource("Notifications.Templates.Grades.BatchPendingDetail", sheet.TeachingTask!.Course!.Name, records.Count),
            sheet.TeachingTask.Course.CollegeId,
            $"/grades?sheetId={sheet.Id}",
            cancellationToken,
            NotificationCategory.Grade);
        return new BatchSubmitted(batch.Id, records.Count);
    }

    public Task<GradeCommandResult> SubmitAsync(Guid id, CancellationToken cancellationToken) =>
        GradeCommandTransaction.ExecuteAsync(db,
            () => SubmitCoreAsync(id, cancellationToken), cancellationToken);

    private async Task<GradeCommandResult> SubmitCoreAsync(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await access.ForEditing()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return GradeEntryResult.NotFound;
        if (!access.CanEditScores(sheet.TeachingTask!)) return GradeEntryResult.Forbidden;
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.OnlyDraftOrReturnedGradeSheetsCanBeSubmitted"));
        if (sheet.Records.Count == 0)
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.TheGradeSheetHasNoStudentRecords"));
        if (await db.GradeSubmissionBatches.AnyAsync(batch =>
                batch.GradeSheetId == id &&
                (batch.Status == GradeSheetStatus.Submitted ||
                 batch.Status == GradeSheetStatus.Approved),
                cancellationToken))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.SomeStudentGradeBatchesAreStillUnderReviewOrAwaitingPublicationCompleteThemBeforeSubmittingTheFullSheet"));

        var totals = sheet.Records.Select(record => (Record: record, Score: CalculateTotal(sheet, record))).ToList();
        if (sheet.EvaluationMethod == GradeEvaluationMethod.Percentage &&
            totals.Any(x => x.Record.ExamStatus == GradeExamStatus.Normal && !x.Score.HasValue))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.SomeStudentsAreMissingRequiredGradeComponentsCompleteThemBeforeSubmitting"), "grades.required_entries_missing");
        if (sheet.EvaluationMethod != GradeEvaluationMethod.Percentage &&
            sheet.Records.Any(x =>
                x.ExamStatus == GradeExamStatus.Normal &&
                !GradeCalculator.IsResultValid(sheet.EvaluationMethod, x.Result)))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.SomeStudentsLackAFinalEvaluationUseTheGradingToolOrSelectEachResultFirst"), "grades.required_entries_missing");
        foreach (var (record, score) in totals)
            ApplyTotal(sheet, record, score);
        sheet.Status = GradeSheetStatus.Submitted;
        sheet.SubmittedAt = DateTime.UtcNow;
        sheet.ReviewComment = null;

        // Notify college admins
        var courseName = sheet.TeachingTask!.Course!.Name;
        var collegeId = sheet.TeachingTask.Course.CollegeId;
        await NotificationService.StageToRoleAsync(db,
            SystemRoles.CollegeAdmin,
            NotificationText.Resource("Notifications.Templates.Grades.Pending"),
            NotificationText.Resource("Notifications.Templates.Grades.PendingDetail", courseName),
            collegeId,
            $"/grades?sheetId={sheet.Id}",
            cancellationToken,
            NotificationCategory.Grade);
        return new GradeEntryResult(GradeEntryStatus.Updated);
    }

    private int AddSubmission(
        GradeRecord record,
        GradeScoreComponentType componentType,
        Guid gradeItemId,
        bool selected,
        Guid submittedByUserId,
        DateTime submittedAt,
        Guid? gradeSubmissionBatchId = null)
    {
        if (!selected) return 0;
        var existing = record.ScoreSubmissions.FirstOrDefault(submission =>
            submission.ComponentType == componentType &&
            submission.GradeItemId == gradeItemId);
        if (existing is not null)
        {
            if (gradeSubmissionBatchId.HasValue &&
                !existing.GradeSubmissionBatchId.HasValue)
                existing.GradeSubmissionBatchId = gradeSubmissionBatchId;
            return 0;
        }
        var submission = new GradeScoreSubmission
        {
            GradeRecordId = record.Id,
            ComponentType = componentType,
            GradeItemId = gradeItemId,
            SubmittedByUserId = submittedByUserId,
            SubmittedAt = submittedAt,
            GradeSubmissionBatchId = gradeSubmissionBatchId
        };
        record.ScoreSubmissions.Add(submission);
        db.GradeScoreSubmissions.Add(submission);
        return 1;
    }
}
