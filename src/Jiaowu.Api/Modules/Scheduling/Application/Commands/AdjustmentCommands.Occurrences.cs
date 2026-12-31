using static Jiaowu.Api.Modules.Scheduling.Domain.AdjustmentCalendar;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed partial class AdjustmentCommands
{
    private async Task ApplyScheduleChangesAsync(
        CourseAdjustment adj, SourceOccurrence? source, CancellationToken ct)
    {
        switch (adj.Type)
        {
            case CourseAdjustmentType.Reschedule:
                await ExcludeWeekAsync(source!, ct);
                db.ScheduleEntries.Add(CreateTargetEntry(adj, source!));
                break;

            case CourseAdjustmentType.Cancel:
                await ExcludeWeekAsync(source!, ct);
                break;

            case CourseAdjustmentType.Makeup:
                db.ScheduleEntries.Add(CreateTargetEntry(adj, source!));
                break;

            case CourseAdjustmentType.Substitute:
                // Substitute: add substitute teacher to the teaching task
                if (adj.SubstituteTeacherId.HasValue)
                {
                    var alreadyExists = await db.TeachingTaskTeachers
                        .AnyAsync(x =>
                            x.TeachingTaskId == adj.TeachingTaskId &&
                            x.TeacherId == adj.SubstituteTeacherId.Value, ct);
                    if (!alreadyExists)
                    {
                        db.TeachingTaskTeachers.Add(new TeachingTaskTeacher
                        {
                            TeachingTaskId = adj.TeachingTaskId,
                            TeacherId = adj.SubstituteTeacherId.Value,
                            IsPrimary = false
                        });
                    }
                }
                break;
        }
    }

    private async Task<bool> IsAvailableClassroomAsync(Guid? classroomId, CancellationToken ct) =>
        classroomId is null || await db.Classrooms.AsNoTracking().AnyAsync(x =>
            x.Id == classroomId && x.IsEnabled && x.AvailabilityStatus == ClassroomAvailabilityStatus.Normal, ct);

    private async Task<SourceOccurrence?> LoadSourceOccurrenceAsync(
        Guid teachingTaskId,
        Guid? scheduleEntryId,
        int? week,
        CancellationToken cancellationToken)
    {
        if (!scheduleEntryId.HasValue || !week.HasValue) return null;
        var entry = await db.ScheduleEntries.AsNoTracking()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.AcademicTerm)
            .FirstOrDefaultAsync(x =>
                x.Id == scheduleEntryId.Value &&
                x.TeachingTaskId == teachingTaskId &&
                x.SchedulePlan!.Status == SchedulePlanStatus.Published,
                cancellationToken);
        if (entry?.TeachingTask?.AcademicTerm is null ||
            week < entry.StartWeek || week > entry.EndWeek ||
            !IncludesWeek(entry.WeekPattern, week.Value))
            return null;
        var date = ResolveDate(
            entry.TeachingTask.AcademicTerm.StartDate,
            week.Value,
            entry.DayOfWeek);
        if (date < entry.TeachingTask.AcademicTerm.StartDate ||
            date > entry.TeachingTask.AcademicTerm.EndDate)
            return null;
        return new SourceOccurrence(
            entry,
            entry.TeachingTask.AcademicTerm,
            week.Value,
            date);
    }

    private async Task ExcludeWeekAsync(SourceOccurrence source, CancellationToken ct)
    {
        var entry = await db.ScheduleEntries.SingleAsync(x => x.Id == source.Entry.Id, ct);
        var week = source.Week;
        var hasEarlierWeeks = HasIncludedWeek(entry.WeekPattern, entry.StartWeek, week - 1);
        var hasLaterWeeks = HasIncludedWeek(entry.WeekPattern, week + 1, entry.EndWeek);
        if (!hasEarlierWeeks && !hasLaterWeeks)
        {
            db.ScheduleEntries.Remove(entry);
            return;
        }
        if (!hasEarlierWeeks)
        {
            entry.StartWeek = week + 1;
            return;
        }

        if (hasLaterWeeks)
        {
            var later = CloneEntry(entry, week + 1, entry.EndWeek);
            db.ScheduleEntries.Add(later);
            var otherAdjustments = await db.CourseAdjustments
                .Where(x => x.SourceScheduleEntryId == entry.Id && x.SourceWeek > week)
                .ToListAsync(ct);
            foreach (var adjustment in otherAdjustments)
                adjustment.SourceScheduleEntryId = later.Id;

            var laterProjects = await db.ExperimentProjects
                .Where(x => x.ScheduleEntryId == entry.Id && x.ScheduleWeek > week)
                .ToListAsync(ct);
            foreach (var project in laterProjects)
                project.ScheduleEntry = later;
        }
        entry.EndWeek = week - 1;
    }

    private static ScheduleEntry CreateTargetEntry(
        CourseAdjustment adjustment, SourceOccurrence source)
    {
        var targetWeek = ResolveWeek(
            source.Term.StartDate,
            adjustment.TargetDate!.Value);
        return new ScheduleEntry
        {
            SchedulePlanId = source.Entry.SchedulePlanId,
            TeachingTaskId = adjustment.TeachingTaskId,
            Kind = source.Entry.Kind,
            ClassroomId = adjustment.ClassroomId ?? source.Entry.ClassroomId,
            DayOfWeek = ToIsoDayOfWeek(adjustment.TargetDate.Value.DayOfWeek),
            StartPeriod = adjustment.StartPeriod!.Value,
            PeriodCount = source.Entry.PeriodCount,
            StartWeek = targetWeek,
            EndWeek = targetWeek,
            WeekPattern = WeekPattern.All,
            Notes = adjustment.Type == CourseAdjustmentType.Reschedule
                ? SharedResourceText.GetDefault("CourseAdjustments.Entry.Rescheduled", adjustment.SourceWeek)
                : SharedResourceText.GetDefault("CourseAdjustments.Entry.Makeup", adjustment.SourceWeek)
        };
    }

    private static ScheduleEntry CloneEntry(
        ScheduleEntry source,
        int startWeek,
        int endWeek) => new()
        {
            SchedulePlanId = source.SchedulePlanId,
            TeachingTaskId = source.TeachingTaskId,
            Kind = source.Kind,
            ClassroomId = source.ClassroomId,
            DayOfWeek = source.DayOfWeek,
            StartPeriod = source.StartPeriod,
            PeriodCount = source.PeriodCount,
            StartWeek = startWeek,
            EndWeek = endWeek,
            WeekPattern = source.WeekPattern,
            Notes = source.Notes
        };

    private static bool RequiresSourceOccurrence(CourseAdjustmentType type) =>
        type is CourseAdjustmentType.Reschedule or
            CourseAdjustmentType.Cancel or
            CourseAdjustmentType.Makeup;

    private sealed record SourceOccurrence(
        ScheduleEntry Entry,
        AcademicTerm Term,
        int Week,
        DateOnly Date);
}
