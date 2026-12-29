using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Attendance.Application.Queries;

internal sealed class AttendanceListQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public async Task<PagedResult<object>> GetMyTasks(
        Guid? academicTermId,
        string? keyword,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        string? classKeyword)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 50);
        var scope = currentUserDataScope.Current;
        var counselorOnly = scope.Scope == DataScope.Class &&
                            scope.IsInRole(SystemRoles.Counselor);
        var tasks = AcademicDataScopeQueries.ForGradesAndAttendance(db, scope).AsNoTracking()
            .Where(x => x.Status == TeachingTaskStatus.Published ||
                        x.Status == TeachingTaskStatus.Closed);
        if (academicTermId.HasValue)
            tasks = tasks.Where(x => x.AcademicTermId == academicTermId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            tasks = tasks.Where(x =>
                x.TaskNumber.Contains(keyword) ||
                x.Name.Contains(keyword) ||
                x.Course!.Code.Contains(keyword) ||
                x.Course.Name.Contains(keyword));
        }
        if (!string.IsNullOrWhiteSpace(classKeyword))
        {
            classKeyword = classKeyword.Trim();
            tasks = tasks.Where(x => x.Classes.Any(item =>
                item.AdministrativeClass!.Code.Contains(classKeyword) ||
                item.AdministrativeClass.Name.Contains(classKeyword) ||
                item.AdministrativeClass.Major!.Name.Contains(classKeyword)));
        }
        var total = await tasks.CountAsync(cancellationToken);
        var interruptedPairs = TeachingTaskRosterQuery.InterruptedPairs(db);
        var result = await tasks
            .OrderBy(x => x.Course!.Code)
            .ThenBy(x => x.TaskNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.Status,
                x.TaskNumber,
                x.Name,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                CourseCode = x.Course!.Code,
                CourseName = x.Course!.Name,
                StudentCount = db.Students.Count(student =>
                    (!counselorOnly ||
                     student.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    student.Status == StudentStatus.Active &&
                    !db.StudentStatusChangeCourseEffects.Any(effect => effect.StudentId == student.Id && effect.TeachingTaskId == x.Id) &&
                    !interruptedPairs.Any(pair => pair.StudentId == student.Id && pair.TeachingTaskId == x.Id) &&
                    (x.Classes.Any(assignment =>
                         assignment.AdministrativeClassId ==
                         student.AdministrativeClassId) ||
                    db.CourseEnrollments.Any(enrollment =>
                        enrollment.StudentId == student.Id &&
                        enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                        enrollment.CourseSelectionOffering!.TeachingTaskId == x.Id))),
                SheetCount = db.AttendanceSheets.Count(sheet =>
                    sheet.TeachingTaskId == x.Id)
            })
            .ToListAsync(cancellationToken);
        return new PagedResult<object>(result, total, page, pageSize);
    }

    public async Task<PagedResult<object>?> GetSheets(
        Guid teachingTaskId,
        string? keyword,
        AttendanceSheetStatus? status,
        AttendanceCheckInMethod? checkInMethod,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 50);
        var scope = currentUserDataScope.Current;
        var counselorOnly = scope.Scope == DataScope.Class &&
                            scope.IsInRole(SystemRoles.Counselor);
        var accessible = await AcademicDataScopeQueries.ForGradesAndAttendance(db, scope)
            .AnyAsync(x => x.Id == teachingTaskId, cancellationToken);
        if (!accessible) return null;

        var source = db.AttendanceSheets.AsNoTracking()
            .Where(x => x.TeachingTaskId == teachingTaskId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.Name.Contains(keyword) || x.Notes!.Contains(keyword));
        }
        if (status.HasValue)
            source = source.Where(x => x.Status == status.Value);
        if (checkInMethod.HasValue)
            source = source.Where(x => x.CheckInMethod == checkInMethod.Value);

        var total = await source.CountAsync(cancellationToken);
        var sheets = await source
            .OrderByDescending(x => x.AttendanceDate)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.AttendanceDate,
                x.PeriodCount,
                x.Status,
                x.CheckInMethod,
                x.CheckInStartsAt,
                x.CheckInEndsAt,
                x.Notes,
                x.SubmittedAt,
                CheckedInCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.CheckInAt != null),
                PresentCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.Status == AttendanceStatus.Present),
                AbsentCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.Status == AttendanceStatus.Absent),
                LateCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.Status == AttendanceStatus.Late),
                LeaveCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.Status == AttendanceStatus.Leave),
                ExcusedCount = x.Records.Count(r =>
                    (!counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId) &&
                    r.Status == AttendanceStatus.Excused),
                TotalCount = x.Records.Count(r =>
                    !counselorOnly || r.Student!.AdministrativeClass!.CounselorUserId == scope.UserId)
            })
            .ToListAsync(cancellationToken);
        return new PagedResult<object>(sheets, total, page, pageSize);
    }
}
