using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Infrastructure.Teaching;

public static class TeachingTaskRosterQuery
{
    public static IQueryable<Student> ForTask(AppDbContext db, Guid teachingTaskId) =>
        db.Students.Where(student =>
            (student.Status == StudentStatus.Active &&
             db.TeachingTaskClasses.Any(assignment =>
                 assignment.TeachingTaskId == teachingTaskId &&
                 assignment.AdministrativeClassId == student.AdministrativeClassId)) ||
            db.CourseEnrollments.Any(enrollment =>
                enrollment.StudentId == student.Id &&
                enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                enrollment.CourseSelectionOffering!.TeachingTaskId == teachingTaskId));
}
