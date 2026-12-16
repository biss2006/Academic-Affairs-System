using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Approvals.Application;

internal sealed class ExperimentGradeAccess(AppDbContext db, CurrentUserScope current)
{
    public static bool IsTaskOperable(TeachingTaskStatus status) => status == TeachingTaskStatus.Published;

    public IQueryable<ExperimentProject> ScopedProjects()
    {
        if (current.Scope == DataScope.Self && current.IsInRole(SystemRoles.Teacher))
            return db.ExperimentProjects.Where(x =>
                (x.ArrangementMode == ExperimentArrangementMode.Centralized &&
                 x.TeachingTask!.Teachers.Any(item =>
                     item.Teacher!.UserId == current.UserId)) ||
                (x.ArrangementMode == ExperimentArrangementMode.SelfScheduled &&
                 x.Sessions.Any(session => session.Instructors.Any(instructor =>
                     instructor.Teacher!.UserId == current.UserId))));
        var taskIds = AcademicDataScopeQueries.ForExperiments(db, current).Select(x => x.Id);
        return db.ExperimentProjects.Where(x =>
            taskIds.Contains(x.TeachingTaskId));
    }

    public IQueryable<ExperimentGradeSheet> ScopedSheets()
    {
        var projectIds = ScopedProjects().Select(x => x.Id);
        return db.ExperimentGradeSheets.Where(x =>
            projectIds.Contains(x.ExperimentProjectId));
    }

    public bool CanReviewCollege(Guid collegeId)
    {
        if (!current.IsInRole(SystemRoles.SuperAdmin) &&
            !current.IsInRole(SystemRoles.AcademicAdmin) &&
            !current.IsInRole(SystemRoles.CollegeAdmin))
            return false;
        return current.Scope == DataScope.All ||
               current.RestrictedCollegeId == collegeId;
    }
}
