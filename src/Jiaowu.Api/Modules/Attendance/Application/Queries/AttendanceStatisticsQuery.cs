using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Attendance.Contracts;

namespace Jiaowu.Api.Modules.Attendance.Application.Queries;

internal sealed class AttendanceStatisticsQuery(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal async Task<AttendanceCourseStatistics?> LoadTaskStatisticsAsync(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var course = await AcademicDataScopeQueries.ForGradesAndAttendance(db, currentUserDataScope.Current).AsNoTracking()
            .Where(x => x.Id == teachingTaskId)
            .Select(x => new AttendanceStatisticsCourse(
                x.Id,
                x.TaskNumber,
                x.Name,
                x.Course!.Code,
                x.Course.Name,
                x.AcademicTerm!.Name))
            .FirstOrDefaultAsync(cancellationToken);
        if (course is null) return null;

        var scope = currentUserDataScope.Current;
        var counselorOnly = scope.Scope == DataScope.Class &&
                            scope.IsInRole(SystemRoles.Counselor);
        var roster = TeachingTaskRosterQuery.ForTask(db, teachingTaskId).AsNoTracking();
        if (counselorOnly)
            roster = roster.Where(x =>
                x.AdministrativeClass!.CounselorUserId == scope.UserId);
        var enrolledStudents = await roster
            .Select(x => new AttendanceStatisticsStudentIdentity(
                x.Id,
                x.StudentNumber,
                x.Name,
                x.AdministrativeClass!.Name))
            .ToListAsync(cancellationToken);

        var submittedSheets = await db.AttendanceSheets.AsNoTracking()
            .Where(x =>
                x.TeachingTaskId == teachingTaskId &&
                x.Status == AttendanceSheetStatus.Submitted)
            .OrderBy(x => x.AttendanceDate)
            .ThenBy(x => x.Name)
            .Select(x => new AttendanceStatisticsSheet(
                x.Id,
                x.Name,
                x.AttendanceDate))
            .ToListAsync(cancellationToken);

        var records = await db.AttendanceRecords.AsNoTracking()
            .Where(x =>
                x.AttendanceSheet!.TeachingTaskId == teachingTaskId &&
                x.AttendanceSheet.Status == AttendanceSheetStatus.Submitted &&
                (!counselorOnly ||
                 x.Student!.AdministrativeClass!.CounselorUserId == scope.UserId))
            .Select(x => new AttendanceStatisticsRecord(
                x.AttendanceSheetId,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                x.Student.AdministrativeClass!.Name,
                x.Status))
            .ToListAsync(cancellationToken);

        var identities = enrolledStudents
            .Concat(records.Select(x => new AttendanceStatisticsStudentIdentity(
                x.StudentId,
                x.StudentNumber,
                x.StudentName,
                x.ClassName)))
            .GroupBy(x => x.StudentId)
            .Select(x => x.First())
            .ToList();

        var recordsByStudent = records
            .GroupBy(x => x.StudentId)
            .ToDictionary(x => x.Key, x => x.ToList());
        var students = identities.Select(identity =>
        {
            var studentRecords = recordsByStudent.GetValueOrDefault(identity.StudentId) ?? [];
            var present = studentRecords.Count(x => x.Status == AttendanceStatus.Present);
            var absent = studentRecords.Count(x => x.Status == AttendanceStatus.Absent);
            var late = studentRecords.Count(x => x.Status == AttendanceStatus.Late);
            var leave = studentRecords.Count(x => x.Status == AttendanceStatus.Leave);
            var excused = studentRecords.Count(x => x.Status == AttendanceStatus.Excused);
            var required = studentRecords.Count - excused;
            return new AttendanceStudentStatistics(
                identity.StudentId,
                identity.StudentNumber,
                identity.StudentName,
                identity.ClassName,
                studentRecords.Count,
                required,
                present,
                absent,
                late,
                leave,
                excused,
                CalculateAttendanceRate(present, late, required));
        })
        .OrderBy(x => x.AttendanceRate ?? decimal.MaxValue)
        .ThenBy(x => x.StudentNumber)
        .ToList();

        var recordsBySheet = records
            .GroupBy(x => x.AttendanceSheetId)
            .ToDictionary(x => x.Key, x => x.ToList());
        var sessions = submittedSheets.Select(sheet =>
        {
            var sheetRecords = recordsBySheet.GetValueOrDefault(sheet.Id) ?? [];
            var present = sheetRecords.Count(x => x.Status == AttendanceStatus.Present);
            var absent = sheetRecords.Count(x => x.Status == AttendanceStatus.Absent);
            var late = sheetRecords.Count(x => x.Status == AttendanceStatus.Late);
            var leave = sheetRecords.Count(x => x.Status == AttendanceStatus.Leave);
            var excused = sheetRecords.Count(x => x.Status == AttendanceStatus.Excused);
            var required = sheetRecords.Count - excused;
            return new AttendanceSessionStatistics(
                sheet.Id,
                sheet.Name,
                sheet.AttendanceDate,
                sheetRecords.Count,
                required,
                present,
                absent,
                late,
                leave,
                excused,
                CalculateAttendanceRate(present, late, required));
        }).ToList();

        var totalPresent = records.Count(x => x.Status == AttendanceStatus.Present);
        var totalAbsent = records.Count(x => x.Status == AttendanceStatus.Absent);
        var totalLate = records.Count(x => x.Status == AttendanceStatus.Late);
        var totalLeave = records.Count(x => x.Status == AttendanceStatus.Leave);
        var totalExcused = records.Count(x => x.Status == AttendanceStatus.Excused);
        var totalRequired = records.Count - totalExcused;
        var summary = new AttendanceStatisticsSummary(
            students.Count,
            sessions.Count,
            records.Count,
            totalRequired,
            CalculateAttendanceRate(totalPresent, totalLate, totalRequired),
            students.Count(x =>
                x.RequiredCount > 0 &&
                x.PresentCount == x.RequiredCount),
            students.Count(x => x.AbsentCount > 0 || x.LateCount > 0));
        var distribution = new[]
        {
            new AttendanceStatusStatistics(
                AttendanceStatus.Present,
                SharedResourceText.Get("Attendance.Status.Present"),
                totalPresent),
            new AttendanceStatusStatistics(
                AttendanceStatus.Absent,
                SharedResourceText.Get("Attendance.Status.Absent"),
                totalAbsent),
            new AttendanceStatusStatistics(
                AttendanceStatus.Late,
                SharedResourceText.Get("Attendance.Status.Late"),
                totalLate),
            new AttendanceStatusStatistics(
                AttendanceStatus.Leave,
                SharedResourceText.Get("Attendance.Status.Leave"),
                totalLeave),
            new AttendanceStatusStatistics(
                AttendanceStatus.Excused,
                SharedResourceText.Get("Attendance.Status.Excused"),
                totalExcused)
        };

        return new AttendanceCourseStatistics(
            course,
            summary,
            distribution,
            sessions,
            students);
    }

    private static decimal? CalculateAttendanceRate(
        int present,
        int late,
        int required)
    {
        if (required <= 0) return null;
        return Math.Round(
            (present + late) * 100m / required,
            1,
            MidpointRounding.AwayFromZero);
    }
}

internal sealed record AttendanceStatisticsStudentIdentity(
    Guid StudentId,
    string StudentNumber,
    string StudentName,
    string ClassName);

internal sealed record AttendanceStatisticsSheet(
    Guid Id,
    string Name,
    DateTime AttendanceDate);

internal sealed record AttendanceStatisticsRecord(
    Guid AttendanceSheetId,
    Guid StudentId,
    string StudentNumber,
    string StudentName,
    string ClassName,
    AttendanceStatus Status);
