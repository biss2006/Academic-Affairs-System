using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Attendance.Domain;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Attendance.Application.Queries;

internal sealed class AttendanceSheetQuery(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    AttendanceTaskAccess access)
{
    public async Task<object?> GetSheet(Guid id, CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        var counselorOnly = scope.Scope == DataScope.Class &&
                            scope.IsInRole(SystemRoles.Counselor);
        var accessibleTasks = AcademicDataScopeQueries.ForGradesAndAttendance(db, scope);
        var sheet = await db.AttendanceSheets.AsNoTracking()
            .Where(x => x.Id == id && accessibleTasks.Any(task => task.Id == x.TeachingTaskId))
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.Name,
                x.AttendanceDate,
                x.PeriodCount,
                x.Status,
                x.CheckInMethod,
                x.CheckInStartsAt,
                x.CheckInEndsAt,
                x.TargetLatitude,
                x.TargetLongitude,
                x.LocationRadiusMeters,
                x.Notes,
                x.SubmittedAt,
                TaskStatus = x.TeachingTask!.Status,
                TaskNumber = x.TeachingTask!.TaskNumber,
                TaskName = x.TeachingTask.Name,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                Records = x.Records
                    .Where(r => !counselorOnly ||
                        r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId)
                    .OrderBy(r => r.Student!.StudentNumber)
                    .Select(r => new
                    {
                        r.StudentId,
                        r.Student!.StudentNumber,
                        r.Student.Name,
                        ClassName = r.Student.AdministrativeClass!.Name,
                        r.Status,
                        r.Notes,
                        r.CheckInAt,
                        r.CheckedInMethod,
                        r.CheckInAccuracyMeters,
                        r.CheckInDistanceMeters
                    })
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (sheet is null) return null;

        // Load exemption/deferred in separate query to avoid SQL APPLY (unsupported on SQLite)
        var exemptStudentIds = await db.CourseExemptions
            .Where(e => e.TeachingTaskId == sheet.TeachingTaskId && e.Status == ApprovalStatus.Approved)
            .Select(e => e.StudentId).ToHashSetAsync(cancellationToken);
        var deferredStudentIds = await db.DeferredExams
            .Where(e => e.TeachingTaskId == sheet.TeachingTaskId && e.Status == ApprovalStatus.Approved)
            .Select(e => e.StudentId).ToHashSetAsync(cancellationToken);

        var canManage = await access.CanManageTaskAsync(
            sheet.TeachingTaskId,
            cancellationToken);
        var canEdit = sheet.Status == AttendanceSheetStatus.Draft &&
                      sheet.TaskStatus == TeachingTaskStatus.Published && canManage;
        var now = DateTime.UtcNow;
        var attempts = await db.AttendanceCheckInAttempts.AsNoTracking()
            .Where(x => x.AttendanceSheetId == id)
            .Select(x => new
            {
                x.StudentId,
                x.CreatedAt,
                x.IsSuccessful,
                x.DeviceIdentifierHash,
                x.DevicePlatform,
                x.IpAddress,
                x.RiskFlags
            })
            .ToListAsync(cancellationToken);
        var attemptsByStudent = attempts
            .GroupBy(x => x.StudentId)
            .ToDictionary(x => x.Key, x => x.OrderByDescending(a => a.CreatedAt).ToList());
        var studentsByIp = attempts
            .Where(x => x.IsSuccessful && x.IpAddress != null)
            .GroupBy(x => x.IpAddress!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(x => x.StudentId).Distinct().Count(),
                StringComparer.Ordinal);
        var deviceHashes = attempts
            .Where(x => x.IsSuccessful && x.DeviceIdentifierHash != null)
            .Select(x => x.DeviceIdentifierHash!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var deviceReuseCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (deviceHashes.Count > 0)
        {
            var reuseRows = await db.AttendanceCheckInAttempts.AsNoTracking()
                .Where(x =>
                    x.IsSuccessful &&
                    x.CreatedAt >= now.AddHours(-24) &&
                    x.DeviceIdentifierHash != null)
                .WhereIn(deviceHashes, x => x.DeviceIdentifierHash!)
                .GroupBy(x => x.DeviceIdentifierHash!)
                .Select(x => new
                {
                    DeviceIdentifierHash = x.Key,
                    StudentCount = x.Select(a => a.StudentId).Distinct().Count()
                })
                .ToListAsync(cancellationToken);
            deviceReuseCounts = reuseRows.ToDictionary(
                x => x.DeviceIdentifierHash,
                x => x.StudentCount,
                StringComparer.Ordinal);
        }

        var responseRecords = sheet.Records.Select(r =>
        {
            var studentAttempts = attemptsByStudent.GetValueOrDefault(r.StudentId) ?? [];
            var latestSuccess = studentAttempts.FirstOrDefault(x => x.IsSuccessful);
            var sharedDeviceStudentCount = latestSuccess?.DeviceIdentifierHash is { } deviceHash
                ? deviceReuseCounts.GetValueOrDefault(deviceHash)
                : 0;
            var sameIpStudentCount = latestSuccess?.IpAddress is { } ipAddress
                ? studentsByIp.GetValueOrDefault(ipAddress)
                : 0;
            var failures = studentAttempts.Count(x => !x.IsSuccessful);
            var recentAttempts = studentAttempts.Count(x => x.CreatedAt >= now.AddMinutes(-2));

            return new
            {
                r.StudentId,
                r.StudentNumber,
                r.Name,
                r.ClassName,
                r.Status,
                r.Notes,
                r.CheckInAt,
                r.CheckedInMethod,
                r.CheckInAccuracyMeters,
                r.CheckInDistanceMeters,
                IsExempt = exemptStudentIds.Contains(r.StudentId),
                IsDeferred = deferredStudentIds.Contains(r.StudentId),
                CheckInAudit = latestSuccess is null
                    ? null
                    : new
                    {
                        latestSuccess.IpAddress,
                        latestSuccess.DevicePlatform,
                        DeviceCode = latestSuccess.DeviceIdentifierHash?[..8],
                        SharedDeviceStudentCount = sharedDeviceStudentCount,
                        SameIpStudentCount = sameIpStudentCount
                    },
                AttemptCount = studentAttempts.Count,
                FailedAttemptCount = failures,
                RiskFlags = AttendanceCheckInRules.RiskFlags(
                    studentAttempts.Select(x => x.RiskFlags), failures, recentAttempts, sharedDeviceStudentCount)
            };
        }).ToList();
        return new
        {
            Sheet = new
            {
                sheet.Id,
                sheet.TeachingTaskId,
                sheet.Name,
                sheet.AttendanceDate,
                sheet.PeriodCount,
                sheet.Status,
                sheet.CheckInMethod,
                sheet.CheckInStartsAt,
                sheet.CheckInEndsAt,
                sheet.TargetLatitude,
                sheet.TargetLongitude,
                sheet.LocationRadiusMeters,
                IsCheckInOpen = AttendanceCheckInRules.IsCheckInOpen(
                    sheet.Status,
                    sheet.CheckInMethod,
                    sheet.CheckInStartsAt,
                    sheet.CheckInEndsAt,
                    now),
                CheckedInCount = sheet.Records.Count(r => r.CheckInAt != null),
                sheet.Notes,
                sheet.SubmittedAt,
                sheet.TaskNumber,
                sheet.TaskName,
                sheet.CourseCode,
                sheet.CourseName,
                Records = responseRecords,
                RiskSummary = new
                {
                    RiskStudentCount = responseRecords.Count(x => x.RiskFlags.Length > 0),
                    SharedDeviceStudentCount = responseRecords.Count(
                        x => x.RiskFlags.Contains("SharedDevice")),
                    FrequentAttemptStudentCount = responseRecords.Count(
                        x => x.RiskFlags.Contains("HighFrequency") ||
                             x.RiskFlags.Contains("RepeatedFailures"))
                }
            },
            CanEdit = canEdit,
            CanManagePeriods = canManage
        };
    }
}
