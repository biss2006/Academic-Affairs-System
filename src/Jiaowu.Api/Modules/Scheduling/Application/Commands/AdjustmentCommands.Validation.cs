using static Jiaowu.Api.Modules.Scheduling.Domain.AdjustmentCalendar;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Scheduling;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Scheduling.Contracts;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed partial class AdjustmentCommands
{
    private async Task<ScheduleResult?> ValidateRequestAsync(
        CourseAdjustmentRequest request,
        CancellationToken cancellationToken)
    {
        var task = await access.AccessibleTeachingTasks().AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.Id == request.TeachingTaskId &&
                x.Status == TeachingTaskStatus.Published,
                cancellationToken);
        if (task is null) return ScheduleResult.Invalid(SharedResourceText.Get("CourseAdjustments.Task.Unavailable"));
        if (string.IsNullOrWhiteSpace(request.Reason))
            return ScheduleResult.Invalid(SharedResourceText.Get("CourseAdjustments.Application.ReasonRequired"));

        switch (request.Type)
        {
            case CourseAdjustmentType.Reschedule:
            case CourseAdjustmentType.Makeup:
                if (!request.TargetDate.HasValue)
                    return ScheduleResult.Invalid(
                        request.Type == CourseAdjustmentType.Reschedule
                            ? SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.RescheduleDateRequired")
                            : SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.MakeupDateRequired"));
                if (!request.StartPeriod.HasValue || request.StartPeriod < 1)
                    return ScheduleResult.Invalid(SharedResourceText.Get("CourseAdjustments.Schedule.StartPeriodRequired"));
                break;
            case CourseAdjustmentType.Substitute:
                if (!request.SubstituteTeacherId.HasValue)
                    return ScheduleResult.Invalid(SharedResourceText.Get("CourseAdjustments.SubstituteTeacher.Required"));
                if (!await access.ActiveSubstituteTeachers().AnyAsync(x =>
                        x.Id == request.SubstituteTeacherId, cancellationToken))
                    return ScheduleResult.Invalid(SharedResourceText.Get("CourseAdjustments.SubstituteTeacher.Unavailable"));
                break;
            case CourseAdjustmentType.Cancel:
                break;
            default:
                return ScheduleResult.Invalid(SharedResourceText.Get("CourseAdjustments.Application.TypeInvalid"));
        }

        if (RequiresSourceOccurrence(request.Type))
        {
            var source = await LoadSourceOccurrenceAsync(
                request.TeachingTaskId,
                request.SourceScheduleEntryId,
                request.SourceWeek,
                cancellationToken);
            if (source is null)
                return ScheduleResult.Invalid(SharedResourceText.Get("CourseAdjustments.Schedule.SourceOccurrenceRequired"));

            var duplicate = await db.CourseAdjustments.AsNoTracking().AnyAsync(x =>
                x.SourceScheduleEntryId == source.Entry.Id &&
                x.SourceWeek == source.Week &&
                (x.Status == CourseAdjustmentStatus.Submitted ||
                 x.Status == CourseAdjustmentStatus.Approved),
                cancellationToken);
            if (duplicate)
                return ScheduleResult.Conflict(SharedResourceText.Get("CourseAdjustments.Schedule.AdjustmentAlreadyExists"));

            if (request.Type is CourseAdjustmentType.Reschedule or CourseAdjustmentType.Makeup &&
                (request.TargetDate < source.Term.StartDate ||
                 request.TargetDate > source.Term.EndDate))
                return ScheduleResult.Invalid(SharedResourceText.Get("CourseAdjustments.Schedule.DateOutsideTerm"));
        }

        if (request.Type is CourseAdjustmentType.Reschedule or CourseAdjustmentType.Makeup &&
            !await IsAvailableClassroomAsync(request.ClassroomId, cancellationToken))
            return ScheduleResult.Invalid(SharedResourceText.Get("CourseAdjustments.Room.Unavailable"));

        return null;
    }

    private async Task<string?> ValidateScheduleAsync(
        CourseAdjustment adjustment,
        SourceOccurrence? source,
        CancellationToken cancellationToken)
    {
        if (adjustment.Type == CourseAdjustmentType.Substitute)
            return await access.ActiveSubstituteTeachers().AnyAsync(
                x => x.Id == adjustment.SubstituteTeacherId, cancellationToken)
                ? null : SharedResourceText.Get(localizer, "CourseAdjustments.SubstituteTeacher.Unavailable");
        if (!RequiresSourceOccurrence(adjustment.Type)) return SharedResourceText.Get(localizer, "CourseAdjustments.Application.TypeInvalid");
        if (source is null)
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.SourceOccurrenceNoLongerPublished");

        if (await db.CourseAdjustments.AsNoTracking().AnyAsync(x =>
                x.Id != adjustment.Id && x.SourceScheduleEntryId == source.Entry.Id &&
                x.SourceWeek == source.Week && x.Status == CourseAdjustmentStatus.Approved,
                cancellationToken))
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.AdjustmentAlreadyExists");

        if (await db.ExperimentProjects.AsNoTracking().AnyAsync(x =>
                x.ScheduleEntryId == source.Entry.Id &&
                (x.ScheduleWeek == null || x.ScheduleWeek == source.Week), cancellationToken))
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.ExperimentLinked");

        if (adjustment.Type == CourseAdjustmentType.Cancel) return null;
        if (!adjustment.TargetDate.HasValue || !adjustment.StartPeriod.HasValue)
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.TargetIncomplete");
        if (adjustment.TargetDate < source.Term.StartDate || adjustment.TargetDate > source.Term.EndDate)
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.DateOutsideTerm");

        var target = CreateTargetEntry(adjustment, source);
        if (!await IsAvailableClassroomAsync(target.ClassroomId, cancellationToken))
            return SharedResourceText.Get(localizer, "CourseAdjustments.Room.Unavailable");

        var periods = await db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.AcademicTermId == source.Term.Id)
            .Select(x => new { x.PeriodNumber, x.IsEnabled })
            .ToListAsync(cancellationToken);
        if (target.StartPeriod < 1 || target.StartPeriod + target.PeriodCount - 1 > 30 ||
            (periods.Count > 0 && Enumerable.Range(target.StartPeriod, target.PeriodCount)
                .Any(period => !periods.Any(x => x.PeriodNumber == period && x.IsEnabled))))
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.EnabledPeriodsRequired");

        target.TeachingTask = await db.TeachingTasks.AsNoTracking()
            .Include(x => x.Teachers)
            .Include(x => x.Classes)
            .SingleAsync(x => x.Id == adjustment.TeachingTaskId, cancellationToken);
        var replacesSourceInTargetWeek = adjustment.Type == CourseAdjustmentType.Reschedule &&
            source.Week == target.StartWeek;
        var possibleConflicts = await db.ScheduleEntries.AsNoTracking()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Classes)
            .Where(x =>
                x.SchedulePlan!.Status == SchedulePlanStatus.Published &&
                x.SchedulePlan.AcademicTermId == source.Term.Id &&
                (!replacesSourceInTargetWeek || x.Id != source.Entry.Id) &&
                x.DayOfWeek == target.DayOfWeek &&
                x.StartWeek <= target.StartWeek &&
                x.EndWeek >= target.StartWeek &&
                x.StartPeriod < target.StartPeriod + target.PeriodCount &&
                target.StartPeriod < x.StartPeriod + x.PeriodCount)
            .ToListAsync(cancellationToken);
        foreach (var existing in possibleConflicts.Where(x =>
                     IncludesWeek(x.WeekPattern, target.StartWeek)))
        {
            var reason = ScheduleConflictDetector.ConflictReasonKey(target, existing);
            if (reason is not null)
            {
                return SharedResourceText.Get(localizer, "Schedules.Entry.TaskConflict",
                    existing.TeachingTask!.Name, SharedResourceText.Get(localizer, reason));
            }
        }

        return null;
    }
}
