using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Teaching;

namespace Jiaowu.Api.Modules.Scheduling.Application;

internal sealed class TeachingTaskAccess(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal IQueryable<TeachingTask> ScopedTasks()
    {
        var source = db.TeachingTasks.AsQueryable();
        var collegeId = ScopedCollegeId();
        return collegeId.HasValue
            ? source.Where(x => x.Course!.CollegeId == collegeId.Value)
            : source;
    }

    internal Guid? ScopedCollegeId()
        => currentUserDataScope.Current.RestrictedCollegeId;

    internal bool CanManage(Course course) =>
        TeachingTaskMaintenancePolicy.CanManage(
            currentUserDataScope.Current,
            course.CollegeId,
            course.Nature);

    internal async Task<ScheduleResult?> MoodleCourseError(Guid courseId, CancellationToken cancellationToken)
    {
        var course = await db.Courses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == courseId, cancellationToken);
        if (course is null) return ScheduleResult.Missing();
        return CanManage(course) ? null : new ScheduleResult(ScheduleStatus.Denied);
    }

    internal IQueryable<TeachingTask> PublishedTasks(Guid termId, Guid courseId) =>
        ScopedTasks().Where(x => x.AcademicTermId == termId && x.CourseId == courseId &&
            x.Status == TeachingTaskStatus.Published);
}
