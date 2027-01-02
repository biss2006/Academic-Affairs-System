using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.CourseSelection;
using Jiaowu.Api.Infrastructure.Excel;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Queries;

internal abstract record RosterResult
{
    public sealed record Missing : RosterResult;
    public sealed record Forbidden : RosterResult;
    public sealed record Conflict(string Detail) : RosterResult;
    public sealed record Data(object Value) : RosterResult;
    public sealed record Workbook(byte[] Bytes, string TaskNumber) : RosterResult;
}

internal sealed class RosterQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private bool CanRead(Guid collegeId, bool assigned)
    {
        var scope = currentUserDataScope.Current;
        return scope.CanAccessCollege(collegeId) || scope.IsInRole(SystemRoles.Teacher) && assigned;
    }

    private IQueryable<CourseEnrollment> Enrolled(Guid id) =>
        db.CourseEnrollments.AsNoTracking().Where(x =>
            x.CourseSelectionOfferingId == id && x.Status == CourseEnrollmentStatus.Enrolled);

    public async Task<RosterResult> GetRoster(
        Guid id,
        string? keyword = null,
        int? grade = null,
        Guid? majorId = null,
        Guid? administrativeClassId = null,
        int studentPage = 1,
        int studentPageSize = 20,
        int waitlistPage = 1,
        int waitlistPageSize = 20,
        CancellationToken cancellationToken = default)
    {
        studentPage = Math.Max(1, studentPage);
        studentPageSize = Math.Clamp(studentPageSize, 10, 100);
        waitlistPage = Math.Max(1, waitlistPage);
        waitlistPageSize = Math.Clamp(waitlistPageSize, 10, 100);
        var offering = await db.CourseSelectionOfferings.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                TaskName = x.TeachingTask.Name,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course!.Name,
                CourseNature = x.TeachingTask.Course.Nature,
                CollegeId = x.TeachingTask.Course.CollegeId,
                Assigned = x.TeachingTask.Teachers.Any(item => item.Teacher!.UserId == currentUserDataScope.Current.UserId),
                RoundStatus = x.CourseSelectionRound!.Status,
                x.Capacity
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (offering is null) return new RosterResult.Missing();
        var scope = currentUserDataScope.Current;
        if (!CanRead(offering.CollegeId, offering.Assigned)) return new RosterResult.Forbidden();

        var rosterSource = db.CourseEnrollments.AsNoTracking().Where(x =>
            x.CourseSelectionOfferingId == id &&
            (x.Status == CourseEnrollmentStatus.Enrolled ||
             x.Status == CourseEnrollmentStatus.Waitlisted));
        var filterOptions = await rosterSource
            .GroupBy(x => new
            {
                Grade = x.Student!.AdministrativeClass!.Grade,
                MajorId = x.Student.AdministrativeClass.MajorId,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                ClassId = x.Student.AdministrativeClassId,
                ClassName = x.Student.AdministrativeClass.Name
            })
            .Select(g => new
            {
                g.Key.Grade,
                g.Key.MajorId,
                g.Key.MajorName,
                g.Key.ClassId,
                g.Key.ClassName,
                Enrolled = g.Count(x => x.Status == CourseEnrollmentStatus.Enrolled),
                Waitlisted = g.Count(x => x.Status == CourseEnrollmentStatus.Waitlisted)
            })
            .ToListAsync(cancellationToken);
        var enrolledCount = filterOptions.Sum(x => x.Enrolled);
        var waitlistedCount = filterOptions.Sum(x => x.Waitlisted);
        if (grade.HasValue)
            rosterSource = rosterSource.Where(x => x.Student!.AdministrativeClass!.Grade == grade.Value);
        if (majorId.HasValue)
            rosterSource = rosterSource.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId.Value);
        if (administrativeClassId.HasValue)
            rosterSource = rosterSource.Where(x => x.Student!.AdministrativeClassId == administrativeClassId.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            rosterSource = rosterSource.Where(x =>
                x.Student!.StudentNumber.Contains(keyword) ||
                x.Student.Name.Contains(keyword) ||
                x.Student.AdministrativeClass!.Name.Contains(keyword));
        }
        var filtered = grade.HasValue || majorId.HasValue || administrativeClassId.HasValue ||
            !string.IsNullOrWhiteSpace(keyword);
        var enrolledTotal = enrolledCount;
        var waitlistedTotal = waitlistedCount;
        if (filtered)
        {
            var totals = await rosterSource.GroupBy(x => x.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);
            enrolledTotal = totals.GetValueOrDefault(CourseEnrollmentStatus.Enrolled);
            waitlistedTotal = totals.GetValueOrDefault(CourseEnrollmentStatus.Waitlisted);
        }

        var students = enrolledTotal == 0 ? [] : await rosterSource
            .Where(x => x.Status == CourseEnrollmentStatus.Enrolled)
            .OrderBy(x => x.Student!.StudentNumber).ThenBy(x => x.Id)
            .Skip((studentPage - 1) * studentPageSize)
            .Take(studentPageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                Grade = x.Student.AdministrativeClass.Grade,
                x.EnrolledAt
            })
            .ToListAsync(cancellationToken);
        var waitlistSource = rosterSource.Where(x => x.Status == CourseEnrollmentStatus.Waitlisted);
        var waitlistedRows = waitlistedTotal == 0 ? [] : await WaitlistOrder.Ordered(waitlistSource)
            .Skip((waitlistPage - 1) * waitlistPageSize)
            .Take(waitlistPageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                Grade = x.Student.AdministrativeClass.Grade,
                x.WaitlistedAt
            })
            .ToListAsync(cancellationToken);
        var positions = filtered && waitlistedRows.Count > 0
            ? await WaitlistOrder.RosterPositionsAsync(db, id, waitlistedRows.Select(x => x.Id).ToArray(), cancellationToken)
            : null;
        var waitlist = waitlistedRows
            .Where(item => positions is null || positions.ContainsKey(item.Id))
            .Select((item, index) => new
            {
                item.Id,
                item.StudentId,
                item.StudentNumber,
                item.Name,
                item.ClassName,
                item.MajorName,
                item.Grade,
                item.WaitlistedAt,
                Position = positions?[item.Id] ?? (waitlistPage - 1) * waitlistPageSize + index + 1
            })
            .ToList();
        return new RosterResult.Data(new
        {
            offering.Id,
            offering.TeachingTaskId,
            offering.TaskNumber,
            offering.TaskName,
            offering.CourseCode,
            offering.CourseName,
            offering.CourseNature,
            offering.Capacity,
            EnrolledCount = enrolledCount,
            Students = students,
            StudentPage = studentPage,
            StudentPageSize = studentPageSize,
            StudentTotal = enrolledTotal,
            WaitlistedCount = waitlistedCount,
            Waitlist = waitlist,
            WaitlistPage = waitlistPage,
            WaitlistPageSize = waitlistPageSize,
            WaitlistTotal = waitlistedTotal,
            FilterOptions = new
            {
                Grades = filterOptions.Select(x => x.Grade).Distinct().OrderBy(x => x),
                Majors = filterOptions.Select(x => new { x.MajorId, x.MajorName }).Distinct()
                    .OrderBy(x => x.MajorName),
                Classes = filterOptions.Select(x => new { x.ClassId, x.ClassName, x.MajorId })
                    .Distinct().OrderBy(x => x.ClassName)
            },
            CanManageWaitlist =
                offering.RoundStatus == CourseSelectionRoundStatus.Open &&
                (scope.IsInRole(SystemRoles.SuperAdmin) ||
                 scope.IsInRole(SystemRoles.AcademicAdmin) ||
                 scope.IsInRole(SystemRoles.CollegeAdmin)),
            CanProxyEnroll =
                CourseSelectionRules.SupportsProxyEnrollment(offering.CourseNature) &&
                offering.RoundStatus != CourseSelectionRoundStatus.Draft &&
                (currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
                 currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin))
        });
    }

    public async Task<RosterResult> GetEligibleStudents(
        Guid id,
        string? keyword = null,
        int page = 1,
        int pageSize = 20,
        bool forceMode = false,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var offering = await db.CourseSelectionOfferings.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.IsOpenToAll,
                CourseNature = x.TeachingTask!.Course!.Nature,
                CollegeId = x.TeachingTask.Course.CollegeId,
                RoundStatus = x.CourseSelectionRound!.Status,
                EligibleGrades = x.CourseSelectionRound.EligibleGrades
                    .Select(item => item.Grade),
                ClassIds = x.TeachingTask.Classes
                    .Select(item => item.AdministrativeClassId)
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (offering is null) return new RosterResult.Missing();
        if (!currentUserDataScope.Current.CanAccessCollege(offering.CollegeId))
            return new RosterResult.Forbidden();
        if (!forceMode && !CourseSelectionRules.SupportsProxyEnrollment(offering.CourseNature))
            return new RosterResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.AdministrativeEnrollmentIsOnlyAvailableForRequiredGeneralCourses"));
        if (offering.RoundStatus == CourseSelectionRoundStatus.Draft)
            return new RosterResult.Conflict(SharedResourceText.Get("CourseSelection.Errors.ThisActionIsOnlyAvailableAfterEnrollmentOpens"));

        var source = db.Students.AsNoTracking()
            .Where(x =>
                x.Status == StudentStatus.Active &&
                !db.CourseEnrollments.Any(enrollment =>
                    enrollment.CourseSelectionOfferingId == id &&
                    enrollment.StudentId == x.Id &&
                    enrollment.Status == CourseEnrollmentStatus.Enrolled));
        if (!forceMode && offering.EligibleGrades.Any())
        {
            source = source.WhereIn(
                offering.EligibleGrades,
                x => x.AdministrativeClass!.Grade);
        }
        if (!forceMode && !offering.IsOpenToAll)
            source = source.WhereIn(offering.ClassIds, x => x.AdministrativeClassId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x =>
                x.StudentNumber.Contains(keyword) ||
                x.Name.Contains(keyword) ||
                x.AdministrativeClass!.Name.Contains(keyword));
        }

        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .OrderBy(x => x.StudentNumber).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentNumber,
                x.Name,
                ClassName = x.AdministrativeClass!.Name,
                Grade = x.AdministrativeClass.Grade,
                MajorName = x.AdministrativeClass.Major!.Name,
                CollegeName = x.AdministrativeClass.Major.College!.Name
            })
            .ToListAsync(cancellationToken);
        return new RosterResult.Data(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    public async Task<RosterResult> ExportRoster(
        Guid id,
        CancellationToken cancellationToken)
    {
        var offering = await db.CourseSelectionOfferings.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.TeachingTask!.TaskNumber,
                CollegeId = x.TeachingTask.Course!.CollegeId,
                Assigned = x.TeachingTask.Teachers.Any(item => item.Teacher!.UserId == currentUserDataScope.Current.UserId)
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (offering is null) return new RosterResult.Missing();
        if (!CanRead(offering.CollegeId, offering.Assigned)) return new RosterResult.Forbidden();

        var students = await Enrolled(id)
            .OrderBy(x => x.Student!.StudentNumber).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                x.EnrolledAt
            })
            .ToListAsync(cancellationToken);

        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.Get("Exports.FileNames.EnrollmentRoster"),
            TabularExport.LocalizeHeaders("StudentNumber", "Name", "Class", "Major", "SelectedAt"),
            students.Select(s => new List<object?>
            {
                s.StudentNumber, s.Name, s.ClassName, s.MajorName,
                s.EnrolledAt.ToString("yyyy-MM-dd HH:mm")
            }).ToList<IReadOnlyList<object?>>());
        return new RosterResult.Workbook(bytes, offering.TaskNumber);
    }
}
