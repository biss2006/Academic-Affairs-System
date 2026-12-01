using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Approvals;

namespace Jiaowu.Api.Tests;

public sealed class ApprovalTimelinessTests
{
    private static DateTime Utc(string value) => DateTimeOffset.Parse(value).UtcDateTime;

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
