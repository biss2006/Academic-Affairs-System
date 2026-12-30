using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Evaluations.Application;

internal sealed class EvaluationAccess(AppDbContext db, CurrentUserScope scope)
{
    internal IQueryable<CourseEnrollment> Enrollments(Guid studentId) =>
        db.CourseEnrollments.AsNoTracking().Where(e =>
            e.Status == CourseEnrollmentStatus.Enrolled && e.StudentId == studentId);

    internal IQueryable<TeachingTask> EnrolledTasks(Guid studentId) =>
        Enrollments(studentId).Select(e => e.CourseSelectionOffering!.TeachingTask!);

    internal IQueryable<TeachingTask> ScopedTeachingTasks()
    {
        if (scope.Scope == DataScope.Self && scope.IsInRole(SystemRoles.Teacher))
            return db.TeachingTasks.Where(t => t.Teachers.Any(a => a.Teacher!.UserId == scope.UserId));

        return scope.RestrictedCollegeId is { } collegeId
            ? db.TeachingTasks.Where(x => x.Course!.CollegeId == collegeId)
            : db.TeachingTasks;
    }

    internal Task<Guid?> CurrentTeacherId(CancellationToken cancellationToken) => db.Teachers
        .Where(x => x.UserId == scope.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(cancellationToken);
}
