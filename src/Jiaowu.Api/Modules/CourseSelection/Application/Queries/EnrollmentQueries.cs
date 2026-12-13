using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.CourseSelection.Contracts;
using Jiaowu.Api.Contracts;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Queries;

internal sealed class EnrollmentQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public async Task<PagedResult<CourseEnrollmentListItem>> GetEnrollments(
        CourseEnrollmentQuery query,
        CancellationToken cancellationToken)
    {
        var source = ApplyEnrollmentFilters(ScopedEnrollments(), query);
        var total = await source.CountAsync(cancellationToken);
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var items = await ProjectEnrollments(OrderEnrollments(source))
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return new(items, total, page, pageSize);
    }

    public async Task<PagedResult<StudentEnrollmentSummary>> GetStudentEnrollmentSummaries(
        CourseEnrollmentQuery query,
        CancellationToken cancellationToken)
    {
        var source = ApplyEnrollmentFilters(ScopedEnrollments(), query);
        var matchingStudentIds = source.Select(x => x.StudentId).Distinct();
        var total = await matchingStudentIds.CountAsync(cancellationToken);
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var pageStudentQuery = db.Students.AsNoTracking()
            .Where(x => matchingStudentIds.Contains(x.Id))
            .OrderBy(x => x.StudentNumber).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize);
        var pageStudents = await pageStudentQuery
            .Select(x => new EnrollmentStudentIdentity(
                x.Id, x.StudentNumber, x.Name, x.AdministrativeClass!.Major!.Name,
                x.AdministrativeClass.Name, x.AdministrativeClass.Grade))
            .ToListAsync(cancellationToken);
        if (pageStudents.Count == 0)
        {
            return new([], total, page, pageSize);
        }

        // MySql.EntityFrameworkCore 10 cannot type-map a parameterized Guid collection.
        // Keep the paged IDs as a server-side subquery instead of materializing Guid[].
        var pageStudentIds = pageStudentQuery.Select(x => x.Id);
        var enrollments = await ProjectEnrollments(OrderEnrollments(source.Where(x =>
                pageStudentIds.Contains(x.StudentId))))
            .ToListAsync(cancellationToken);
        var enrollmentsByStudent = enrollments.ToLookup(x => x.StudentId);
        var summaries = pageStudents.Select(student =>
        {
            var courses = enrollmentsByStudent[student.StudentId].ToList();
            return new StudentEnrollmentSummary(
                student.StudentId, student.StudentNumber, student.StudentName,
                student.MajorName, student.ClassName, student.Grade, courses,
                courses.Count, courses.Where(x => x.Status == CourseEnrollmentStatus.Enrolled)
                    .Sum(x => x.Credits));
        }).ToList();
        return new(summaries, total, page, pageSize);
    }

    public IQueryable<CourseEnrollmentListItem> Export(CourseEnrollmentQuery query, bool byStudent)
    {
        var source = ApplyEnrollmentFilters(ScopedEnrollments(), query);
        var ordered = byStudent
            ? source.OrderBy(x => x.Student!.StudentNumber).ThenBy(x => x.StudentId)
                .ThenByDescending(x => x.CourseSelectionOffering!.CourseSelectionRound!.AcademicTerm!.StartDate)
                .ThenBy(x => x.CourseSelectionOffering!.TeachingTask!.Course!.Code)
                .ThenBy(x => x.Id)
            : OrderEnrollments(source);
        return ProjectEnrollments(ordered);
    }

    private IQueryable<CourseEnrollment> ScopedEnrollments()
    {
        var source = db.CourseEnrollments.AsNoTracking();
        var scope = currentUserDataScope.Current;
        return scope.Scope == DataScope.All
            ? source
            : source.Where(x =>
                x.CourseSelectionOffering!.TeachingTask!.Course!.CollegeId ==
                scope.RestrictedCollegeId);
    }

    private IQueryable<CourseEnrollment> ApplyEnrollmentFilters(
        IQueryable<CourseEnrollment> source,
        CourseEnrollmentQuery query)
    {
        if (query.AcademicTermId.HasValue)
            source = source.Where(x => x.CourseSelectionOffering!.CourseSelectionRound!
                .AcademicTermId == query.AcademicTermId.Value);
        if (query.CourseId.HasValue)
            source = source.Where(x => x.CourseSelectionOffering!.TeachingTask!.CourseId ==
                query.CourseId.Value);
        if (query.CollegeId.HasValue)
            source = source.Where(x => x.CourseSelectionOffering!.TeachingTask!.Course!.CollegeId ==
                query.CollegeId.Value);
        if (query.MajorId.HasValue)
            source = source.Where(x => x.Student!.AdministrativeClass!.MajorId ==
                query.MajorId.Value);
        if (query.AdministrativeClassId.HasValue)
            source = source.Where(x => x.Student!.AdministrativeClassId ==
                query.AdministrativeClassId.Value);
        if (query.Grade.HasValue)
            source = source.Where(x => x.Student!.AdministrativeClass!.Grade == query.Grade.Value);
        if (query.EnrollmentYear.HasValue)
            source = source.Where(x => x.Student!.EnrollmentYear == query.EnrollmentYear.Value);
        if (query.Status.HasValue)
            source = source.Where(x => x.Status == query.Status.Value);
        if (query.EnrollmentType.HasValue)
            source = source.Where(x => x.EnrollmentType == query.EnrollmentType.Value);
        if (query.ExemptionStatus.HasValue)
            source = source.Where(x => db.CourseExemptions
                .Where(exemption => exemption.StudentId == x.StudentId &&
                    exemption.TeachingTaskId == x.CourseSelectionOffering!.TeachingTaskId)
                .OrderByDescending(exemption => exemption.CreatedAt)
                .ThenByDescending(exemption => exemption.Id)
                .Select(exemption => (ApprovalStatus?)exemption.Status)
                .FirstOrDefault() == query.ExemptionStatus.Value);
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var keyword = query.Keyword.Trim();
            source = source.Where(x =>
                x.Student!.StudentNumber.Contains(keyword) ||
                x.Student.Name.Contains(keyword) ||
                x.CourseSelectionOffering!.TeachingTask!.Course!.Code.Contains(keyword) ||
                x.CourseSelectionOffering.TeachingTask.Course.Name.Contains(keyword) ||
                x.CourseSelectionOffering.TeachingTask.TaskNumber.Contains(keyword));
        }
        return source;
    }

    private static IOrderedQueryable<CourseEnrollment> OrderEnrollments(
        IQueryable<CourseEnrollment> source) => source
        .OrderByDescending(x => x.CourseSelectionOffering!.CourseSelectionRound!
            .AcademicTerm!.StartDate)
        .ThenBy(x => x.CourseSelectionOffering!.TeachingTask!.Course!.Code)
        .ThenBy(x => x.Student!.StudentNumber)
        .ThenBy(x => x.Id);

    private IQueryable<CourseEnrollmentListItem> ProjectEnrollments(
        IQueryable<CourseEnrollment> source) => source.Select(x => new CourseEnrollmentListItem(
            x.Id,
            x.StudentId,
            x.CourseSelectionOfferingId,
            x.CourseSelectionOffering!.CourseSelectionRound!.AcademicTerm!.Name,
            x.CourseSelectionOffering.CourseSelectionRound.AcademicTerm.StartDate,
            x.CourseSelectionOffering.TeachingTask!.Course!.College!.Name,
            x.CourseSelectionOffering.TeachingTask.Course.Code,
            x.CourseSelectionOffering.TeachingTask.Course.Name,
            x.CourseSelectionOffering.TeachingTask.TaskNumber,
            x.CourseSelectionOffering.TeachingTask.Course.Credits,
            x.Student!.StudentNumber,
            x.Student.Name,
            x.Student.AdministrativeClass!.Major!.Name,
            x.Student.AdministrativeClass.Name,
            x.Student.AdministrativeClass.Grade,
            x.Status,
            x.EnrollmentType,
            x.EnrolledAt,
            x.WithdrawnAt,
            db.CourseExemptions
                .Where(exemption => exemption.StudentId == x.StudentId &&
                    exemption.TeachingTaskId == x.CourseSelectionOffering.TeachingTaskId)
                .OrderByDescending(exemption => exemption.CreatedAt)
                .ThenByDescending(exemption => exemption.Id)
                .Select(exemption => (ApprovalStatus?)exemption.Status)
                .FirstOrDefault()));
}
