using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Modules.Scheduling.Domain;
using System.Diagnostics.CodeAnalysis;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

public sealed class SchedulePlanPublisher(AppDbContext db)
{
    public async Task<SchedulePlan> ValidateAsync(
        Guid planId,
        Func<int, string, CancellationToken, Task>? reportProgress,
        CancellationToken cancellationToken)
    {
        var plan = await db.SchedulePlans
            .AsSplitQuery()
            .Include(x => x.Entries)
            .ThenInclude(x => x.Classroom)
            .ThenInclude(x => x!.Building)
            .Include(x => x.Entries)
            .ThenInclude(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .Include(x => x.Entries)
            .ThenInclude(x => x.TeachingTask)
            .ThenInclude(x => x!.Classes)
            .ThenInclude(x => x.AdministrativeClass)
            .ThenInclude(x => x!.Students.Where(student => student.Status == StudentStatus.Active))
            .FirstOrDefaultAsync(x => x.Id == planId, cancellationToken)
            ?? throw new ScheduleJobException(NotificationText.Resource("Schedules.Job.DraftUnavailable"));

        if (plan.Status != SchedulePlanStatus.Draft)
            throw new ScheduleJobException(NotificationText.Resource("Schedules.Plan.PublishDraftOnly"));
        if (plan.Entries.Count == 0)
            throw new ScheduleJobException(
                NotificationText.Resource("Schedules.Plan.EntryRequired"));

        if (reportProgress is not null) await reportProgress(1, "Schedules.Job.CheckEntries", cancellationToken);
        var activePeriods = (await db.ScheduleTimeSlots.AsNoTracking()
                .Where(x => x.AcademicTermId == plan.AcademicTermId && x.IsEnabled)
                .Select(x => x.PeriodNumber)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        if (activePeriods.Count == 0)
            throw new ScheduleJobException(
                NotificationText.Resource("Schedules.Term.PeriodsRequired"));

        var taskIds = plan.Entries.Select(x => x.TeachingTaskId).Distinct().ToList();
        var constraints = await db.TeachingTaskScheduleConstraints.AsNoTracking()
            .WhereIn(taskIds, x => x.TeachingTaskId)
            .Include(x => x.AllowedClassrooms)
            .Include(x => x.AllowedExperimentClassrooms)
            .ToDictionaryAsync(x => x.TeachingTaskId, cancellationToken);

        foreach (var entry in plan.Entries)
        {
            ValidateEntry(plan, entry, activePeriods, constraints);
        }

        if (reportProgress is not null) await reportProgress(2, "Schedules.Job.CheckTasks", cancellationToken);
        var requiredTasks = await db.TeachingTasks.AsNoTracking()
            .Where(x =>
                x.AcademicTermId == plan.AcademicTermId &&
                x.Status == TeachingTaskStatus.Published &&
                x.SchedulingMode == TeachingTaskSchedulingMode.Standard)
            .Select(x => new
            {
                x.Id,
                x.TaskNumber,
                x.Name,
                CourseTotalHours = x.Course!.TotalHours,
                CoursePracticeHours = x.Course.PracticeHours
            })
            .ToListAsync(cancellationToken);
        var scheduledHours = plan.Entries
            .GroupBy(x => new { x.TeachingTaskId, x.Kind })
            .ToDictionary(
                group => (group.Key.TeachingTaskId, group.Key.Kind),
                group => group.Sum(TeachingTaskHours.ScheduledHours));
        foreach (var task in requiredTasks)
        {
            var targets = new[]
            {
                (Kind: ScheduleEntryKind.Lecture,
                    Hours: TeachingTaskHours.RegularScheduleHours(task.CourseTotalHours, task.CoursePracticeHours),
                    Label: "Schedules.Entry.Kind.Theory"),
                (Kind: ScheduleEntryKind.Experiment,
                    Hours: Math.Max(0, task.CoursePracticeHours),
                    Label: "Schedules.Entry.Kind.Experiment")
            };
            foreach (var target in targets)
            {
                var actual = scheduledHours.GetValueOrDefault((task.Id, target.Kind));
                if (actual == target.Hours) continue;
                throw new ScheduleJobException(
                    NotificationText.Resource("Schedules.Job.HoursMismatch", task.TaskNumber, task.Name,
                        NotificationText.Resource(target.Label), target.Hours, actual));
            }
        }

        if (reportProgress is not null) await reportProgress(3, "Schedules.Job.CheckConflicts", cancellationToken);
        var conflict = ScheduleConflictRules.FindConflict(plan.Entries.ToList());
        if (conflict is not null)
            throw new ScheduleJobException(NotificationText.Resource("Schedules.Job.Conflict",
                conflict.Value.First, conflict.Value.Second, NotificationText.Resource(conflict.Value.Reason)));

        if (reportProgress is not null) await reportProgress(4, "Schedules.Job.Write", cancellationToken);
        return plan;
    }

    private static void ValidateEntry(
        SchedulePlan plan,
        ScheduleEntry entry,
        HashSet<int> activePeriods,
        IReadOnlyDictionary<Guid, TeachingTaskScheduleConstraint> constraints)
    {
        var task = entry.TeachingTask;
        if (entry.StartWeek > entry.EndWeek)
            Fail(entry, NotificationText.Resource("Schedules.Entry.InvalidWeekRange"));
        if (Enumerable.Range(entry.StartPeriod, entry.PeriodCount)
            .Any(period => !activePeriods.Contains(period)))
            Fail(entry, NotificationText.Resource("Schedules.Entry.InvalidPeriods"));
        if (task is null ||
            task.Status != TeachingTaskStatus.Published ||
            task.AcademicTermId != plan.AcademicTermId)
            Fail(entry, NotificationText.Resource("Schedules.Entry.PublishedTasksSameTerm"));
        if (task.SchedulingMode == TeachingTaskSchedulingMode.Flexible)
            Fail(entry, NotificationText.Resource("Schedules.Entry.FlexibleCourseNoPeriods"));
        if (entry.StartWeek < task.StartWeek || entry.EndWeek > task.EndWeek)
            Fail(entry, NotificationText.Resource("Schedules.Entry.WeeksOutsideTask"));

        constraints.TryGetValue(entry.TeachingTaskId, out var constraint);
        var requiresClassroom = entry.Kind == ScheduleEntryKind.Experiment ||
                                constraint?.RequiresClassroom != false;
        if (requiresClassroom && entry.ClassroomId is null)
            Fail(entry, NotificationText.Resource("Schedules.Entry.ClassroomRequired"));
        if (!requiresClassroom && entry.ClassroomId is not null)
            Fail(entry, NotificationText.Resource("Schedules.Entry.ClassroomNotAllowed"));

        var allowedDays = ScheduleRules.ParseDays(constraint?.AllowedDayOfWeeks);
        if (allowedDays.Count > 0 && !allowedDays.Contains(entry.DayOfWeek))
            Fail(entry, NotificationText.Resource("Schedules.Entry.InvalidWeekday"));
        if (constraint?.EarliestPeriod is int earliest &&
            entry.StartPeriod < earliest)
            Fail(entry, NotificationText.Resource("Schedules.Entry.EarliestPeriod", earliest));
        if (constraint?.LatestPeriod is int latest &&
            entry.StartPeriod + entry.PeriodCount - 1 > latest)
            Fail(entry, NotificationText.Resource("Schedules.Entry.LatestPeriod", latest));

        var classroom = entry.Classroom;
        if (entry.ClassroomId.HasValue)
        {
            if (classroom is null || !classroom.IsEnabled)
                Fail(entry, NotificationText.Resource("Schedules.Entry.ClassroomUnavailable"));
            if (entry.Kind != ScheduleEntryKind.Experiment &&
                constraint?.RequiredCampusId is Guid campusId &&
                classroom.Building!.CampusId != campusId)
                Fail(entry, NotificationText.Resource("Schedules.Entry.WrongCourseCampus"));
            if (entry.Kind != ScheduleEntryKind.Experiment &&
                constraint?.RequiredBuildingId is Guid buildingId &&
                classroom.BuildingId != buildingId)
                Fail(entry, NotificationText.Resource("Schedules.Entry.WrongCourseBuilding"));
            if (entry.Kind == ScheduleEntryKind.Experiment &&
                constraint?.ExperimentRequiredCampusId is Guid experimentCampusId &&
                classroom.Building!.CampusId != experimentCampusId)
                Fail(entry, NotificationText.Resource("Schedules.Entry.WrongExperimentCampus"));
            if (entry.Kind == ScheduleEntryKind.Experiment &&
                constraint?.ExperimentRequiredBuildingId is Guid experimentBuildingId &&
                classroom.BuildingId != experimentBuildingId)
                Fail(entry, NotificationText.Resource("Schedules.Entry.WrongExperimentBuilding"));
            var allowedClassroomIds = constraint?.AllowedClassrooms
                .Select(x => x.ClassroomId)
                .ToHashSet() ?? [];
            if (entry.Kind != ScheduleEntryKind.Experiment && allowedClassroomIds.Count > 0 &&
                !allowedClassroomIds.Contains(classroom.Id))
                Fail(entry, NotificationText.Resource("Schedules.Entry.ClassroomOutsideAllowedSet"));
            var allowedExperimentClassroomIds = constraint?.AllowedExperimentClassrooms
                .Select(x => x.ClassroomId)
                .ToHashSet() ?? [];
            if (entry.Kind == ScheduleEntryKind.Experiment &&
                allowedExperimentClassroomIds.Count > 0 &&
                !allowedExperimentClassroomIds.Contains(classroom.Id))
                Fail(entry, NotificationText.Resource("Schedules.Entry.VenueOutsideAllowedSet"));
            if (entry.Kind == ScheduleEntryKind.Experiment &&
                constraint?.AllowedExperimentVenueNatures is { } allowedNatures &&
                allowedNatures != 0 &&
                (classroom.TeachingVenueNature & allowedNatures) == 0)
                Fail(entry, NotificationText.Resource("Schedules.Entry.VenueNatureNotAllowed"));
        }

        var studentCount = task.Classes.Sum(x =>
            x.AdministrativeClass!.Students.Count(student =>
                student.Status == StudentStatus.Active));
        var requiredCapacity = Math.Max(task.Capacity, studentCount);
        if (classroom is not null && requiredCapacity > classroom.Capacity)
        {
            Fail(entry, NotificationText.Resource("Schedules.Job.Capacity", requiredCapacity, classroom.Capacity));
        }
    }

    [DoesNotReturn]
    private static void Fail(ScheduleEntry entry, NotificationText message)
    {
        var name = entry.TeachingTask?.Name ?? entry.TeachingTaskId.ToString();
        throw new ScheduleJobException(NotificationText.Resource("Schedules.Job.EntryError", name, message));
    }
}
