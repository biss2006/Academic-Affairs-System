using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.Scheduling.Domain;
using Jiaowu.Api.Infrastructure.Teaching;
using static Jiaowu.Api.Modules.Scheduling.Application.Commands.ScheduleDrafts;
using static Jiaowu.Api.Modules.Scheduling.Domain.ScheduleRules;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed class ScheduleEntryCommands(AppDbContext db, IStringLocalizer<SharedResource>? localizer)
{
    private readonly ScheduleDrafts drafts = new(db);

    public Task<ScheduleResult> CreateEntry(
        Guid planId,
        ScheduleEntryRequest request,
        CancellationToken cancellationToken) =>
        ScheduleTransaction.ExecuteAsync(db, () => CreateEntryCore(planId, request, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> CreateEntryCore(
        Guid planId,
        ScheduleEntryRequest request,
        CancellationToken cancellationToken)
    {
        if (await drafts.HasActiveScheduleJobAsync(planId, cancellationToken))
            return ScheduleJobRunningProblem();
        var plan = await drafts.DraftPlanAsync(planId, cancellationToken);
        if (plan is null) return ScheduleResult.Missing();
        var validation = await ValidateEntryAsync(plan, null, request, cancellationToken);
        if (validation is not null) return validation;
        var entry = CreateEntryEntity(planId, request);
        db.ScheduleEntries.Add(entry);
        return ScheduleResult.Created(entry.Id);
    }

    public Task<ScheduleResult> UpdateEntry(
        Guid planId,
        Guid entryId,
        ScheduleEntryRequest request,
        CancellationToken cancellationToken) =>
        ScheduleTransaction.ExecuteAsync(db, () => UpdateEntryCore(planId, entryId, request, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> UpdateEntryCore(
        Guid planId,
        Guid entryId,
        ScheduleEntryRequest request,
        CancellationToken cancellationToken)
    {
        if (await drafts.HasActiveScheduleJobAsync(planId, cancellationToken))
            return ScheduleJobRunningProblem();
        var plan = await drafts.DraftPlanAsync(planId, cancellationToken);
        if (plan is null) return ScheduleResult.Missing();
        var entry = await db.ScheduleEntries
            .FirstOrDefaultAsync(
                x => x.Id == entryId && x.SchedulePlanId == planId,
                cancellationToken);
        if (entry is null) return ScheduleResult.Missing();
        var validation = await ValidateEntryAsync(plan, entryId, request, cancellationToken);
        if (validation is not null) return validation;
        entry.TeachingTaskId = request.TeachingTaskId;
        entry.Kind = request.Kind;
        entry.ClassroomId = request.ClassroomId;
        entry.DayOfWeek = request.DayOfWeek;
        entry.StartPeriod = request.StartPeriod;
        entry.PeriodCount = request.PeriodCount;
        entry.StartWeek = request.StartWeek;
        entry.EndWeek = request.EndWeek;
        entry.WeekPattern = request.WeekPattern;
        entry.Notes = Normalize(request.Notes);
        return ScheduleResult.Updated();
    }

    public Task<ScheduleResult> DeleteEntry(
        Guid planId,
        Guid entryId,
        CancellationToken cancellationToken) =>
        ScheduleTransaction.ExecuteAsync(db, () => DeleteEntryCore(planId, entryId, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> DeleteEntryCore(
        Guid planId,
        Guid entryId,
        CancellationToken cancellationToken)
    {
        if (await drafts.HasActiveScheduleJobAsync(planId, cancellationToken))
            return ScheduleJobRunningProblem();
        if (await drafts.DraftPlanAsync(planId, cancellationToken) is null) return ScheduleResult.Missing();
        var entry = await db.ScheduleEntries
            .FirstOrDefaultAsync(
                x => x.Id == entryId && x.SchedulePlanId == planId,
                cancellationToken);
        if (entry is null) return ScheduleResult.Missing();
        db.ScheduleEntries.Remove(entry);
        return ScheduleResult.Updated();
    }

    private async Task<ScheduleResult?> ValidateEntryAsync(
        SchedulePlan plan,
        Guid? entryId,
        ScheduleEntryRequest request,
        CancellationToken cancellationToken)
    {
        if (request.StartWeek > request.EndWeek)
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.InvalidWeekRange"));
        var activePeriods = await db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.AcademicTermId == plan.AcademicTermId && x.IsEnabled)
            .Select(x => x.PeriodNumber)
            .ToListAsync(cancellationToken);
        if (activePeriods.Count == 0)
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Term.PeriodsRequired"));
        if (Enumerable.Range(request.StartPeriod, request.PeriodCount)
            .Any(period => !activePeriods.Contains(period)))
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.InvalidPeriods"));

        var task = await db.TeachingTasks.AsNoTracking()
            .Include(x => x.Teachers)
            .Include(x => x.Classes)
            .ThenInclude(x => x.AdministrativeClass)
            .ThenInclude(x => x!.Students)
            .Include(x => x.Course)
            .FirstOrDefaultAsync(x => x.Id == request.TeachingTaskId, cancellationToken);
        if (task is null ||
            task.Status != TeachingTaskStatus.Published ||
            task.AcademicTermId != plan.AcademicTermId)
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.PublishedTasksSameTerm"));
        if (task.SchedulingMode == TeachingTaskSchedulingMode.Flexible)
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.FlexibleCourseNoPeriods"));
        if (request.StartWeek < task.StartWeek || request.EndWeek > task.EndWeek)
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.WeeksOutsideTask"));
        var targetHours = TeachingTaskHours.TargetHours(
            task.Course!,
            request.Kind);
        if (targetHours == 0)
            return ScheduleResult.Invalid(SharedResourceText.Get(localizer, request.Kind == ScheduleEntryKind.Experiment
                ? "Schedules.Entry.NoPracticeHours"
                : "Schedules.Entry.NoTheoryHours"));
        var existingEntries = await db.ScheduleEntries.AsNoTracking()
            .Where(x =>
                x.SchedulePlanId == plan.Id &&
                x.TeachingTaskId == request.TeachingTaskId &&
                x.Kind == request.Kind &&
                x.Id != entryId)
            .Select(x => new
            {
                x.StartWeek,
                x.EndWeek,
                x.WeekPattern,
                x.PeriodCount
            })
            .ToListAsync(cancellationToken);
        var existingHours = existingEntries.Sum(x =>
            TeachingTaskHours.ScheduledHours(
                x.StartWeek,
                x.EndWeek,
                x.WeekPattern,
                x.PeriodCount));
        var proposedHours = TeachingTaskHours.ScheduledHours(
            request.StartWeek,
            request.EndWeek,
            request.WeekPattern,
            request.PeriodCount);
        if (existingHours + proposedHours > targetHours)
        {
            var kind = SharedResourceText.Get(localizer, request.Kind == ScheduleEntryKind.Experiment
                ? "Schedules.Entry.Kind.Experiment"
                : "Schedules.Entry.Kind.Theory");
            return ScheduleResult.Invalid(SharedResourceText.Get(localizer, "Schedules.Entry.HoursExceeded", kind, targetHours, existingHours + proposedHours));
        }

        var constraint = await db.TeachingTaskScheduleConstraints.AsNoTracking()
            .Include(x => x.AllowedClassrooms)
            .Include(x => x.AllowedExperimentClassrooms)
            .FirstOrDefaultAsync(
                x => x.TeachingTaskId == request.TeachingTaskId,
                cancellationToken);
        var requiresClassroom = request.Kind == ScheduleEntryKind.Experiment ||
                                constraint?.RequiresClassroom != false;
        if (requiresClassroom && !request.ClassroomId.HasValue)
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.ClassroomRequired"));
        if (!requiresClassroom && request.ClassroomId.HasValue)
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.ClassroomNotAllowed"));
        var allowedDays = ParseDays(constraint?.AllowedDayOfWeeks);
        if (allowedDays.Count > 0 && !allowedDays.Contains(request.DayOfWeek))
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.InvalidWeekday"));
        if (constraint?.EarliestPeriod is int earliest &&
            request.StartPeriod < earliest)
            return ScheduleResult.Invalid(SharedResourceText.Get(localizer, "Schedules.Entry.EarliestPeriod", earliest));
        if (constraint?.LatestPeriod is int latest &&
            request.StartPeriod + request.PeriodCount - 1 > latest)
            return ScheduleResult.Invalid(SharedResourceText.Get(localizer, "Schedules.Entry.LatestPeriod", latest));

        Classroom? classroom = null;
        if (request.ClassroomId.HasValue)
        {
            classroom = await db.Classrooms.AsNoTracking()
                .Include(x => x.Building)
                .FirstOrDefaultAsync(
                    x => x.Id == request.ClassroomId && x.IsEnabled &&
                         x.AvailabilityStatus == ClassroomAvailabilityStatus.Normal,
                    cancellationToken);
            if (classroom is null) return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.ClassroomUnavailable"));
            if (request.Kind != ScheduleEntryKind.Experiment &&
                constraint?.RequiredCampusId is Guid campusId &&
                classroom.Building!.CampusId != campusId)
                return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.WrongCourseCampus"));
            if (request.Kind != ScheduleEntryKind.Experiment &&
                constraint?.RequiredBuildingId is Guid buildingId &&
                classroom.BuildingId != buildingId)
                return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.WrongCourseBuilding"));
            if (request.Kind == ScheduleEntryKind.Experiment &&
                constraint?.ExperimentRequiredCampusId is Guid experimentCampusId &&
                classroom.Building!.CampusId != experimentCampusId)
                return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.WrongExperimentCampus"));
            if (request.Kind == ScheduleEntryKind.Experiment &&
                constraint?.ExperimentRequiredBuildingId is Guid experimentBuildingId &&
                classroom.BuildingId != experimentBuildingId)
                return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.WrongExperimentBuilding"));
            var allowedClassroomIds = constraint?.AllowedClassrooms
                .Select(x => x.ClassroomId)
                .ToHashSet() ?? [];
            if (request.Kind != ScheduleEntryKind.Experiment && allowedClassroomIds.Count > 0 &&
                !allowedClassroomIds.Contains(classroom.Id))
                return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.ClassroomOutsideAllowedSet"));
            if (request.Kind == ScheduleEntryKind.Experiment &&
                constraint?.AllowedExperimentVenueNatures is { } allowedNatures &&
                allowedNatures != 0 &&
                (classroom.TeachingVenueNature & allowedNatures) == 0)
                return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.VenueNatureNotAllowed"));
            var allowedExperimentClassroomIds = constraint?.AllowedExperimentClassrooms
                .Select(x => x.ClassroomId)
                .ToHashSet() ?? [];
            if (request.Kind == ScheduleEntryKind.Experiment &&
                allowedExperimentClassroomIds.Count > 0 &&
                !allowedExperimentClassroomIds.Contains(classroom.Id))
                return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.VenueOutsideAllowedSet"));
        }
        var studentCount = task.Classes.Sum(x =>
            x.AdministrativeClass!.Students.Count(student =>
                student.Status == StudentStatus.Active));
        var requiredCapacity = Math.Max(task.Capacity, studentCount);
        if (classroom is not null && requiredCapacity > classroom.Capacity)
            return ScheduleResult.Conflict(SharedResourceText.Get(localizer, "Schedules.Entry.ClassroomCapacityExceeded", requiredCapacity, classroom.Capacity));

        var candidates = await db.ScheduleEntries.AsNoTracking()
            .Where(x =>
                x.SchedulePlanId == plan.Id &&
                x.Id != entryId &&
                x.DayOfWeek == request.DayOfWeek &&
                x.StartWeek <= request.EndWeek &&
                x.EndWeek >= request.StartWeek &&
                x.StartPeriod < request.StartPeriod + request.PeriodCount &&
                request.StartPeriod < x.StartPeriod + x.PeriodCount)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Classes)
            .ToListAsync(cancellationToken);
        var proposed = CreateEntryEntity(plan.Id, request);
        proposed.TeachingTask = task;
        foreach (var candidate in candidates)
        {
            if (!ScheduleConflictRules.TimeOverlaps(candidate, proposed)) continue;
            var reason = ScheduleConflictRules.ConflictReasonKey(candidate, proposed);
            if (reason is not null)
                return ScheduleResult.Conflict(SharedResourceText.Get(localizer, "Schedules.Entry.TaskConflict", candidate.TeachingTask!.Name, SharedResourceText.Get(localizer, reason)));
        }
        return null;
    }

    private static ScheduleEntry CreateEntryEntity(Guid planId, ScheduleEntryRequest request) =>
        new()
        {
            SchedulePlanId = planId,
            TeachingTaskId = request.TeachingTaskId,
            Kind = request.Kind,
            ClassroomId = request.ClassroomId,
            DayOfWeek = request.DayOfWeek,
            StartPeriod = request.StartPeriod,
            PeriodCount = request.PeriodCount,
            StartWeek = request.StartWeek,
            EndWeek = request.EndWeek,
            WeekPattern = request.WeekPattern,
            Notes = Normalize(request.Notes)
        };
}
