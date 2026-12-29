using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Modules.Attendance.Domain;

namespace Jiaowu.Api.Tests;

public sealed class AttendanceCheckInRulesTests
{
    [Fact]
    public void RiskFlags_KeepStoredWarningsAndApplyInclusiveThresholds()
    {
        Assert.Empty(AttendanceCheckInRules.RiskFlags([null, " "], 2, 5, 1));
        var flags = AttendanceCheckInRules.RiskFlags(
            [" Historical,SharedDevice ", "Historical"], 3, 6, 2);
        Assert.Equal(new[] { "HighFrequency", "Historical", "RepeatedFailures", "SharedDevice" }, flags);
    }

    [Fact]
    public void CheckInWindow_IncludesBothEndpointsOnlyForOnlineDrafts()
    {
        var start = DateTime.UtcNow;
        var end = start.AddMinutes(5);
        bool Open(DateTime now, AttendanceSheetStatus status = AttendanceSheetStatus.Draft,
            AttendanceCheckInMethod method = AttendanceCheckInMethod.QrCode) =>
            AttendanceCheckInRules.IsCheckInOpen(status, method, start, end, now);

        Assert.True(Open(start));
        Assert.True(Open(end));
        Assert.False(Open(start.AddTicks(-1)));
        Assert.False(Open(end.AddTicks(1)));
        Assert.False(Open(start, AttendanceSheetStatus.Submitted));
        Assert.False(Open(start, method: AttendanceCheckInMethod.Manual));
    }
}
