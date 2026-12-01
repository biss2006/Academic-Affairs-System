using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Infrastructure.Approvals;

public static class ApprovalTimeliness
{
    // The existence of records only establishes that a year has some synced data;
    // it cannot prove that every holiday record is still present and enabled.
    public static int[] MissingHolidayYears(DateTime submittedUtc, DateTime deadlineUtc, IReadOnlyCollection<AcademicCalendarEvent> holidays)
    {
        var first = DateTime.SpecifyKind(submittedUtc, DateTimeKind.Utc).AddHours(8).Year;
        var last = DateTime.SpecifyKind(deadlineUtc, DateTimeKind.Utc).AddHours(8).Year;
        var available = holidays.Where(x => x.IsEnabled && x.Source == AcademicCalendarEventSource.HolidayCn && x.IsOffDay.HasValue && x.SourceYear.HasValue)
            .Select(x => x.SourceYear!.Value).ToHashSet();
        return Enumerable.Range(first, last - first + 1).Where(year => !available.Contains(year)).ToArray();
    }

    public static DateTime DeadlineUtc(DateTime submittedUtc, IReadOnlyCollection<AcademicCalendarEvent> holidays)
    {
        var china = DateTime.SpecifyKind(submittedUtc, DateTimeKind.Utc).AddHours(8);
        var date = DateOnly.FromDateTime(china);
        bool IsWorkday(DateOnly day)
        {
            var matching = holidays.Where(x => x.IsEnabled && x.Source == AcademicCalendarEventSource.HolidayCn
                && x.IsOffDay.HasValue && x.StartsOn <= day && (x.EndsOn ?? x.StartsOn) >= day).ToArray();
            if (matching.Any(x => x.IsOffDay == true)) return false;
            if (matching.Any(x => x.IsOffDay == false)) return true;
            return day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
        }
        var morning = !IsWorkday(date) || china.TimeOfDay >= TimeSpan.FromHours(16);
        if (IsWorkday(date) && morning) date = date.AddDays(1);
        while (!IsWorkday(date)) date = date.AddDays(1);
        var localDeadline = date.ToDateTime(TimeOnly.MinValue).AddDays(morning ? 0 : 1).AddHours(morning ? 12 : 0);
        return DateTime.SpecifyKind(localDeadline.AddHours(-8), DateTimeKind.Utc);
    }
}
