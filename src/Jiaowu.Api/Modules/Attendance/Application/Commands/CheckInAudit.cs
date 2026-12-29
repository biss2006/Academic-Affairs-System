using System.Security.Cryptography;
using System.Text;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Attendance.Application.Commands;

internal sealed class CheckInAudit(AppDbContext db)
{
    internal async Task AddAsync(
        AttendanceSheet sheet,
        Guid studentId,
        CheckInInput request,
        bool isSuccessful,
        string? failureCode,
        double? distanceMeters,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var deviceIdentifierHash = HashDeviceIdentifier(request.DeviceId);
        var riskFlags = new HashSet<string>(StringComparer.Ordinal);
        if (deviceIdentifierHash is null)
        {
            riskFlags.Add("MissingDeviceId");
        }
        else if (await db.AttendanceCheckInAttempts.AsNoTracking().AnyAsync(
                     x =>
                         x.IsSuccessful &&
                         x.StudentId != studentId &&
                         x.DeviceIdentifierHash == deviceIdentifierHash &&
                         x.CreatedAt >= now.AddHours(-24),
                     cancellationToken))
        {
            riskFlags.Add("SharedDevice");
        }

        var recentAttemptCount = await db.AttendanceCheckInAttempts.AsNoTracking()
            .CountAsync(
                x => x.StudentId == studentId &&
                     x.CreatedAt >= now.AddMinutes(-2),
                cancellationToken);
        if (recentAttemptCount >= 5)
            riskFlags.Add("HighFrequency");

        if (!isSuccessful)
        {
            var recentFailureCount = await db.AttendanceCheckInAttempts.AsNoTracking()
                .CountAsync(
                    x => x.StudentId == studentId &&
                         !x.IsSuccessful &&
                         x.CreatedAt >= now.AddMinutes(-5),
                    cancellationToken);
            if (recentFailureCount >= 2)
                riskFlags.Add("RepeatedFailures");
        }

        db.AttendanceCheckInAttempts.Add(new AttendanceCheckInAttempt
        {
            AttendanceSheetId = sheet.Id,
            StudentId = studentId,
            CheckInMethod = sheet.CheckInMethod,
            IsSuccessful = isSuccessful,
            FailureCode = failureCode,
            DeviceIdentifierHash = deviceIdentifierHash,
            DevicePlatform = Limit(Normalize(request.DevicePlatform), 32),
            IpAddress = Limit(request.IpAddress, 64),
            UserAgent = Limit(request.UserAgent, 500),
            RiskFlags = riskFlags.Count == 0
                ? null
                : string.Join(',', riskFlags.OrderBy(x => x)),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            AccuracyMeters = request.AccuracyMeters,
            DistanceMeters = distanceMeters,
            CreatedAt = now,
            UpdatedAt = now
        });
    }

    private static string? HashDeviceIdentifier(string? deviceId)
    {
        var normalized = Normalize(deviceId)?.ToLowerInvariant();
        return normalized is null
            ? null
            : Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    private static string? Limit(string? value, int maximumLength) =>
        value is null || value.Length <= maximumLength
            ? value
            : value[..maximumLength];

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
