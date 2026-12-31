using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Scheduling.Domain;

internal static class AdjustmentCalendar
{
    internal static bool IncludesWeek(WeekPattern pattern, int week) =>
        pattern == WeekPattern.All ||
        pattern == WeekPattern.Odd && week % 2 == 1 ||
        pattern == WeekPattern.Even && week % 2 == 0;

    internal static bool HasIncludedWeek(WeekPattern pattern, int startWeek, int endWeek) =>
        Enumerable.Range(startWeek, endWeek - startWeek + 1)
            .Any(week => IncludesWeek(pattern, week));

    internal static DateOnly ResolveDate(DateOnly termStartDate, int week, int dayOfWeek)
    {
        var startDay = (int)termStartDate.DayOfWeek;
        var daysSinceMonday = (startDay + 6) % 7;
        var firstWeekMonday = termStartDate.AddDays(-daysSinceMonday);
        return firstWeekMonday.AddDays((week - 1) * 7 + dayOfWeek - 1);
    }

    internal static int ResolveWeek(DateOnly termStartDate, DateOnly date)
    {
        var startDay = (int)termStartDate.DayOfWeek;
        var daysSinceMonday = (startDay + 6) % 7;
        var firstWeekMonday = termStartDate.AddDays(-daysSinceMonday);
        return (date.DayNumber - firstWeekMonday.DayNumber) / 7 + 1;
    }

    internal static int ToIsoDayOfWeek(DayOfWeek dayOfWeek) =>
        dayOfWeek == System.DayOfWeek.Sunday ? 7 : (int)dayOfWeek;
}
