using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Infrastructure.Auth;

public static class AcademicDataScopeQueries
{
    public static IQueryable<Course> ForCourseCatalog(
        AppDbContext db,
        CurrentUserScope scope)
    {
        var source = db.Courses.AsQueryable();
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
        {
            return source.Where(x => x.CollegeId == scope.RestrictedCollegeId);
        }
        if (scope.Scope == DataScope.Class)
        {
            return source.Where(course => db.TeachingTasks.Any(task =>
                task.CourseId == course.Id &&
                task.Classes.Any(item =>
                    item.AdministrativeClass!.CounselorUserId == scope.UserId)));
        }

        var userId = scope.UserId;
        var isTeacher = scope.IsInRole(SystemRoles.Teacher);
        var isStudent = scope.IsInRole(SystemRoles.Student);
        return source.Where(course =>
            isTeacher && db.TeachingTasks.Any(task =>
                task.CourseId == course.Id &&
                task.Teachers.Any(item => item.Teacher!.UserId == userId)) ||
            isStudent && (
                db.TeachingTasks.Any(task =>
                    task.CourseId == course.Id &&
                    task.Classes.Any(item =>
                        item.AdministrativeClass!.Students.Any(student =>
                            student.UserId == userId))) ||
                db.CourseEnrollments.Any(enrollment =>
                    enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                    enrollment.Student!.UserId == userId &&
                    enrollment.CourseSelectionOffering!.TeachingTask!.CourseId ==
                        course.Id)));
    }

    public static IQueryable<Student> ForPersonnelStudents(
        IQueryable<Student> source,
        AppDbContext db,
        CurrentUserScope scope)
    {
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
        {
            return source.Where(x =>
                x.AdministrativeClass!.Major!.CollegeId == scope.RestrictedCollegeId);
        }
        if (scope.Scope == DataScope.Class)
        {
            return source.Where(x =>
                x.AdministrativeClass!.CounselorUserId == scope.UserId);
        }

        var userId = scope.UserId;
        var isTeacher = scope.IsInRole(SystemRoles.Teacher);
        var isStudent = scope.IsInRole(SystemRoles.Student);
        return source.Where(student =>
            isStudent && student.UserId == userId ||
            isTeacher && db.TeachingTasks.Any(task =>
                task.Teachers.Any(item => item.Teacher!.UserId == userId) &&
                task.Classes.Any(item =>
                    item.AdministrativeClassId == student.AdministrativeClassId)));
    }

    // Grade and attendance access includes counselor classes and active enrollments.
    public static IQueryable<TeachingTask> ForGradesAndAttendance(
        AppDbContext db,
        CurrentUserScope scope)
    {
        var source = db.TeachingTasks.AsQueryable();
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
            return source.Where(x => x.Course!.CollegeId == scope.RestrictedCollegeId);
        if (scope.IsInRole(SystemRoles.Counselor))
        {
            return source.Where(task =>
                task.Classes.Any(item =>
                    item.AdministrativeClass!.CounselorUserId == scope.UserId) ||
                db.CourseEnrollments.Any(enrollment =>
                    enrollment.CourseSelectionOffering!.TeachingTaskId == task.Id &&
                    enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                    enrollment.Student!.AdministrativeClass!.CounselorUserId == scope.UserId));
        }
        if (scope.IsInRole(SystemRoles.Teacher))
            return source.Where(x =>
                x.Teachers.Any(item => item.Teacher!.UserId == scope.UserId));
        return source.Where(_ => false);
    }

    // Experiments additionally allow colleges whose teachers deliver the task.
    public static IQueryable<TeachingTask> ForExperiments(
        AppDbContext db,
        CurrentUserScope scope)
    {
        var source = db.TeachingTasks.AsQueryable();
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
        {
            if (!scope.CollegeId.HasValue) return source.Where(_ => false);
            var collegeId = scope.CollegeId.Value;
            return source.Where(x =>
                x.Course!.CollegeId == collegeId ||
                x.Teachers.Any(item => item.Teacher!.CollegeId == collegeId));
        }
        if (scope.IsInRole(SystemRoles.Teacher))
            return source.Where(x =>
                x.Teachers.Any(item =>
                    item.Teacher!.UserId == scope.UserId));
        return source.Where(_ => false);
    }
}
