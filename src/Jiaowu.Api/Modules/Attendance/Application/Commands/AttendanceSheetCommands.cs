using System.Security.Cryptography;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Attendance.Application.Commands.SheetCommandResult;

namespace Jiaowu.Api.Modules.Attendance.Application.Commands;

internal sealed record CreateAttendanceSheet(
    Guid TeachingTaskId, string Name, DateTime AttendanceDate, string? Notes,
    AttendanceCheckInMethod? CheckInMethod, int? CheckInDurationMinutes,
    decimal? TargetLatitude, decimal? TargetLongitude, int? LocationRadiusMeters, int PeriodCount);

internal sealed record AttendanceEntry(Guid StudentId, AttendanceStatus Status, string? Notes);

internal sealed class AttendanceSheetCommands(
    AppDbContext db, ICurrentUserDataScope currentUserDataScope, AttendanceTaskAccess access)
{
    public async Task<SheetCommandResult> CreateSheet(
        CreateAttendanceSheet request,
        CancellationToken cancellationToken)
    {
        var task = await AccessibleTasks().AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == request.TeachingTaskId, cancellationToken);
        if (task is null) return new Missing();
        if (!await access.CanManageTaskAsync(request.TeachingTaskId, cancellationToken))
            return new Denied();
        if (task.Status != TeachingTaskStatus.Published)
            return new Conflict("Attendance.Task.ArchivedCannotCreate");

        var studentIds = await TeachingTaskRosterQuery
            .ForTask(db, request.TeachingTaskId)
            .AsNoTracking()
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        if (studentIds.Count == 0)
            return new Conflict("Attendance.Class.NoActiveStudents");

        var checkInMethod = request.CheckInMethod ?? AttendanceCheckInMethod.Manual;
        if (!Enum.IsDefined(checkInMethod))
            return new Conflict("Attendance.CheckIn.MethodUnsupported");

        var now = DateTime.UtcNow;
        DateTime? checkInEndsAt = null;
        string? checkInToken = null;
        if (checkInMethod != AttendanceCheckInMethod.Manual)
        {
            if (request.CheckInDurationMinutes is null or < 1 or > 180)
                return new Conflict("Attendance.CheckIn.DurationRange");
            checkInEndsAt = now.AddMinutes(request.CheckInDurationMinutes.Value);
        }
        if (checkInMethod == AttendanceCheckInMethod.QrCode)
            checkInToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        if (checkInMethod == AttendanceCheckInMethod.Location)
        {
            if (request.TargetLatitude is < -90 or > 90 ||
                request.TargetLongitude is < -180 or > 180 ||
                request.TargetLatitude is null ||
                request.TargetLongitude is null)
                return new Conflict("Attendance.CheckIn.LocationRequired");
            if (request.LocationRadiusMeters is null or < 20 or > 1000)
                return new Conflict("Attendance.CheckIn.RadiusRange");
        }

        var sheet = new AttendanceSheet
        {
            TeachingTaskId = request.TeachingTaskId,
            Name = request.Name.Trim(),
            AttendanceDate = request.AttendanceDate,
            PeriodCount = request.PeriodCount,
            CheckInMethod = checkInMethod,
            CheckInToken = checkInToken,
            CheckInStartsAt = checkInMethod == AttendanceCheckInMethod.Manual
                ? null
                : now,
            CheckInEndsAt = checkInEndsAt,
            TargetLatitude = checkInMethod == AttendanceCheckInMethod.Location
                ? request.TargetLatitude
                : null,
            TargetLongitude = checkInMethod == AttendanceCheckInMethod.Location
                ? request.TargetLongitude
                : null,
            LocationRadiusMeters = checkInMethod == AttendanceCheckInMethod.Location
                ? request.LocationRadiusMeters
                : null,
            Notes = Normalize(request.Notes),
            Records = studentIds.Select(studentId => new AttendanceRecord
            {
                StudentId = studentId,
                Status = checkInMethod == AttendanceCheckInMethod.Manual
                    ? AttendanceStatus.Present
                    : AttendanceStatus.Absent
            }).ToList()
        };
        db.AttendanceSheets.Add(sheet);
        await db.SaveChangesAsync(cancellationToken);
        return new Created(new
        {
            sheet.Id,
            sheet.CheckInMethod,
            sheet.CheckInStartsAt,
            sheet.CheckInEndsAt
        });
    }

    public async Task<SheetCommandResult> UpdateRecords(
        Guid id,
        IEnumerable<AttendanceEntry> records,
        CancellationToken cancellationToken)
    {
        var sheet = await SheetsWithTeachers().Include(x => x.Records)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return new Missing();
        if (!access.CanManageSheet(sheet)) return new Denied();
        if (sheet.Status != AttendanceSheetStatus.Draft)
            return new Conflict("Attendance.Sheet.SubmittedCannotEdit");

        var recordMap = sheet.Records.ToDictionary(r => r.StudentId);
        foreach (var item in records)
        {
            if (recordMap.TryGetValue(item.StudentId, out var record))
            {
                record.Status = item.Status;
                record.Notes = Normalize(item.Notes);
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return new Saved();
    }

    public async Task<SheetCommandResult> Submit(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await SheetsWithTeachers()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return new Missing();
        if (!access.CanManageSheet(sheet)) return new Denied();
        if (sheet.Status != AttendanceSheetStatus.Draft)
            return new Conflict("Attendance.Sheet.AlreadySubmitted");
        sheet.Status = AttendanceSheetStatus.Submitted;
        sheet.SubmittedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return new Saved();
    }

    public async Task<SheetCommandResult> CloseCheckIn(
        Guid id,
        CancellationToken cancellationToken)
    {
        var sheet = await SheetsWithTeachers()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return new Missing();
        if (!access.CanManageSheet(sheet)) return new Denied();
        if (sheet.Status != AttendanceSheetStatus.Draft)
            return new Conflict("Attendance.Sheet.SubmittedCheckInEnded");
        if (sheet.CheckInMethod == AttendanceCheckInMethod.Manual)
            return new Conflict("Attendance.Sheet.NoOnlineCheckIn");

        var now = DateTime.UtcNow;
        if (sheet.CheckInEndsAt is null || sheet.CheckInEndsAt > now)
            sheet.CheckInEndsAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return new Saved();
    }

    public async Task<SheetCommandResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await SheetsWithTeachers()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return new Missing();
        if (!access.CanManageSheet(sheet)) return new Denied();
        db.AttendanceSheets.Remove(sheet);
        await db.SaveChangesAsync(cancellationToken);
        return new Saved();
    }

    public async Task<SheetCommandResult> SetPeriodCount(Guid id, int periodCount, CancellationToken ct)
    {
        var sheet = await db.AttendanceSheets.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (sheet is null || !await AccessibleTasks().AnyAsync(x => x.Id == sheet.TeachingTaskId, ct)) return new Missing();
        if (!await access.CanManageTaskAsync(sheet.TeachingTaskId, ct)) return new Denied();
        sheet.PeriodCount = periodCount;
        await db.SaveChangesAsync(ct);
        return new Saved();
    }

    private IQueryable<TeachingTask> AccessibleTasks() =>
        AcademicDataScopeQueries.ForGradesAndAttendance(db, currentUserDataScope.Current);

    private IQueryable<AttendanceSheet> SheetsWithTeachers() =>
        db.AttendanceSheets.Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher);

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
