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

internal sealed partial class ProjectCommands
{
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
}
