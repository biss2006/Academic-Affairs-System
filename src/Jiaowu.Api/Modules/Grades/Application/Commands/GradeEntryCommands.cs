using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Modules.Grades.Domain;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Modules.Grades.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using static Jiaowu.Api.Modules.Grades.Domain.GradeRecordRules;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal sealed class GradeEntryCommands(
    AppDbContext db,
    GradeSheetAccess access,
    IStringLocalizer<SharedResource>? localizer)
{
    public Task<GradeCommandResult> CreateSheetAsync(
        GradeSheetRequest request,
        CancellationToken cancellationToken) =>
        ExecuteEntryAsync(
            () => CreateSheetCoreAsync(request, cancellationToken), cancellationToken);

    private async Task<GradeCommandResult> CreateSheetCoreAsync(
        GradeSheetRequest request,
        CancellationToken cancellationToken)
    {
        var items = BuildItems(request.Items);

        if (!GradeCalculator.AreWeightsValid(
                request.RegularWeight,
                request.FinalWeight,
                items))
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.CourseworkFinalExamAndComponentWeightsMustTotal100"));

        var task = await access.AccessibleTasks()
            .Include(x => x.Teachers)
            .ThenInclude(x => x.Teacher)
            .Include(x => x.Course)
            .FirstOrDefaultAsync(x => x.Id == request.TeachingTaskId, cancellationToken);
        if (task is null) return GradeEntryResult.NotFound;
        if (task.Status is not (TeachingTaskStatus.Published or TeachingTaskStatus.Closed))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.OnlyPublishedOrCompletedTeachingClassesCanHaveAGradeSheet"));
        if (!access.CanInitialize(task)) return GradeEntryResult.Forbidden;
        if (await db.GradeSheets.AnyAsync(
                x => x.TeachingTaskId == task.Id,
                cancellationToken))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.AGradeSheetAlreadyExistsForThisTeachingClass"));

        var studentIds = await TeachingTaskRosterQuery
            .ForTask(db, task.Id)
            .AsNoTracking()
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        if (studentIds.Count == 0)
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.TheTeachingClassHasNoEligibleStudentsForAGradeSheet"));

        // Applications can be approved before the grade sheet exists. Apply the
        // most recent approval when the student's initial record is created.
        var exemptions = await db.CourseExemptions.AsNoTracking()
            .Where(x => x.TeachingTaskId == task.Id && x.Status == ApprovalStatus.Approved)
            .Select(x => new { x.StudentId, x.ReviewedAt })
            .ToListAsync(cancellationToken);
        var deferred = await db.DeferredExams.AsNoTracking()
            .Where(x => x.TeachingTaskId == task.Id && x.Status == ApprovalStatus.Approved)
            .Select(x => new { x.StudentId, x.ReviewedAt })
            .ToListAsync(cancellationToken);
        var approvedStatuses = exemptions
            .Select(x => (x.StudentId, x.ReviewedAt, Status: GradeExamStatus.Exempt))
            .Concat(deferred.Select(x => (x.StudentId, x.ReviewedAt, Status: GradeExamStatus.Deferred)))
            .GroupBy(x => x.StudentId)
            .ToDictionary(x => x.Key, x => x.OrderByDescending(a => a.ReviewedAt).First().Status);
        var disqualifiedIds = await db.ExamEligibilityDecisions.AsNoTracking()
            .Where(x => x.TeachingTaskId == task.Id && x.Cancelled).Select(x => x.StudentId).ToListAsync(cancellationToken);
        foreach (var studentId in disqualifiedIds) approvedStatuses[studentId] = GradeExamStatus.Disqualified;

        var sheet = new GradeSheet
        {
            TeachingTaskId = task.Id,
            EvaluationMethod = task.Course!.GradeEvaluationMethod,
            RegularWeight = request.RegularWeight,
            FinalWeight = request.FinalWeight,
            Items = items,
            Records = studentIds.Select(studentId => new GradeRecord
            {
                StudentId = studentId,
                ExamStatus = approvedStatuses.GetValueOrDefault(studentId, GradeExamStatus.Normal),
                ItemScores = items.Select(item => new GradeItemScore
                {
                    GradeItemId = item.Id
                }).ToList()
            }).ToList()
        };
        db.GradeSheets.Add(sheet);
        return new GradeEntryResult(GradeEntryStatus.Created, sheet.Id);
    }

    public Task<GradeCommandResult> UpdateWeightsAsync(
        Guid id,
        GradeWeightsRequest request,
        CancellationToken cancellationToken) =>
        ExecuteEntryAsync(
            () => UpdateWeightsCoreAsync(id, request, cancellationToken), cancellationToken);

    private async Task<GradeCommandResult> UpdateWeightsCoreAsync(
        Guid id,
        GradeWeightsRequest request,
        CancellationToken cancellationToken)
    {
        var items = BuildItems(request.Items);

        if (!GradeCalculator.AreWeightsValid(
                request.RegularWeight,
                request.FinalWeight,
                items))
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.CourseworkFinalExamAndComponentWeightsMustTotal100"));

        var sheet = await access.ForEditing().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return GradeEntryResult.NotFound;
        if (!access.CanEditScores(sheet.TeachingTask!)) return GradeEntryResult.Forbidden;
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.TheGradeStructureCannotBeChangedInTheCurrentState"));
        if (sheet.Records.Any(record => record.ScoreSubmissions.Count != 0))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.TheGradeStructureCannotBeChangedAfterComponentsHaveBeenSubmitted"));

        sheet.RegularWeight = request.RegularWeight;
        sheet.FinalWeight = request.FinalWeight;

        var itemIdsToRemove = sheet.Items.Select(item => item.Id).ToHashSet();
        foreach (var record in sheet.Records)
        {
            var toRemove = record.ItemScores
                .Where(itemScore => itemIdsToRemove.Contains(itemScore.GradeItemId))
                .ToList();
            db.GradeItemScores.RemoveRange(toRemove);
            foreach (var removed in toRemove)
                record.ItemScores.Remove(removed);
        }

        db.GradeItems.RemoveRange(sheet.Items);
        // Replacement items already have GUIDs. Track them as inserts explicitly.
        foreach (var item in items)
            item.GradeSheetId = sheet.Id;
        sheet.Items = items;
        db.GradeItems.AddRange(items);
        foreach (var record in sheet.Records)
        {
            foreach (var item in items)
            {
                record.ItemScores.Add(new GradeItemScore { GradeItemId = item.Id });
            }
            Recalculate(sheet, record);
        }

        return new GradeEntryResult(GradeEntryStatus.Updated, id);
    }

    public Task<GradeCommandResult> UpdateRecordsAsync(
        Guid id,
        GradeRecordsRequest request,
        CancellationToken cancellationToken) =>
        ExecuteEntryAsync(
            () => UpdateRecordsCoreAsync(id, request, cancellationToken), cancellationToken);

    private async Task<GradeCommandResult> UpdateRecordsCoreAsync(
        Guid id,
        GradeRecordsRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await access.ForEditing().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return GradeEntryResult.NotFound;
        if (!access.CanEditScores(sheet.TeachingTask!)) return GradeEntryResult.Forbidden;
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.TheGradeSheetCannotBeChangedAfterSubmission"));

        var records = sheet.Records.ToDictionary(x => x.Id);
        if (request.Records.Select(x => x.Id).Distinct().Count() != request.Records.Count ||
            request.Records.Any(x => !records.ContainsKey(x.Id)))
            return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.TheRequestContainsInvalidOrDuplicateGradeRecords"));

        var scoreChanges = new List<(GradeItemScore Target, decimal? Score)>();
        var itemsById = sheet.Items.ToDictionary(item => item.Id);
        foreach (var item in request.Records)
        {
            if (!ValidScore(item.RegularScore) ||
                !ValidScore(item.FinalScore))
                return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.GradesMustBeBetween0And100"));
            if (item.Result.HasValue &&
                item.ExamStatus is GradeExamStatus.Normal or GradeExamStatus.Deferred or GradeExamStatus.Makeup &&
                !GradeCalculator.IsResultValid(sheet.EvaluationMethod, item.Result))
                return GradeEntryResult.Invalid(sheet.EvaluationMethod == GradeEvaluationMethod.PassFail
                    ? SharedResourceText.Get(localizer, "Grades.Errors.ForPassFailGradingSelectPassOrFail")
                    : sheet.EvaluationMethod == GradeEvaluationMethod.LetterGrade
                        ? SharedResourceText.Get(localizer, "Grades.Errors.ForLetterGradingSelectABCDOrE")
                        : SharedResourceText.Get(localizer, "Grades.Errors.LetterResultsCannotBeEnteredForPercentageGrading"));

            var record = records[item.Id];
            if (record.ExamStatus == GradeExamStatus.Disqualified || item.ExamStatus == GradeExamStatus.Disqualified)
                return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Messages.DisqualifiedGradeManagedByAttendance"));
            if (record.ScoreSubmissions.Count != 0 &&
                record.ExamStatus != item.ExamStatus)
                return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.ExamStatusCannotBeChangedAfterAComponentIsSubmitted"));
            if (HasSubmission(record, GradeScoreComponentType.RegularScore) &&
                record.RegularScore != item.RegularScore)
                return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.SubmittedCourseworkGradesCannotBeChanged"));
            if (HasSubmission(record, GradeScoreComponentType.FinalScore) &&
                record.FinalScore != item.FinalScore)
                return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.SubmittedFinalExamGradesCannotBeChanged"));
            if (HasSubmission(record, GradeScoreComponentType.FinalEvaluation) &&
                record.Result != item.Result)
                return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.SubmittedFinalEvaluationsCannotBeChanged"));
            if (record.ScoreSubmissions.Any(submission =>
                    submission.GradeSubmissionBatchId.HasValue) &&
                record.Notes != Normalize(item.Notes))
                return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.NotesCannotBeChangedAfterGradesEnterTheReviewAndPublicationProcess"));

            if (item.ItemScores is not null)
            {
                var scoreMap = record.ItemScores.ToDictionary(s => s.GradeItemId);
                foreach (var scoreEntry in item.ItemScores)
                {
                    if (!ValidScore(scoreEntry.Score))
                        return GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.ComponentGradesMustBeBetween0And100"));
                    if (!itemsById.TryGetValue(
                            scoreEntry.GradeItemId,
                            out var gradeItem) ||
                        !scoreMap.TryGetValue(
                            scoreEntry.GradeItemId,
                            out var existing))
                        continue;
                    if (HasSubmission(
                            record,
                            GradeScoreComponentType.GradeItemScore,
                            scoreEntry.GradeItemId) &&
                        existing.Score != scoreEntry.Score)
                        return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Messages.SubmittedItemCannotEdit", gradeItem.Name));
                    if (gradeItem.SourceType ==
                            GradeItemSourceType.ExperimentSummary &&
                        existing.Score != scoreEntry.Score)
                        return GradeEntryResult.Conflict(
                            SharedResourceText.Get("Grades.Messages.LabSnapshotCannotEdit", gradeItem.Name));
                    scoreChanges.Add((existing, scoreEntry.Score));
                }
            }
        }

        // A rejected batch must not leave tracked changes for a later SaveChanges.
        foreach (var (target, score) in scoreChanges)
            target.Score = score;
        foreach (var item in request.Records)
        {
            var record = records[item.Id];
            record.RegularScore = item.RegularScore;
            record.FinalScore = item.FinalScore;
            record.ExamStatus = item.ExamStatus;
            record.Result = item.ExamStatus is GradeExamStatus.Normal or GradeExamStatus.Deferred or GradeExamStatus.Makeup
                ? item.Result
                : null;
            record.Notes = Normalize(item.Notes);
            Recalculate(sheet, record);
        }
        return new GradeEntryResult(GradeEntryStatus.Updated, id);
    }

    private async Task<GradeCommandResult> ExecuteEntryAsync(
        Func<Task<GradeCommandResult>> change, CancellationToken cancellationToken)
    {
        try
        {
            return await GradeCommandTransaction.ExecuteAsync(db, change, cancellationToken);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 or 1451 or 1452 } or
                Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 1555 or 2067 or 787 })
        {
            return GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.TheGradeSheetAlreadyExistsOrItsStudentsOrTeachingClassHaveChanged"));
        }
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<GradeItem> BuildItems(IReadOnlyCollection<GradeItemRequest>? items) =>
        items?.Select((item, index) => new GradeItem
        {
            Name = item.Name.Trim(),
            Weight = item.Weight,
            SortOrder = index
        }).ToList() ?? [];
}
