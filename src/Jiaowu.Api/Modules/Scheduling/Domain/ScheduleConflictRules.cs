using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Scheduling.Domain;

internal static class ScheduleConflictRules
{
    public static bool TimeOverlaps(ScheduleEntry first, ScheduleEntry second) =>
        first.DayOfWeek == second.DayOfWeek &&
        first.StartPeriod < second.StartPeriod + second.PeriodCount &&
        second.StartPeriod < first.StartPeriod + first.PeriodCount &&
        WeeksOverlap(first, second);

    public static string? ConflictReasonKey(ScheduleEntry first, ScheduleEntry second)
    {
        if (first.ClassroomId.HasValue &&
            second.ClassroomId.HasValue &&
            first.ClassroomId == second.ClassroomId)
            return "Schedules.Conflict.Classroom";
        var firstTeachers = first.TeachingTask!.Teachers.Select(x => x.TeacherId).ToHashSet();
        if (second.TeachingTask!.Teachers.Any(x => firstTeachers.Contains(x.TeacherId)))
            return "Schedules.Conflict.Teacher";
        var firstClasses = first.TeachingTask.Classes
            .Select(x => x.AdministrativeClassId)
            .ToHashSet();
        return second.TeachingTask.Classes.Any(x =>
            firstClasses.Contains(x.AdministrativeClassId))
            ? "Schedules.Conflict.AdministrativeClass"
            : null;
    }

    private static bool WeeksOverlap(ScheduleEntry first, ScheduleEntry second)
    {
        var start = Math.Max(first.StartWeek, second.StartWeek);
        var end = Math.Min(first.EndWeek, second.EndWeek);
        for (var week = start; week <= end; week++)
        {
            if (IncludesWeek(first.WeekPattern, week) &&
                IncludesWeek(second.WeekPattern, week))
                return true;
        }
        return false;
    }

    private static bool IncludesWeek(WeekPattern pattern, int week) =>
        pattern == WeekPattern.All ||
        pattern == WeekPattern.Odd && week % 2 == 1 ||
        pattern == WeekPattern.Even && week % 2 == 0;
}
