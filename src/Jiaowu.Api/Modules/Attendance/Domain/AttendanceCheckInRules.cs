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

    internal static double CalculateDistanceMeters(
        double latitude1,
        double longitude1,
        double latitude2,
        double longitude2)
    {
        const double earthRadiusMeters = 6_371_000;
        var latitudeDelta = DegreesToRadians(latitude2 - latitude1);
        var longitudeDelta = DegreesToRadians(longitude2 - longitude1);
        var startLatitude = DegreesToRadians(latitude1);
        var endLatitude = DegreesToRadians(latitude2);
        var haversine =
            Math.Sin(latitudeDelta / 2) * Math.Sin(latitudeDelta / 2) +
            Math.Cos(startLatitude) * Math.Cos(endLatitude) *
            Math.Sin(longitudeDelta / 2) * Math.Sin(longitudeDelta / 2);
        return earthRadiusMeters * 2 *
               Math.Atan2(Math.Sqrt(haversine), Math.Sqrt(1 - haversine));
    }

    private static double DegreesToRadians(double degrees) =>
        degrees * Math.PI / 180;
}
