using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Academic;

public sealed record CurrentCourseStudent(Guid Id, Guid AdministrativeClassId);

public sealed record CurrentCourseItem(
    Guid CourseId,
    string CourseCode,
    string CourseName,
    decimal Credits);

public sealed record StudentCurrentCourseSummary(
    IReadOnlyList<CurrentCourseItem> Courses,
    decimal TotalCredits);

public static class StudentCurrentCourseQuery
{
    public static async Task<IReadOnlyDictionary<Guid, StudentCurrentCourseSummary>>
        GetAsync(
            AppDbContext db,
            IReadOnlyList<CurrentCourseStudent> students,
            CancellationToken cancellationToken)
    {
        if (students.Count == 0)
            return new Dictionary<Guid, StudentCurrentCourseSummary>();

        var studentIds = students.Select(x => x.Id).Distinct().ToArray();
        var classIds = students.Select(x => x.AdministrativeClassId).Distinct().ToArray();
        var currentTasks = db.TeachingTasks.AsNoTracking()
            .Where(x => x.Status == TeachingTaskStatus.Published && x.AcademicTerm!.IsCurrent);
        var taskClasses = db.TeachingTaskClasses.AsNoTracking()
            .WhereIn(classIds, x => x.AdministrativeClassId);
        var enrollments = db.CourseEnrollments.AsNoTracking()
            .Where(x => x.Status == CourseEnrollmentStatus.Enrolled)
            .WhereIn(studentIds, x => x.StudentId);

        var assigned = await (
                from link in taskClasses
                join task in currentTasks on link.TeachingTaskId equals task.Id
                join course in db.Courses.AsNoTracking() on task.CourseId equals course.Id
                select new CurrentCourseAssignment(
                    null,
                    link.AdministrativeClassId,
                    course.Id,
                    course.Code,
                    course.Name,
                    course.Credits))
            .ToListAsync(cancellationToken);

        var enrolled = await (
                from enrollment in enrollments
                join offering in db.CourseSelectionOfferings.AsNoTracking()
                    on enrollment.CourseSelectionOfferingId equals offering.Id
                join task in currentTasks on offering.TeachingTaskId equals task.Id
                join course in db.Courses.AsNoTracking() on task.CourseId equals course.Id
                select new CurrentCourseAssignment(
                    enrollment.StudentId,
                    null,
                    course.Id,
                    course.Code,
                    course.Name,
                    course.Credits))
            .ToListAsync(cancellationToken);

        var assignedByClass = assigned.GroupBy(x => x.AdministrativeClassId!.Value)
            .ToDictionary(x => x.Key, x => x.ToList());
        var enrolledByStudent = enrolled.GroupBy(x => x.StudentId!.Value)
            .ToDictionary(x => x.Key, x => x.ToList());

        return students.ToDictionary(
            student => student.Id,
            student =>
            {
                var courses = (assignedByClass.GetValueOrDefault(student.AdministrativeClassId) ?? [])
                    .Concat(enrolledByStudent.GetValueOrDefault(student.Id) ?? [])
                    .GroupBy(x => x.CourseId)
                    .Select(x => x.First())
                    .OrderBy(x => x.CourseCode)
                    .Select(x => new CurrentCourseItem(
                        x.CourseId,
                        x.CourseCode,
                        x.CourseName,
                        x.Credits))
                    .ToList();
                return new StudentCurrentCourseSummary(courses, courses.Sum(x => x.Credits));
            });
    }

    private sealed record CurrentCourseAssignment(
        Guid? StudentId,
        Guid? AdministrativeClassId,
        Guid CourseId,
        string CourseCode,
        string CourseName,
        decimal Credits);
}
