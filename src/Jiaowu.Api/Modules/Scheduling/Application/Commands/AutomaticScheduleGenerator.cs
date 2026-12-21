using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Modules.Scheduling.Domain;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

public sealed class AutomaticScheduleGenerator(AppDbContext db)
{
    public Task<AutomaticScheduleResult> GenerateAsync(
        SchedulePlan plan,
        CancellationToken cancellationToken) =>
        GenerateAsync(plan, null, true, cancellationToken);

    public async Task<AutomaticScheduleResult> GenerateAsync(
        SchedulePlan plan,
        Func<AutomaticScheduleProgress, CancellationToken, Task>? reportProgress,
        bool saveChanges,
        CancellationToken cancellationToken)
    {
        var timeSlots = await db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.AcademicTermId == plan.AcademicTermId)
            .OrderBy(x => x.PeriodNumber)
            .ToListAsync(cancellationToken);
        var activePeriods = timeSlots.Where(x => x.IsEnabled).Select(x => x.PeriodNumber).ToHashSet();
        if (activePeriods.Count == 0)
            return new(0, 0, [SharedResourceText.Get("Schedules.Term.PeriodsRequired")])
            {
                Diagnostics = [NotificationText.Resource("Schedules.Term.PeriodsRequired")]
            };

        var tasks = await db.TeachingTasks
             .Where(x =>
                 x.AcademicTermId == plan.AcademicTermId &&
                 x.Status == TeachingTaskStatus.Published &&
                 x.SchedulingMode == TeachingTaskSchedulingMode.Standard)
            .Include(x => x.Teachers)
            .Include(x => x.Classes)
            .ThenInclude(x => x.AdministrativeClass)
            .ThenInclude(x => x!.Students)
            .Include(x => x.Course)
            .OrderByDescending(x => x.Classes.Count + x.Teachers.Count)
            .ThenByDescending(x => x.Capacity)
            .ThenBy(x => x.TaskNumber)
            .ToListAsync(cancellationToken);
        var taskIds = tasks.Select(task => task.Id).ToArray();
        var constraints = await db.TeachingTaskScheduleConstraints.AsNoTracking()
            .WhereIn(taskIds, x => x.TeachingTaskId)
            .Include(x => x.AllowedClassrooms)
            .Include(x => x.AllowedExperimentClassrooms)
            .ToDictionaryAsync(x => x.TeachingTaskId, cancellationToken);
        var classrooms = await db.Classrooms.AsNoTracking()
            .Where(x => x.IsEnabled && x.AvailabilityStatus == ClassroomAvailabilityStatus.Normal)
            .Include(x => x.Building)
            .OrderBy(x => x.Capacity)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);
        var entries = await db.ScheduleEntries
            .Where(x => x.SchedulePlanId == plan.Id)
            .Include(x => x.Classroom)
            .ThenInclude(x => x!.Building)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Classes)
            .ToListAsync(cancellationToken);
        var optimization = await db.ScheduleOptimizationSettings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.AcademicTermId == plan.AcademicTermId, cancellationToken)
            ?? ScheduleOptimizationSettings.CreateDefault(plan.AcademicTermId);

        if (reportProgress is not null)
        {
            await reportProgress(
                new(tasks.Count, 0, 0, 0),
                cancellationToken);
        }

        var optimizer = new GeneticScheduleOptimizer(
            plan.Id,
            tasks,
            constraints,
            activePeriods,
            timeSlots,
            classrooms,
            entries,
            optimization);
        var result = await optimizer.OptimizeAsync(
            async (currentGeneration, totalGenerations, progressCancellationToken) =>
            {
                if (reportProgress is not null)
                {
                    await reportProgress(
                        new(tasks.Count, 0, 0, 0, currentGeneration, totalGenerations),
                        progressCancellationToken);
                }
            },
            cancellationToken);
        foreach (var entry in result.Entries)
            entry.Notes = SharedResourceText.GetDefault(entry.Kind == ScheduleEntryKind.Experiment
                ? "Schedules.Auto.ExperimentNote" : "Schedules.Auto.LectureNote");
        if (saveChanges) db.ScheduleEntries.AddRange(result.Entries);
        var messages = result.Messages.Select(Describe).ToArray();

        if (reportProgress is not null)
        {
            await reportProgress(
                new(
                    tasks.Count,
                    tasks.Count,
                    result.Entries.Count,
                    result.CompletedTasks,
                    result.TotalGenerations,
                    result.TotalGenerations),
                cancellationToken);
        }
        if (result.Entries.Count > 0 && saveChanges)
            await db.SaveChangesAsync(cancellationToken);
        return new(
            result.Entries.Count,
            result.CompletedTasks,
            messages.Select(x => x.Render(System.Globalization.CultureInfo.CurrentUICulture)).ToArray(),
            tasks.Count,
            tasks.Count,
            result.TotalGenerations) { Diagnostics = messages, Entries = result.Entries };
    }

    private static NotificationText Describe(ScheduleIssue issue)
    {
        var lab = issue.Kind == ScheduleEntryKind.Experiment;
        return issue.Target is int target
            ? NotificationText.Resource("Schedules.Auto.Excess", issue.Number, issue.Name,
                NotificationText.Resource(lab ? "Schedules.Entry.Kind.Experiment" : "Schedules.Entry.Kind.Theory"),
                issue.Hours, target)
            : NotificationText.Resource(lab ? "Schedules.Auto.MissingLab" : "Schedules.Auto.MissingLecture",
                issue.Number, issue.Name, issue.Hours);
    }
}

public sealed record AutomaticScheduleResult(
    int CreatedEntries,
    int CompletedTasks,
    IReadOnlyList<string> Messages,
    int TotalTasks = 0,
    int ProcessedTasks = 0,
    int TotalGenerations = 0)
{
    internal IReadOnlyList<ScheduleEntry> Entries { get; init; } = [];
    internal NotificationText[] Diagnostics { get; init; } = [];
}

public sealed record AutomaticScheduleProgress(
    int TotalTasks,
    int ProcessedTasks,
    int CreatedEntries,
    int CompletedTasks,
    int CurrentGeneration = 0,
    int TotalGenerations = 0);
