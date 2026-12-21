namespace Jiaowu.Api.Domain.Academic;

internal static class ScheduleHours
{
    public static int RegularScheduleHours(Course course) =>
        RegularScheduleHours(course.TotalHours, course.PracticeHours);

    public static int RegularScheduleHours(int totalHours, int practiceHours) =>
        Math.Max(0, totalHours - practiceHours);

    public static int TargetHours(Course course, ScheduleEntryKind kind) =>
        kind == ScheduleEntryKind.Experiment
            ? Math.Max(0, course.PracticeHours)
            : RegularScheduleHours(course);

    public static int ScheduledHours(ScheduleEntry entry) =>
        ScheduledHours(
            entry.StartWeek,
            entry.EndWeek,
            entry.WeekPattern,
            entry.PeriodCount);

    public static int ScheduledHours(
        int startWeek,
        int endWeek,
        WeekPattern weekPattern,
        int periodCount)
    {
        if (endWeek < startWeek || periodCount <= 0) return 0;
        var occurrences = Enumerable.Range(startWeek, endWeek - startWeek + 1)
            .Count(week =>
                weekPattern == WeekPattern.All ||
                weekPattern == WeekPattern.Odd && week % 2 == 1 ||
                weekPattern == WeekPattern.Even && week % 2 == 0);
        return occurrences * periodCount;
    }
}
