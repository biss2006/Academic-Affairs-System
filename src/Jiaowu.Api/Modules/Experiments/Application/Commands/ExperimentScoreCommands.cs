using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Modules.Experiments.Contracts;
using Jiaowu.Api.Modules.Experiments.Domain;
using static Jiaowu.Api.Modules.Experiments.Domain.ExperimentScoreRules;

namespace Jiaowu.Api.Modules.Experiments.Application.Commands;

internal sealed class ExperimentScoreCommands(AppDbContext db, ExperimentScoreAccess access)
{
    public Task<ExperimentResult> CreateSheet(
        ExperimentGradeSheetRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CreateSheetCore(request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CreateSheetCore(
        ExperimentGradeSheetRequest request,
        CancellationToken cancellationToken)
    {
        var items = BuildItems(request.Items);
        if (!ExperimentGradeCalculator.AreWeightsValid(
                request.ContributionWeight,
                request.PassScore,
                items))
            return ExperimentResult.Invalid(
                SharedResourceText.Get("ExperimentGrades.Messages.InvalidRubricWeights"));

        var project = await access.Scope.ScopedProjects()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x =>
                x.Id == request.ExperimentProjectId,
                cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (project.Status is not (
                ExperimentProjectStatus.Published or
                ExperimentProjectStatus.Closed))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Sheet.ProjectMustBePublishedOrClosed"));
        if (!access.CanInitialize(project.TeachingTask!)) return ExperimentResult.Forbidden();
        if (await db.ExperimentGradeSheets.AnyAsync(x =>
                x.ExperimentProjectId == project.Id,
                cancellationToken))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Sheet.AlreadyExists"));

        var participants = await LoadParticipantsAsync(
            project,
            cancellationToken);
        if (participants.Count == 0)
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Sheet.NoStudentsToGrade"));

        var sheet = new ExperimentGradeSheet
        {
            ExperimentProjectId = project.Id,
            ContributionWeight = request.ContributionWeight,
            PassScore = request.PassScore,
            Items = items,
            Records = participants.Select(participant =>
                new ExperimentGradeRecord
                {
                    StudentId = participant.StudentId,
                    ExperimentSessionId = participant.SessionId,
                    ItemScores = items.Select(item =>
                        new ExperimentGradeItemScore
                        {
                            ExperimentGradeItemId = item.Id
                        }).ToList()
                }).ToList()
        };
        db.ExperimentGradeSheets.Add(sheet);
        return ExperimentResult.Created(new { sheet.Id });
    }

    public Task<ExperimentResult> UpdateSettings(
        Guid id,
        ExperimentGradeSettingsRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => UpdateSettingsCore(id, request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> UpdateSettingsCore(
        Guid id,
        ExperimentGradeSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var replacementItems = BuildItems(request.Items);
        if (!ExperimentGradeCalculator.AreWeightsValid(
                request.ContributionWeight,
                request.PassScore,
                replacementItems))
            return ExperimentResult.Invalid(
                SharedResourceText.Get("ExperimentGrades.Messages.InvalidRubricWeights"));

        var sheet = await access.Scope.ScopedSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return ExperimentResult.Missing();
        if (!access.CanEdit(sheet.ExperimentProject!.TeachingTask!)) return ExperimentResult.Forbidden();
        if (sheet.Status is not (
                ExperimentGradeSheetStatus.Draft or
                ExperimentGradeSheetStatus.Returned))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Settings.CannotEditCurrentState"));

        sheet.ContributionWeight = request.ContributionWeight;
        sheet.PassScore = request.PassScore;
        var existingItems = sheet.Items.ToList();
        var existingItemScores = sheet.Records
            .SelectMany(record => record.ItemScores)
            .ToList();

        // MySQL must see each replacement item before its score rows.  Do not
        // rely on a single mixed insert/delete batch to infer that order.
        db.ExperimentGradeItemScores.RemoveRange(existingItemScores);
        db.ExperimentGradeItems.RemoveRange(existingItems);
        foreach (var record in sheet.Records)
        {
            record.TotalScore = null;
            record.IsPassed = null;
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var item in replacementItems)
            item.ExperimentGradeSheetId = sheet.Id;
        db.ExperimentGradeItems.AddRange(replacementItems);
        await db.SaveChangesAsync(cancellationToken);

        db.ExperimentGradeItemScores.AddRange(
            sheet.Records.SelectMany(record => replacementItems.Select(item =>
                new ExperimentGradeItemScore
                {
                    ExperimentGradeRecordId = record.Id,
                    ExperimentGradeItemId = item.Id
                })));
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> UpdateRecords(
        Guid id,
        ExperimentGradeRecordsRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => UpdateRecordsCore(id, request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> UpdateRecordsCore(
        Guid id,
        ExperimentGradeRecordsRequest request,
        CancellationToken cancellationToken)
    {
        var sheet = await access.Scope.ScopedSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.ExperimentSession)
            .ThenInclude(x => x!.Instructors)
            .ThenInclude(x => x.Teacher)
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return ExperimentResult.Missing();
        if (!access.CanEdit(sheet.ExperimentProject!.TeachingTask!) &&
            !access.CanEditBoundSessionRecords(sheet, request.Records)) return ExperimentResult.Forbidden();
        if (sheet.Status is not (
                ExperimentGradeSheetStatus.Draft or
                ExperimentGradeSheetStatus.Returned))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Sheet.SubmittedCannotEdit"));

        var records = sheet.Records.ToDictionary(x => x.Id);
        if (request.Records.Select(x => x.Id).Distinct().Count() !=
                request.Records.Count ||
            request.Records.Any(x => !records.ContainsKey(x.Id)))
            return ExperimentResult.Invalid(SharedResourceText.Get("ExperimentGrades.Records.InvalidOrDuplicate"));
        var itemIds = sheet.Items.Select(x => x.Id).ToHashSet();
        foreach (var item in request.Records)
        {
            if (item.AttemptNumber is < 1 or > 20)
                return ExperimentResult.Invalid(SharedResourceText.Get("ExperimentGrades.Records.AttemptCountRange"));
            if (item.ItemScores.Select(x => x.ExperimentGradeItemId)
                    .Distinct().Count() != item.ItemScores.Count ||
                item.ItemScores.Any(x =>
                    !itemIds.Contains(x.ExperimentGradeItemId) ||
                    !ValidScore(x.Score)))
                return ExperimentResult.Invalid(SharedResourceText.Get("ExperimentGrades.Items.InvalidDuplicateOrOutOfRange"));

            var record = records[item.Id];
            record.ParticipationStatus = item.ParticipationStatus;
            record.SafetyViolation = item.SafetyViolation;
            record.AttemptNumber = item.AttemptNumber;
            record.SubmissionReference =
                Normalize(item.SubmissionReference);
            record.SubmittedAt = item.SubmittedAt;
            record.IsLate = item.IsLate;
            record.TeacherComment = Normalize(item.TeacherComment);
            var scores = record.ItemScores.ToDictionary(
                x => x.ExperimentGradeItemId);
            foreach (var score in item.ItemScores)
            {
                var target = scores[score.ExperimentGradeItemId];
                target.Score = score.Score;
                target.Comment = Normalize(score.Comment);
            }
            Recalculate(sheet, record);
        }
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> SyncParticipants(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => SyncParticipantsCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> SyncParticipantsCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var sheet = await access.Scope.ScopedSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return ExperimentResult.Missing();
        if (!access.CanEdit(sheet.ExperimentProject!.TeachingTask!)) return ExperimentResult.Forbidden();
        if (sheet.Status is not (
                ExperimentGradeSheetStatus.Draft or
                ExperimentGradeSheetStatus.Returned))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Participants.SubmittedCannotSync"));

        var expected = await LoadParticipantsAsync(
            sheet.ExperimentProject,
            cancellationToken);
        var expectedByStudent = expected.ToDictionary(x => x.StudentId);
        var existingByStudent = sheet.Records.ToDictionary(x => x.StudentId);
        var added = 0;
        var removed = 0;
        var retained = 0;
        var recordsToRemove = new List<ExperimentGradeRecord>();
        var recordsToAdd = new List<ExperimentGradeRecord>();

        foreach (var participant in expected)
        {
            if (existingByStudent.TryGetValue(
                    participant.StudentId,
                    out var record))
            {
                if (record.ParticipationStatus ==
                        ExperimentParticipationStatus.Pending &&
                    record.ItemScores.All(x => !x.Score.HasValue))
                    record.ExperimentSessionId = participant.SessionId;
                retained++;
                continue;
            }

            var newRecord = new ExperimentGradeRecord
            {
                ExperimentGradeSheetId = sheet.Id,
                StudentId = participant.StudentId,
                ExperimentSessionId = participant.SessionId
            };
            db.ExperimentGradeRecords.Add(newRecord);
            recordsToAdd.Add(newRecord);
            added++;
        }

        foreach (var record in sheet.Records
                     .Where(x => !expectedByStudent.ContainsKey(x.StudentId))
                     .ToList())
        {
            if (record.ParticipationStatus !=
                    ExperimentParticipationStatus.Pending ||
                record.ItemScores.Any(x => x.Score.HasValue))
            {
                retained++;
                continue;
            }

            db.ExperimentGradeItemScores.RemoveRange(record.ItemScores);
            recordsToRemove.Add(record);
            removed++;
        }

        if (recordsToRemove.Count > 0 || recordsToAdd.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            foreach (var record in recordsToRemove)
                sheet.Records.Remove(record);
            db.ExperimentGradeRecords.RemoveRange(recordsToRemove);
        }
        foreach (var record in recordsToAdd)
            foreach (var item in sheet.Items)
                record.ItemScores.Add(new ExperimentGradeItemScore
                {
                    ExperimentGradeItemId = item.Id
                });
        await db.SaveChangesAsync(cancellationToken);
        return ExperimentResult.Found(new
        {
            Added = added,
            Removed = removed,
            Retained = retained,
            Total = await db.ExperimentGradeRecords.CountAsync(
                x => x.ExperimentGradeSheetId == sheet.Id,
                cancellationToken)
        });
    }

    public Task<ExperimentResult> Submit(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => SubmitCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> SubmitCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var sheet = await LoadForWorkflowAsync(id, cancellationToken);
        if (sheet is null) return ExperimentResult.Missing();
        if (!access.CanEdit(sheet.ExperimentProject!.TeachingTask!)) return ExperimentResult.Forbidden();
        if (sheet.Status is not (
                ExperimentGradeSheetStatus.Draft or
                ExperimentGradeSheetStatus.Returned))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Sheet.DraftOrReturnedOnly"));
        if (sheet.Records.Count == 0)
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Sheet.NoStudentRecords"));

        foreach (var record in sheet.Records) Recalculate(sheet, record);
        if (sheet.Records.Any(x =>
                x.ParticipationStatus ==
                    ExperimentParticipationStatus.Pending))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Participants.StatusRequired"));
        if (sheet.Records.Any(x =>
                x.ParticipationStatus is
                    ExperimentParticipationStatus.Completed or
                    ExperimentParticipationStatus.Makeup &&
                !x.TotalScore.HasValue))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Items.RequiredMissing"));

        sheet.Status = ExperimentGradeSheetStatus.Submitted;
        sheet.SubmittedAt = DateTime.UtcNow;
        sheet.ReviewComment = null;
        await NotificationService.StageToRoleAsync(
            db,
            SystemRoles.CollegeAdmin,
            NotificationText.Resource("Notifications.Templates.ExperimentGrades.Pending"),
            NotificationText.Resource("Notifications.Templates.ExperimentGrades.PendingDetail", sheet.ExperimentProject!.Name),
            sheet.ExperimentProject.TeachingTask!.Course!.CollegeId,
            $"/experiment-grades?sheetId={sheet.Id}",
            cancellationToken,
            NotificationCategory.Grade);
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> Publish(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => PublishCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> PublishCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var sheet = await LoadForWorkflowAsync(id, cancellationToken);
        if (sheet is null) return ExperimentResult.Missing();
        if (!ExperimentRules.IsTaskOperable(sheet.ExperimentProject!.TeachingTask!))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Task.ArchivedReadOnly"));
        if (!access.IsPublisher()) return ExperimentResult.Forbidden();
        if (sheet.Status != ExperimentGradeSheetStatus.Approved)
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Publish.ApprovedOnly"));

        sheet.Status = ExperimentGradeSheetStatus.Published;
        sheet.PublishedAt = DateTime.UtcNow;
        // The aggregate query must see this publication before the transaction commits.
        await db.SaveChangesAsync(cancellationToken);
        await ExperimentGradeAggregationService.RefreshTeachingTaskAsync(
            db, sheet.ExperimentProject!.TeachingTaskId, cancellationToken);
        var userIds = await db.ExperimentGradeRecords
            .Where(x => x.ExperimentGradeSheetId == sheet.Id)
            .Select(x => x.Student!.UserId)
            .Where(x => x != null)
            .Select(x => x!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        NotificationService.StageToUserIds(
            db,
            userIds,
            NotificationText.Resource("Notifications.Templates.ExperimentGrades.Published"),
            NotificationText.Resource("Notifications.Templates.ExperimentGrades.PublishedDetail", sheet.ExperimentProject!.Name),
            "/experiment-grades",
            NotificationCategory.Grade);
        return ExperimentResult.Updated();
    }

    private async Task<ExperimentGradeSheet?> LoadForWorkflowAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        return await access.Scope.ScopedSheets()
            .Include(x => x.Items)
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Course)
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    private async Task<List<ExperimentParticipantSeed>> LoadParticipantsAsync(
        ExperimentProject project,
        CancellationToken cancellationToken)
    {
        if (project.ArrangementMode ==
            ExperimentArrangementMode.Centralized)
        {
            return await TeachingTaskRosterQuery
                .ForTask(db, project.TeachingTaskId)
                .AsNoTracking()
                .OrderBy(x => x.StudentNumber)
                .Select(x => new ExperimentParticipantSeed(x.Id, null))
                .ToListAsync(cancellationToken);
        }

        return await db.ExperimentBookings.AsNoTracking()
            .Where(x =>
                x.ExperimentProjectId == project.Id &&
                x.Status == ExperimentBookingStatus.Booked &&
                x.Student!.Status == StudentStatus.Active)
            .OrderBy(x => x.Student!.StudentNumber)
            .Select(x => new ExperimentParticipantSeed(
                x.StudentId,
                x.ExperimentSessionId))
            .ToListAsync(cancellationToken);
    }

    private static List<ExperimentGradeItem> BuildItems(
        IReadOnlyCollection<ExperimentGradeItemRequest>? requests) =>
        requests?.Select((item, index) => new ExperimentGradeItem
        {
            Name = item.Name.Trim(),
            Kind = item.Kind,
            Weight = item.Weight,
            SortOrder = index
        }).ToList() ?? [];

    private sealed record ExperimentParticipantSeed(
        Guid StudentId,
        Guid? SessionId);
}
