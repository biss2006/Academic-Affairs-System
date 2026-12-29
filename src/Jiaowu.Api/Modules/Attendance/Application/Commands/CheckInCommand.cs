using Microsoft.Extensions.Localization;
using static Jiaowu.Api.Modules.Attendance.Domain.AttendanceCheckInRules;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Attendance.Application.CheckInResult;

namespace Jiaowu.Api.Modules.Attendance.Application.Commands;

internal sealed record CheckInInput(
    Guid? AttendanceSheetId, string? Token, decimal? Latitude, decimal? Longitude,
    double? AccuracyMeters, string? DeviceId, string? DevicePlatform, string? IpAddress, string? UserAgent);

internal sealed class CheckInCommand(
    AppDbContext db, AttendanceTaskAccess access, IStringLocalizer<SharedResource>? localizer)
{
    public async Task<CheckInResult> CheckIn(
        CheckInInput request,
        CancellationToken cancellationToken)
    {
        var studentId = await access.GetCurrentStudentIdAsync(cancellationToken);
        if (!studentId.HasValue)
            return new Conflict(SharedResourceText.Get("Attendance.StudentProfile.NotLinked"));

        var source = db.AttendanceRecords
            .Include(x => x.AttendanceSheet)
            .ThenInclude(x => x!.TeachingTask)
            .Where(x => x.StudentId == studentId.Value);
        if (!string.IsNullOrWhiteSpace(request.Token))
        {
            if (!AttendanceCheckInChallenge.TryReadSheetId(
                    request.Token.Trim(),
                    out var tokenSheetId))
                return new Missing();
            source = source.Where(x => x.AttendanceSheetId == tokenSheetId);
        }
        else if (request.AttendanceSheetId.HasValue)
        {
            source = source.Where(x =>
                x.AttendanceSheetId == request.AttendanceSheetId.Value);
        }
        else
        {
            return new Conflict(SharedResourceText.Get("Attendance.CheckIn.ActivityMissing"));
        }

        var record = await source.FirstOrDefaultAsync(cancellationToken);
        if (record?.AttendanceSheet is null) return new Missing();
        var sheet = record.AttendanceSheet;
        if (sheet.TeachingTask!.Status != TeachingTaskStatus.Published)
            return new Conflict(SharedResourceText.Get("Attendance.Task.ArchivedCheckInStopped"));
        var now = DateTime.UtcNow;
        var audit = new CheckInAudit(db);

        async Task<CheckInResult> RejectAttemptAsync(
            string failureCode,
            string detail,
            double? distanceMeters = null)
        {
            await audit.AddAsync(
                sheet,
                studentId.Value,
                request,
                false,
                failureCode,
                distanceMeters,
                now,
                cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return new Conflict(detail);
        }

        if (sheet.CheckInMethod == AttendanceCheckInMethod.QrCode &&
            !AttendanceCheckInChallenge.IsValid(
                request.Token,
                sheet.Id,
                sheet.CheckInToken,
                now))
            return await RejectAttemptAsync(
                "InvalidQrChallenge",
                SharedResourceText.Get("Attendance.CheckIn.InvalidQrCode"));
        if (!IsCheckInOpen(
                sheet.Status,
                sheet.CheckInMethod,
                sheet.CheckInStartsAt,
                sheet.CheckInEndsAt,
                now))
            return await RejectAttemptAsync(
                "CheckInClosed",
                SharedResourceText.Get(localizer, "Attendance.CheckIn.NotOpen"));
        if (sheet.CheckInMethod == AttendanceCheckInMethod.Manual)
            return await RejectAttemptAsync(
                "ManualSheet",
                SharedResourceText.Get("Attendance.CheckIn.OnlineCheckInUnavailable"));
        if (record.CheckInAt.HasValue)
        {
            await audit.AddAsync(
                sheet,
                studentId.Value,
                request,
                true,
                null,
                record.CheckInDistanceMeters,
                now,
                cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return new Data(new
            {
                AlreadyCheckedIn = true,
                record.CheckInAt,
                record.CheckInDistanceMeters
            });
        }

        double? distanceMeters = null;
        if (sheet.CheckInMethod == AttendanceCheckInMethod.Location)
        {
            if (request.Latitude is < -90 or > 90 ||
                request.Longitude is < -180 or > 180 ||
                request.Latitude is null ||
                request.Longitude is null)
                return await RejectAttemptAsync(
                    "InvalidLocation",
                    SharedResourceText.Get("Attendance.CheckIn.LocationMissing"));
            if (sheet.TargetLatitude is null ||
                sheet.TargetLongitude is null ||
                sheet.LocationRadiusMeters is null)
                return await RejectAttemptAsync(
                    "LocationNotConfigured",
                    SharedResourceText.Get("Attendance.CheckIn.LocationRangeMissing"));
            var maximumAllowedAccuracyMeters = Math.Min(
                100d,
                sheet.LocationRadiusMeters.Value);
            if (request.AccuracyMeters is null ||
                !double.IsFinite(request.AccuracyMeters.Value) ||
                request.AccuracyMeters <= 0 ||
                request.AccuracyMeters > maximumAllowedAccuracyMeters)
            {
                return await RejectAttemptAsync(
                    "InsufficientAccuracy",
                    SharedResourceText.Get("Attendance.CheckIn.LocationAccuracy", Math.Round(maximumAllowedAccuracyMeters)));
            }

            distanceMeters = CalculateDistanceMeters(
                (double)sheet.TargetLatitude.Value,
                (double)sheet.TargetLongitude.Value,
                (double)request.Latitude.Value,
                (double)request.Longitude.Value);
            if (distanceMeters > sheet.LocationRadiusMeters.Value)
            {
                return await RejectAttemptAsync(
                    "OutsideGeofence",
                    SharedResourceText.Get("Attendance.CheckIn.OutsideRadius", Math.Round(distanceMeters.Value), sheet.LocationRadiusMeters.Value),
                    distanceMeters);
            }
        }

        record.Status = AttendanceStatus.Present;
        record.CheckInAt = now;
        record.CheckedInMethod = sheet.CheckInMethod;
        record.CheckInLatitude = sheet.CheckInMethod == AttendanceCheckInMethod.Location
            ? request.Latitude
            : null;
        record.CheckInLongitude = sheet.CheckInMethod == AttendanceCheckInMethod.Location
            ? request.Longitude
            : null;
        record.CheckInAccuracyMeters = sheet.CheckInMethod == AttendanceCheckInMethod.Location
            ? request.AccuracyMeters
            : null;
        record.CheckInDistanceMeters = distanceMeters;
        await audit.AddAsync(
            sheet,
            studentId.Value,
            request,
            true,
            null,
            distanceMeters,
            now,
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return new Data(new
        {
            AlreadyCheckedIn = false,
            record.CheckInAt,
            record.CheckInDistanceMeters
        });
    }
}
