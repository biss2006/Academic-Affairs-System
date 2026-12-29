using static Jiaowu.Api.Modules.Attendance.Domain.AttendanceCheckInRules;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Attendance.Application.CheckInResult;

namespace Jiaowu.Api.Modules.Attendance.Application.Queries;

internal sealed class CheckInQueries(AppDbContext db, AttendanceTaskAccess access)
{
    public async Task<CheckInResult> GetQrChallenge(
        Guid id,
        CancellationToken cancellationToken)
    {
        var sheet = await db.AttendanceSheets.AsNoTracking()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return new Missing();
        if (!access.CanManageSheet(sheet)) return new Denied();
        if (sheet.CheckInMethod != AttendanceCheckInMethod.QrCode ||
            string.IsNullOrWhiteSpace(sheet.CheckInToken))
            return new Conflict(SharedResourceText.Get("Attendance.Sheet.NotQrCheckIn"));

        var now = DateTime.UtcNow;
        if (!IsCheckInOpen(
                sheet.Status,
                sheet.CheckInMethod,
                sheet.CheckInStartsAt,
                sheet.CheckInEndsAt,
                now))
            return new Conflict(SharedResourceText.Get("Attendance.CheckIn.NotOpen"));

        var challenge = AttendanceCheckInChallenge.Create(
            sheet.Id,
            sheet.CheckInToken,
            now);
        return new Data(challenge);
    }

    public async Task<CheckInResult> GetCheckInInfo(
        string token,
        CancellationToken cancellationToken)
    {
        var studentId = await access.GetCurrentStudentIdAsync(cancellationToken);
        if (!studentId.HasValue)
            return new Conflict(SharedResourceText.Get("Attendance.StudentProfile.NotLinked"));
        if (string.IsNullOrWhiteSpace(token))
            return new Missing();
        if (!AttendanceCheckInChallenge.TryReadSheetId(token, out var sheetId))
            return new Missing();

        var activity = await db.AttendanceRecords.AsNoTracking()
            .Where(x =>
                x.StudentId == studentId.Value &&
                x.AttendanceSheetId == sheetId)
            .Select(x => new
            {
                SheetId = x.AttendanceSheetId,
                SheetName = x.AttendanceSheet!.Name,
                x.AttendanceSheet.AttendanceDate,
                x.AttendanceSheet.Status,
                x.AttendanceSheet.CheckInMethod,
                x.AttendanceSheet.CheckInStartsAt,
                x.AttendanceSheet.CheckInEndsAt,
                x.AttendanceSheet.CheckInToken,
                CourseCode = x.AttendanceSheet.TeachingTask!.Course!.Code,
                CourseName = x.AttendanceSheet.TeachingTask.Course.Name,
                TaskNumber = x.AttendanceSheet.TeachingTask.TaskNumber,
                x.CheckInAt
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (activity is null) return new Missing();

        var now = DateTime.UtcNow;
        if (activity.CheckInMethod != AttendanceCheckInMethod.QrCode ||
            !AttendanceCheckInChallenge.IsValid(
                token,
                activity.SheetId,
                activity.CheckInToken,
                now))
            return new Missing();
        return new Data(new
        {
            activity.SheetId,
            activity.SheetName,
            activity.AttendanceDate,
            activity.CheckInMethod,
            activity.CheckInStartsAt,
            activity.CheckInEndsAt,
            activity.CourseCode,
            activity.CourseName,
            activity.TaskNumber,
            activity.CheckInAt,
            IsOpen = IsCheckInOpen(
                activity.Status,
                activity.CheckInMethod,
                activity.CheckInStartsAt,
                activity.CheckInEndsAt,
                now)
        });
    }

    public async Task<CheckInResult> GetOpenCheckIns(
        CancellationToken cancellationToken)
    {
        var studentId = await access.GetCurrentStudentIdAsync(cancellationToken);
        if (!studentId.HasValue)
            return new Conflict(SharedResourceText.Get("Attendance.StudentProfile.NotLinked"));

        var now = DateTime.UtcNow;
        return new Data(await db.AttendanceRecords.AsNoTracking()
            .Where(x =>
                x.StudentId == studentId.Value &&
                x.AttendanceSheet!.Status == AttendanceSheetStatus.Draft &&
                x.AttendanceSheet.TeachingTask!.Status == TeachingTaskStatus.Published &&
                x.AttendanceSheet.CheckInMethod == AttendanceCheckInMethod.Location &&
                x.AttendanceSheet.CheckInStartsAt <= now &&
                x.AttendanceSheet.CheckInEndsAt >= now)
            .OrderBy(x => x.AttendanceSheet!.CheckInEndsAt)
            .Select(x => new
            {
                SheetId = x.AttendanceSheetId,
                SheetName = x.AttendanceSheet!.Name,
                x.AttendanceSheet.AttendanceDate,
                x.AttendanceSheet.CheckInMethod,
                x.AttendanceSheet.CheckInStartsAt,
                x.AttendanceSheet.CheckInEndsAt,
                x.AttendanceSheet.LocationRadiusMeters,
                CourseCode = x.AttendanceSheet.TeachingTask!.Course!.Code,
                CourseName = x.AttendanceSheet.TeachingTask.Course.Name,
                TaskNumber = x.AttendanceSheet.TeachingTask.TaskNumber,
                x.CheckInAt
            })
            .ToListAsync(cancellationToken));
    }
}
