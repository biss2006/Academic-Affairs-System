using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Attendance.Domain;

internal static class AttendanceCheckInRules
{
    internal static bool IsCheckInOpen(
        AttendanceSheetStatus status,
        AttendanceCheckInMethod method,
        DateTime? startsAt,
        DateTime? endsAt,
        DateTime now) =>
        status == AttendanceSheetStatus.Draft &&
        method != AttendanceCheckInMethod.Manual &&
        startsAt.HasValue &&
        endsAt.HasValue &&
        startsAt.Value <= now &&
        endsAt.Value >= now;

    internal static string[] RiskFlags(IEnumerable<string?> storedFlags, int failures, int recentAttempts, int deviceUsers)
    {
        var flags = storedFlags.SelectMany(ParseRiskFlags).ToHashSet(StringComparer.Ordinal);
        if (failures >= 3) flags.Add("RepeatedFailures");
        if (recentAttempts >= 6) flags.Add("HighFrequency");
        if (deviceUsers > 1) flags.Add("SharedDevice");
        return flags.OrderBy(x => x).ToArray();
    }

    private static IEnumerable<string> ParseRiskFlags(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries);
}
