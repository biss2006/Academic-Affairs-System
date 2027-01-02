using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Approvals;

namespace Jiaowu.Api.Tests;

public sealed class ApprovalTimelinessTests
{
    private static DateTime Utc(string value) => DateTimeOffset.Parse(value).UtcDateTime;

    [Fact]
    public void Reports_missing_years_across_new_year_and_ignores_disabled_records()
    {
        var holidays = new[] {
            new AcademicCalendarEvent { Title = "2026", Source = AcademicCalendarEventSource.HolidayCn, SourceYear = 2026, IsOffDay = true },
            new AcademicCalendarEvent { Title = "2027", Source = AcademicCalendarEventSource.HolidayCn, SourceYear = 2027, IsOffDay = true, IsEnabled = false }
        };
        var start = Utc("2026-12-31T16:00:00+08:00");
        var deadline = ApprovalTimeliness.DeadlineUtc(start, holidays);
        Assert.Equal(new[] { 2027 }, ApprovalTimeliness.MissingHolidayYears(start, deadline, holidays));
        holidays[1].IsEnabled = true;
        Assert.Empty(ApprovalTimeliness.MissingHolidayYears(start, deadline, holidays));
    }

    [Fact]
    public void Off_day_takes_precedence_over_conflicting_makeup_workday()
    {
        var date = new DateOnly(2026, 12, 2);
        var holidays = new[] {
            new AcademicCalendarEvent { Title = "off", StartsOn = date, Source = AcademicCalendarEventSource.HolidayCn, IsOffDay = true },
            new AcademicCalendarEvent { Title = "work", StartsOn = date, Source = AcademicCalendarEventSource.HolidayCn, IsOffDay = false }
        };
        Assert.Equal(Utc("2026-12-03T12:00:00+08:00"), ApprovalTimeliness.DeadlineUtc(Utc("2026-12-01T16:00:00+08:00"), holidays));
    }

    [Theory]
    [InlineData("2026-12-05T00:00:00+08:00", "2026-12-04T16:00:00+08:00")]
    [InlineData("2026-12-07T11:59:59+08:00", "2026-12-04T16:00:00+08:00")]
    [InlineData("2026-12-07T12:00:00+08:00", "2026-12-07T00:00:00+08:00")]
    public void Overdue_filter_matches_exact_deadline(string current, string expected)
    {
        var now = Utc(current);
        var boundary = ApprovalTimeliness.OverdueBeforeUtc(now, []);
        Assert.Equal(Utc(expected), boundary);
        Assert.True(ApprovalTimeliness.DeadlineUtc(boundary.AddTicks(-1), []) <= now);
        Assert.True(ApprovalTimeliness.DeadlineUtc(boundary, []) > now);
    }

    [Fact]
    public void Uses_cutoff_and_weekend_boundaries()
    {
        Assert.Equal(Utc("2026-12-02T00:00:00+08:00"), ApprovalTimeliness.DeadlineUtc(Utc("2026-12-01T15:59:59+08:00"), []));
        Assert.Equal(Utc("2026-12-02T12:00:00+08:00"), ApprovalTimeliness.DeadlineUtc(Utc("2026-12-01T16:00:00+08:00"), []));
        Assert.Equal(Utc("2026-12-07T12:00:00+08:00"), ApprovalTimeliness.DeadlineUtc(Utc("2026-12-04T16:00:00+08:00"), []));
        Assert.Equal(Utc("2026-12-07T12:00:00+08:00"), ApprovalTimeliness.DeadlineUtc(Utc("2026-12-05T10:00:00+08:00"), []));
    }

    [Fact]
    public void Uses_synced_holidays_and_makeup_workdays()
    {
        AcademicCalendarEvent Day(string day, bool off) => new() { Title = "test", StartsOn = DateOnly.Parse(day), Source = AcademicCalendarEventSource.HolidayCn, IsOffDay = off };
        var days = new[] { Day("2026-12-07", true), Day("2026-12-05", false) };
        Assert.Equal(Utc("2026-12-05T12:00:00+08:00"), ApprovalTimeliness.DeadlineUtc(Utc("2026-12-04T16:00:00+08:00"), days));
        Assert.Equal(Utc("2026-12-06T00:00:00+08:00"), ApprovalTimeliness.DeadlineUtc(Utc("2026-12-05T10:00:00+08:00"), days));
        Assert.Equal(Utc("2026-12-08T12:00:00+08:00"), ApprovalTimeliness.DeadlineUtc(Utc("2026-12-06T10:00:00+08:00"), days));
    }
}
