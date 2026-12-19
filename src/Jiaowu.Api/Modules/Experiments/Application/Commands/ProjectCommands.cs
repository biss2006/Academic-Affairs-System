using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Modules.Experiments.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using System.Text.Json;
using static Jiaowu.Api.Modules.Experiments.Domain.ExperimentRules;

namespace Jiaowu.Api.Modules.Experiments.Application.Commands;

internal sealed class ProjectCommands(
    AppDbContext db, ExperimentAccess access, IStringLocalizer<SharedResource>? localizer)
{
    public Task<ExperimentResult> CreateProject(
        ExperimentProjectRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CreateProjectCore(request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CreateProjectCore(
        ExperimentProjectRequest request,
        CancellationToken cancellationToken)
    {
        var task = await access.AccessibleTeachingTasks().AsNoTracking()
            .Include(x => x.AcademicTerm)
            .FirstOrDefaultAsync(x =>
                x.Id == request.TeachingTaskId &&
                x.Status == TeachingTaskStatus.Published,
                cancellationToken);
        if (task is null)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Task.Unavailable"));

        var problem = ValidateProjectRequest(request, task.AcademicTerm!);
        if (problem is not null) return ExperimentResult.Invalid(problem);
        var scheduleEntry = await ValidateScheduleEntryAsync(
            request, task.Id, cancellationToken);
        if (scheduleEntry.Problem is not null) return ExperimentResult.Invalid(scheduleEntry.Problem);

        var code = request.Code.Trim();
        if (await db.ExperimentProjects.AnyAsync(x =>
                x.TeachingTaskId == request.TeachingTaskId &&
                x.Code == code,
                cancellationToken))
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.DuplicateCode"));

        var project = new ExperimentProject
        {
            TeachingTaskId = request.TeachingTaskId,
            ScheduleEntryId = scheduleEntry.Entry?.Id,
            Code = code,
            Name = request.Name.Trim(),
            ArrangementMode = request.ArrangementMode,
            Description = Normalize(request.Description),
            Requirements = Normalize(request.Requirements),
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            SelectionStartsAt = NormalizeSelectionTime(request.SelectionStartsAt),
            SelectionEndsAt = NormalizeSelectionTime(request.SelectionEndsAt)
        };
        db.ExperimentProjects.Add(project);
        return ExperimentResult.Created(new { project.Id });
    }

    public Task<ExperimentResult> CreateProjects(
        ExperimentProjectBatchRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CreateProjectsCore(request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CreateProjectsCore(
        ExperimentProjectBatchRequest request,
        CancellationToken cancellationToken)
    {
        var taskIds = request.TeachingTaskIds
            .Where(x => x != Guid.Empty)
            .Distinct()
            .ToList();
        if (taskIds.Count == 0)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Task.Required"));
        if (taskIds.Count > 100)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Task.BatchLimit"));

        var tasks = await access.AccessibleTeachingTasks().AsNoTracking()
            .Include(x => x.AcademicTerm)
            .WhereIn(taskIds, x => x.Id)
            .Where(x => x.Status == TeachingTaskStatus.Published)
            .OrderBy(x => x.TaskNumber)
            .ToListAsync(cancellationToken);
        if (tasks.Count != taskIds.Count)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Task.BatchUnavailable"));

        var first = tasks[0];
        if (request.ArrangementMode == ExperimentArrangementMode.SelfScheduled && tasks.Any(x =>
                x.AcademicTermId != first.AcademicTermId ||
                x.CourseId != first.CourseId))
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Task.SameTermAndCourseRequired"));

        if (request.ArrangementMode == ExperimentArrangementMode.SelfScheduled &&
            request.ProjectCount is < 1 or > 100)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.GenerationCountRange"));

        var code = request.Code.Trim();
        var names = NormalizeBatchProjectNames(request.Names);
        var definitionCount = request.ArrangementMode == ExperimentArrangementMode.SelfScheduled
            ? request.ProjectCount
            : 1;
        if (request.ArrangementMode == ExperimentArrangementMode.SelfScheduled &&
            names is not null && names.Count != definitionCount)
            return ExperimentResult.Invalid(SharedResourceText.Get(localizer, "Experiments.Project.NameCountMismatch", names.Count));
        if (request.ArrangementMode == ExperimentArrangementMode.SelfScheduled &&
            taskIds.Count * definitionCount > 1000)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.TotalGenerationLimit"));

        var projectCodes = Enumerable.Range(1, definitionCount)
            .Select(index => ProjectCode(code, index, definitionCount))
            .ToList();
        if (projectCodes.Any(item => item.Length > 40))
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.CodePrefixTooLong"));
        if (request.ArrangementMode == ExperimentArrangementMode.SelfScheduled)
        {
            var conflictingTaskNumbers = await db.ExperimentProjects.AsNoTracking()
                .WhereIn(taskIds, x => x.TeachingTaskId)
                .Where(x => projectCodes.Contains(x.Code))
                .Select(x => x.TeachingTask!.TaskNumber)
                .OrderBy(x => x)
                .ToListAsync(cancellationToken);
            if (conflictingTaskNumbers.Count > 0)
                return ExperimentResult.Conflict(
                    SharedResourceText.Get("Experiments.Projects.DuplicateTaskCodes", code, string.Join(SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"), conflictingTaskNumbers)));
        }

        var scheduledEntries = request.ArrangementMode == ExperimentArrangementMode.Centralized
            ? await db.ScheduleEntries.AsNoTracking()
                .Where(x => x.SchedulePlan!.Status == SchedulePlanStatus.Published &&
                            x.Kind == ScheduleEntryKind.Experiment &&
                            x.ClassroomId.HasValue &&
                            taskIds.Contains(x.TeachingTaskId))
                .OrderBy(x => x.TeachingTaskId)
                .ThenBy(x => x.DayOfWeek)
                .ThenBy(x => x.StartPeriod)
                .ToListAsync(cancellationToken)
            : [];
        if (request.ArrangementMode == ExperimentArrangementMode.Centralized &&
            tasks.Any(task => scheduledEntries.All(entry => entry.TeachingTaskId != task.Id)))
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.LabClassesNeedScheduling"));

        var scheduledOccurrences = scheduledEntries
            .SelectMany(entry => Enumerable.Range(
                    entry.StartWeek,
                    entry.EndWeek - entry.StartWeek + 1)
                .Where(week => FreeClassroomRules.MatchesWeek(entry.WeekPattern, week))
                .Select(week => (Entry: entry, Week: week)))
            .ToList();

        var legacyProjects = scheduledEntries.Count > 0
            ? await db.ExperimentProjects
                .Where(x => x.Code == code && x.ScheduleEntryId.HasValue &&
                            x.ScheduleWeek == null &&
                            taskIds.Contains(x.TeachingTaskId))
                .ToListAsync(cancellationToken)
            : [];
        if (legacyProjects.Any(x => x.Status != ExperimentProjectStatus.Draft))
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.LegacyPublishedCannotSplit"));

        if (scheduledOccurrences.Count > 0)
        {
            var entryIds = scheduledOccurrences.Select(x => x.Entry.Id).Distinct().ToList();
            var existingOccurrences = await db.ExperimentProjects.AsNoTracking()
                .Where(x => x.Code == code && x.ScheduleEntryId.HasValue &&
                            x.ScheduleWeek.HasValue && entryIds.Contains(x.ScheduleEntryId.Value))
                .Select(x => new { ScheduleEntryId = x.ScheduleEntryId!.Value, ScheduleWeek = x.ScheduleWeek!.Value })
                .ToListAsync(cancellationToken);
            var existingKeys = existingOccurrences
                .Select(x => (x.ScheduleEntryId, x.ScheduleWeek))
                .ToHashSet();
            if (scheduledOccurrences.Any(x => existingKeys.Contains((x.Entry.Id, x.Week))))
                return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.DuplicateCodeAndWeek"));
        }

        var occurrencesByTask = scheduledOccurrences.ToLookup(item => item.Entry.TeachingTaskId);
        var firstWeekByEntry = scheduledOccurrences.GroupBy(item => item.Entry.Id)
            .ToDictionary(group => group.Key, group => group.Min(item => item.Week));
        var legacyByEntry = legacyProjects.ToLookup(item => item.ScheduleEntryId);
        var projects = new List<ExperimentProject>(tasks.Count * definitionCount);
        foreach (var task in tasks)
        {
            var item = request.ForTeachingTask(task.Id);
            var problem = ValidateProjectRequest(item, task.AcademicTerm!);
            if (problem is not null) return ExperimentResult.Invalid(problem);

            IEnumerable<(ScheduleEntry? Entry, int? Week)> taskOccurrences =
                request.ArrangementMode == ExperimentArrangementMode.Centralized
                    ? occurrencesByTask[task.Id]
                        .Select(item => ((ScheduleEntry?)item.Entry, (int?)item.Week))
                    : [(null, null)];
            foreach (var occurrence in taskOccurrences)
            {
                var scheduleEntry = occurrence.Entry;
                var legacy = scheduleEntry is null ? null : legacyByEntry[scheduleEntry.Id].SingleOrDefault();
                if (legacy is not null)
                {
                    var firstWeek = firstWeekByEntry[scheduleEntry!.Id];
                    if (occurrence.Week == firstWeek)
                    {
                        legacy.ScheduleWeek = occurrence.Week;
                        continue;
                    }
                }
                for (var definitionIndex = 1; definitionIndex <= definitionCount; definitionIndex++)
                {
                    projects.Add(new ExperimentProject
                    {
                        TeachingTaskId = task.Id,
                        ScheduleEntryId = occurrence.Entry?.Id,
                        ScheduleWeek = occurrence.Week,
                        Code = ProjectCode(code, definitionIndex, definitionCount),
                        Name = request.Name.Trim(),
                        ArrangementMode = request.ArrangementMode,
                        Description = Normalize(request.Description),
                        Requirements = Normalize(request.Requirements),
                        StartDate = request.StartDate,
                        EndDate = request.EndDate,
                        SelectionStartsAt = NormalizeSelectionTime(request.SelectionStartsAt),
                        SelectionEndsAt = NormalizeSelectionTime(request.SelectionEndsAt)
                    });
                }
            }
        }

        if (request.GenerateSequentialNames)
        {
            if (names is not null)
                return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.NamesNotAllowedWithSequence"));
            var width = Math.Max(2, (request.ArrangementMode == ExperimentArrangementMode.SelfScheduled
                ? definitionCount
                : projects.Count).ToString().Length);
            if (request.Name.Trim().Length + width + 1 > 120)
                return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.NamePrefixTooLong"));
            for (var index = 0; index < projects.Count; index++)
            {
                var number = request.ArrangementMode == ExperimentArrangementMode.SelfScheduled
                    ? index % definitionCount + 1
                    : index + 1;
                projects[index].Name = $"{request.Name.Trim()} {number.ToString($"D{width}")}";
            }
        }
        else if (names is not null)
        {
            if (names.Any(name => string.IsNullOrWhiteSpace(name) || name.Length > 120))
                return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.NameLength"));
            var expectedNameCount = request.ArrangementMode == ExperimentArrangementMode.SelfScheduled
                ? definitionCount
                : projects.Count;
            if (names.Count != expectedNameCount)
                return ExperimentResult.Invalid(SharedResourceText.Get(localizer, "Experiments.Project.NameCountMismatchWithGenerated", names.Count, projects.Count));
            for (var index = 0; index < projects.Count; index++)
                projects[index].Name = names[request.ArrangementMode == ExperimentArrangementMode.SelfScheduled
                    ? index % definitionCount
                    : index];
        }

        db.ExperimentProjects.AddRange(projects);
        return ExperimentResult.Created(new
        {
            Count = projects.Count,
            ProjectIds = projects.Select(x => x.Id)
        });
    }

    public Task<ExperimentResult> UpdateProject(
        Guid id,
        ExperimentProjectRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => UpdateProjectCore(id, request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> UpdateProjectCore(
        Guid id,
        ExperimentProjectRequest request,
        CancellationToken cancellationToken)
    {
        var project = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.AcademicTerm)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (!IsTaskOperable(project.TeachingTask!))
            return ExperimentResult.Archived();
        if (project.Status != ExperimentProjectStatus.Draft)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.DraftOnlyForEdit"));
        if (project.TeachingTaskId != request.TeachingTaskId)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.TaskCannotChange"));

        var problem = ValidateProjectRequest(
            request,
            project.TeachingTask!.AcademicTerm!);
        if (problem is not null) return ExperimentResult.Invalid(problem);
        var scheduleEntry = await ValidateScheduleEntryAsync(
            request, project.TeachingTaskId, cancellationToken);
        if (scheduleEntry.Problem is not null) return ExperimentResult.Invalid(scheduleEntry.Problem);

        var code = request.Code.Trim();
        if (await db.ExperimentProjects.AnyAsync(x =>
                x.Id != id &&
                x.TeachingTaskId == request.TeachingTaskId &&
                x.Code == code,
                cancellationToken))
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.DuplicateCode"));

        project.Code = code;
        project.Name = request.Name.Trim();
        project.ArrangementMode = request.ArrangementMode;
        project.ScheduleEntryId = scheduleEntry.Entry?.Id;
        project.Description = Normalize(request.Description);
        project.Requirements = Normalize(request.Requirements);
        project.StartDate = request.StartDate;
        project.EndDate = request.EndDate;
        project.SelectionStartsAt = NormalizeSelectionTime(request.SelectionStartsAt);
        project.SelectionEndsAt = NormalizeSelectionTime(request.SelectionEndsAt);
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> DeleteProject(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => DeleteProjectCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> DeleteProjectCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var project = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (!IsTaskOperable(project.TeachingTask!))
            return ExperimentResult.Archived();
        if (project.Status != ExperimentProjectStatus.Draft)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.DraftOnlyForDelete"));

        db.ExperimentProjects.Remove(project);
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> CorrectPublishedProjectDetails(
        Guid id,
        PublishedExperimentProjectCorrectionRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CorrectPublishedProjectDetailsCore(id, request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CorrectPublishedProjectDetailsCore(
        Guid id,
        PublishedExperimentProjectCorrectionRequest request,
        CancellationToken cancellationToken)
    {
        var project = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (!IsTaskOperable(project.TeachingTask!))
            return ExperimentResult.Archived();
        if (project.Status != ExperimentProjectStatus.Published)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.PublishedOnlyForContentEdit"));
        if (!access.CanCorrectPublishedProject(project.TeachingTask!)) return ExperimentResult.Forbidden();
        if (string.IsNullOrWhiteSpace(request.Name))
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.NameRequired"));

        var changed = project.Name != request.Name.Trim() ||
                      project.Description != Normalize(request.Description) ||
                      project.Requirements != Normalize(request.Requirements);
        project.Name = request.Name.Trim();
        project.Description = Normalize(request.Description);
        project.Requirements = Normalize(request.Requirements);
        if (changed)
            await NotifyProjectCorrectionAsync(project, cancellationToken);
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> UpdateProjectNames(
        ExperimentProjectBatchNamesRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => UpdateProjectNamesCore(request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> UpdateProjectNamesCore(
        ExperimentProjectBatchNamesRequest request,
        CancellationToken cancellationToken)
    {
        var ids = ValidateBulkProjectIds(request.ProjectIds);
        if (ids is null) return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.SelectionCountRange"));

        var names = NormalizeBatchProjectNames(request.Names);
        if (names is null || names.Count != ids.Count || names.Any(name => string.IsNullOrWhiteSpace(name) || name.Length > 120))
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.NamePerSelectionRequired"));

        var projects = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(cancellationToken);
        if (projects.Count != ids.Count) return ExperimentResult.Missing();
        if (projects.Any(x => x.Status != ExperimentProjectStatus.Draft))
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.BulkRenameDraftOnly"));
        if (projects.Any(x => !IsTaskOperable(x.TeachingTask!)))
            return ExperimentResult.Archived();

        var projectsById = projects.ToDictionary(x => x.Id);
        for (var index = 0; index < ids.Count; index++)
            projectsById[ids[index]].Name = names[index];

        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> DeleteProjects(
        ExperimentProjectBulkRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => DeleteProjectsCore(request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> DeleteProjectsCore(
        ExperimentProjectBulkRequest request,
        CancellationToken cancellationToken)
    {
        var ids = ValidateBulkProjectIds(request.ProjectIds);
        if (ids is null) return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.SelectionCountRange"));
        var projects = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(cancellationToken);
        if (projects.Count != ids.Count) return ExperimentResult.Missing();
        if (projects.Any(x => x.Status != ExperimentProjectStatus.Draft))
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.BulkDeleteDraftOnly"));
        if (projects.Any(x => !IsTaskOperable(x.TeachingTask!)))
            return ExperimentResult.Archived();

        db.ExperimentProjects.RemoveRange(projects);
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> PublishProject(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => PublishProjectCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> PublishProjectCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var project = await access.ScopedProjects()
            .Include(x => x.Sessions)
            .ThenInclude(x => x.Instructors)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (PublicationError(project) is { } error)
            return ExperimentResult.Conflict(SharedResourceText.Get(error));
        await ExperimentPublication.StageAsync(db, access, project, cancellationToken);
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> PublishProjects(
        ExperimentProjectBulkRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => PublishProjectsCore(request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> PublishProjectsCore(
        ExperimentProjectBulkRequest request,
        CancellationToken cancellationToken)
    {
        var ids = ValidateBulkProjectIds(request.ProjectIds);
        if (ids is null) return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.SelectionCountRange"));
        var projects = await access.ScopedProjects().AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.TeachingTask!.Status })
            .ToListAsync(cancellationToken);
        if (projects.Count != ids.Count)
            return ExperimentResult.Missing();
        if (projects.Any(x => x.Status != TeachingTaskStatus.Published))
            return ExperimentResult.Archived();
        var userId = access.Scope.UserId;
        if (userId == Guid.Empty) return ExperimentResult.Forbidden();
        var job = new ExamPublishJob
        {
            Kind = ExamPublishJobKind.ExperimentProjects,
            PlanId = ids[0],
            RequestedByUserId = userId,
            ProjectIdsJson = JsonSerializer.Serialize(ids),
            CurrentStep = "Experiments.Job.Queued"
        };
        db.ExamPublishJobs.Add(job);
        db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
            BackgroundJobKind.ExamPublish, job.Id));
        return ExperimentResult.Queued(new { JobId = job.Id, Status = job.Status, Message = SharedResourceText.Get("Experiments.Messages.PublishQueued") });
    }

    public Task<ExperimentResult> CloseProject(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CloseProjectCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CloseProjectCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var project = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (!IsTaskOperable(project.TeachingTask!))
            return ExperimentResult.Archived();
        if (project.Status != ExperimentProjectStatus.Published)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.PublishedOnlyForClose"));
        project.Status = ExperimentProjectStatus.Closed;
        project.ClosedAt = DateTime.UtcNow;
        return ExperimentResult.Updated();
    }

    private async Task NotifyProjectCorrectionAsync(
        ExperimentProject project,
        CancellationToken cancellationToken)
    {
        var userIds = await access.RosterUserIdsAsync(project.TeachingTaskId, cancellationToken);
        if (userIds.Count == 0) return;
        NotificationService.StageToUserIds(
            db,
            userIds,
            NotificationText.Resource("Notifications.Templates.Experiments.ProjectUpdated"),
            NotificationText.Resource("Notifications.Templates.Experiments.ProjectUpdatedDetail", project.TeachingTask!.Course!.Name, project.Name),
            "/experiments",
            NotificationCategory.Schedule);
    }

    private static List<Guid>? ValidateBulkProjectIds(IReadOnlyList<Guid>? projectIds)
    {
        var ids = projectIds?.Where(x => x != Guid.Empty).Distinct().ToList();
        return ids is { Count: > 0 and <= 100 } ? ids : null;
    }

    private string? ValidateProjectRequest(
        ExperimentProjectRequest request,
        AcademicTerm term)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
            return SharedResourceText.Get(localizer, "Experiments.Project.CodeRequired");
        if (string.IsNullOrWhiteSpace(request.Name))
            return SharedResourceText.Get(localizer, "Experiments.Project.NameRequired");
        if (!Enum.IsDefined(request.ArrangementMode))
            return SharedResourceText.Get(localizer, "Experiments.Project.ArrangementModeInvalid");
        if (request.StartDate > request.EndDate)
            return SharedResourceText.Get(localizer, "Experiments.Project.DateRangeInvalid");
        if (request.ArrangementMode == ExperimentArrangementMode.SelfScheduled &&
            request.SelectionStartsAt.HasValue != request.SelectionEndsAt.HasValue)
            return SharedResourceText.Get(localizer, "Experiments.Project.EnrollmentTimesRequiredTogether");
        if (request.SelectionStartsAt.HasValue && request.SelectionEndsAt.HasValue &&
            request.SelectionStartsAt >= request.SelectionEndsAt)
            return SharedResourceText.Get(localizer, "Experiments.Project.EnrollmentTimeRangeInvalid");
        if (request.StartDate < term.StartDate ||
            request.EndDate > term.EndDate)
            return SharedResourceText.Get(localizer, "Experiments.Project.DatesOutsideTerm");
        return null;
    }

    private async Task<(ScheduleEntry? Entry, string? Problem)> ValidateScheduleEntryAsync(
        ExperimentProjectRequest request,
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        if (request.ArrangementMode == ExperimentArrangementMode.SelfScheduled)
            return request.ScheduleEntryId.HasValue
                ? (null, SharedResourceText.Get("Experiments.Project.SelfScheduledBinding"))
                : (null, null);
        if (!request.ScheduleEntryId.HasValue)
            return (null, SharedResourceText.Get("Experiments.Project.CentralizedBinding"));

        var entry = await db.ScheduleEntries
            .Include(x => x.SchedulePlan)
            .FirstOrDefaultAsync(x => x.Id == request.ScheduleEntryId, cancellationToken);
        if (entry is null || entry.SchedulePlan!.Status != SchedulePlanStatus.Published ||
            entry.Kind != ScheduleEntryKind.Experiment || !entry.ClassroomId.HasValue ||
            entry.TeachingTaskId != teachingTaskId)
            return (null, SharedResourceText.Get("Experiments.Project.InvalidScheduleEntry"));
        if (!await access.AccessibleTeachingTasks().AnyAsync(x => x.Id == teachingTaskId, cancellationToken))
            return (null, SharedResourceText.Get("Experiments.Task.OutsideScope"));
        return (entry, null);
    }
}
