using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Infrastructure.Teaching;

public static class TeachingTaskHours
{
    public static int Calculate(int startWeek, int endWeek, int weeklyHours) =>
        endWeek < startWeek ? 0 : (endWeek - startWeek + 1) * weeklyHours;

    public static int RegularScheduleHours(Course course) => ScheduleHours.RegularScheduleHours(course);

    public static int RegularScheduleHours(int totalHours, int practiceHours) =>
        ScheduleHours.RegularScheduleHours(totalHours, practiceHours);

    public static int TargetHours(
        Course course,
        TeachingTaskSchedulingMode schedulingMode) =>
        course.TotalHours;

    public static int TargetHours(Course course, ScheduleEntryKind kind) => ScheduleHours.TargetHours(course, kind);

    public static int ScheduledHours(ScheduleEntry entry) => ScheduleHours.ScheduledHours(entry);

    public static int ScheduledHours(int startWeek, int endWeek, WeekPattern weekPattern, int periodCount) =>
        ScheduleHours.ScheduledHours(startWeek, endWeek, weekPattern, periodCount);

    public static bool TryResolveRegularWeeklyHours(
        Course course,
        int startWeek,
        int endWeek,
        out int weeklyHours) =>
        TryResolveRegularWeeklyHours(
            course.TotalHours,
            course.PracticeHours,
            startWeek,
            endWeek,
            out weeklyHours);

    public static bool TryResolveRegularWeeklyHours(
        int totalHours,
        int practiceHours,
        int startWeek,
        int endWeek,
        out int weeklyHours)
    {
        weeklyHours = 0;
        var weekCount = endWeek - startWeek + 1;
        var regularHours = RegularScheduleHours(totalHours, practiceHours);
        if (weekCount <= 0 || regularHours % weekCount != 0) return false;

        weeklyHours = regularHours / weekCount;
        return true;
    }

    public static string? Validate(
        Course course,
        int startWeek,
        int endWeek,
        int weeklyHours,
        TeachingTaskSchedulingMode schedulingMode =
            TeachingTaskSchedulingMode.Standard)
    {
        var plannedHours = Calculate(startWeek, endWeek, weeklyHours);
        var targetHours = TargetHours(course, schedulingMode);
        if (plannedHours == targetHours) return null;

        if (schedulingMode == TeachingTaskSchedulingMode.Standard)
        {
            return SharedResourceText.Get("TeachingTasks.Hours.StandardMismatch",
                course.Name, course.TotalHours, course.PracticeHours, startWeek, endWeek, weeklyHours, plannedHours);
        }

        return SharedResourceText.Get("TeachingTasks.Hours.TotalMismatch",
            course.Name, course.TotalHours, startWeek, endWeek, weeklyHours, plannedHours);
    }
}
