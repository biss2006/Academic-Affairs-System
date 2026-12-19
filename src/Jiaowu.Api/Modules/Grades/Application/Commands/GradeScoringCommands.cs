using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Grades.Contracts;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Grades.Domain.GradeRecordRules;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal sealed record ExperimentScoresImported(
    int PublishedProjectCount, IReadOnlyList<ExperimentGradeAggregateProject> Projects,
    int ImportedCount, int MissingCount, int LockedCount, DateTime? SourceSnapshotAt) : GradeCommandResult;
internal sealed record EvaluationsApplied(int Updated) : GradeCommandResult;

internal sealed class GradeScoringCommands(AppDbContext db, GradeSheetAccess access)
{
    public Task<GradeCommandResult> ImportExperimentScoresAsync(
        Guid id,
        ImportExperimentScoresRequest request,
        CancellationToken cancellationToken) =>
        GradeCommandTransaction.ExecuteAsync(db,
            () => ImportExperimentScoresCoreAsync(id, request, cancellationToken), cancellationToken);

    private async Task<GradeCommandResult> ImportExperimentScoresCoreAsync(
        Guid id,
        ImportExperimentScoresRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await access.ForEditing().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return GradeEntryResult.NotFound;
        if (!access.CanEditScores(sheet.TeachingTask!)) return GradeEntryResult.Forbidden;
        if (sheet.Status is not (
                GradeSheetStatus.Draft or
                GradeSheetStatus.Returned))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.LabGradesCannotBeImportedAfterSubmission"));

        var targetItem = sheet.Items.FirstOrDefault(x =>
            x.Id == request.GradeItemId);
        if (targetItem is null)
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.SelectAValidComponentFromTheCurrentGradeSheet"));
        var aggregate = await ExperimentGradeAggregationService.CalculateAsync(
            db,
            sheet.TeachingTaskId,
            sheet.Records.Select(x => x.StudentId).ToArray(),
            cancellationToken);
        if (aggregate.PublishedProjectCount == 0)
            return GradeEntryResult.Conflict(
                SharedResourceText.Get("Grades.Errors.ThereAreNoPublishedLabProjectGradesToImportForThisTeachingTask"));

        var imported = 0;
        var missing = 0;
        var locked = 0;
        foreach (var record in sheet.Records)
        {
            if (HasSubmission(
                    record,
                    GradeScoreComponentType.GradeItemScore,
                    targetItem.Id))
            {
                locked++;
                continue;
            }
            var targetScore = record.ItemScores.First(x =>
                x.GradeItemId == targetItem.Id);
            targetScore.Score = aggregate.Scores[record.StudentId];
            if (targetScore.Score.HasValue) imported++;
            else missing++;
            Recalculate(sheet, record);
        }
        targetItem.SourceType = GradeItemSourceType.ExperimentSummary;
        targetItem.SourceSnapshotAt = DateTime.UtcNow;
        return new ExperimentScoresImported(aggregate.PublishedProjectCount, aggregate.Projects,
            imported, missing, locked, targetItem.SourceSnapshotAt);
    }

    public Task<GradeCommandResult> ApplyEvaluationToolAsync(
        Guid id,
        GradeEvaluationToolRequest request,
        CancellationToken cancellationToken) =>
        GradeCommandTransaction.ExecuteAsync(db,
            () => ApplyEvaluationToolCoreAsync(id, request, cancellationToken), cancellationToken);

    private async Task<GradeCommandResult> ApplyEvaluationToolCoreAsync(
        Guid id,
        GradeEvaluationToolRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await access.ForEditing().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return GradeEntryResult.NotFound;
        if (!access.CanEditScores(sheet.TeachingTask!)) return GradeEntryResult.Forbidden;
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.TheGradingToolIsOnlyAvailableForDraftOrReturnedGradeSheets"));
        if (sheet.EvaluationMethod == GradeEvaluationMethod.Percentage)
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.PercentageGradingDoesNotRequireTheGradingTool"));
        if (request.PassScore is < 0 or > 100 ||
            request.AMinimum is < 0 or > 100 ||
            request.BMinimum is < 0 or > 100 ||
            request.CMinimum is < 0 or > 100 ||
            request.DMinimum is < 0 or > 100)
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.GradeThresholdsMustBeBetween0And100"));
        if (sheet.EvaluationMethod == GradeEvaluationMethod.LetterGrade &&
            !(request.AMinimum > request.BMinimum &&
              request.BMinimum > request.CMinimum &&
              request.CMinimum > request.DMinimum))
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.ABCDEThresholdsMustSatisfyABCD"));

        var updated = 0;
        foreach (var record in sheet.Records)
        {
            if (HasSubmission(record, GradeScoreComponentType.FinalEvaluation))
                continue;
            if (CalculateTotal(sheet, record) is not decimal score)
            {
                ApplyTotal(sheet, record, null);
                continue;
            }
            record.Result = sheet.EvaluationMethod == GradeEvaluationMethod.PassFail
                ? score >= request.PassScore ? GradeResult.Pass : GradeResult.Fail
                : score >= request.AMinimum ? GradeResult.A
                : score >= request.BMinimum ? GradeResult.B
                : score >= request.CMinimum ? GradeResult.C
                : score >= request.DMinimum ? GradeResult.D
                : GradeResult.E;
            ApplyTotal(sheet, record, score);
            updated++;
        }

        return new EvaluationsApplied(updated);
    }
}
