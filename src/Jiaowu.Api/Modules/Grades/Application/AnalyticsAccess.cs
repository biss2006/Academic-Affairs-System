using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Grades.Application;

internal sealed class AnalyticsAccess(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal bool CanModerateComments() =>
        currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin);

    internal Task<bool> CanAccessCommentCourseAsync(
        Guid courseId,
        CancellationToken cancellationToken) =>
        db.TeachingTaskGradeStatistics.AsNoTracking().AnyAsync(x =>
            x.CourseId == courseId &&
            VisibleTeachingTasks().Any(task => task.Id == x.TeachingTaskId),
            cancellationToken);

    internal IQueryable<TeachingTask> VisibleTeachingTasks()
    {
        var scope = currentUserDataScope.Current;
        var source = db.TeachingTasks.AsQueryable();
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
            return source.Where(x => x.Course!.CollegeId == scope.RestrictedCollegeId);
        if (scope.IsInRole(SystemRoles.Teacher))
            return source.Where(x =>
                x.Teachers.Any(link => link.Teacher!.UserId == scope.UserId));
        return source.Where(_ => false);
    }
}
