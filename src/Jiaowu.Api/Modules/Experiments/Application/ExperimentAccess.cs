using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Experiments.Application;

internal sealed class ExperimentAccess(AppDbContext db, CurrentUserScope current)
{
    public CurrentUserScope Scope => current;

    public IQueryable<TeachingTask> AccessibleTeachingTasks() =>
        AcademicDataScopeQueries.ForExperiments(db, current);

    public IQueryable<ExperimentProject> ScopedProjects()
    {
        var taskIds = AccessibleTeachingTasks().Select(x => x.Id);
        return db.ExperimentProjects.Where(x =>
            taskIds.Contains(x.TeachingTaskId));
    }

    public Task<ExperimentSession?> LoadManagedSessionAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        db.ExperimentSessions
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.AcademicTerm)
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Course)
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .Include(x => x.Instructors)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public bool CanManageSession(ExperimentSession session)
    {
        var scope = current;
        if (scope.Scope == DataScope.All) return true;
        if (scope.Scope == DataScope.College && scope.CollegeId.HasValue)
        {
            var collegeId = scope.CollegeId.Value;
            var task = session.ExperimentProject?.TeachingTask;
            return task?.Course?.CollegeId == collegeId ||
                   task?.Teachers.Any(item =>
                       item.Teacher?.CollegeId == collegeId) == true;
        }
        return scope.IsInRole(SystemRoles.Teacher) &&
               session.Instructors.Any(instructor =>
                   instructor.Teacher?.UserId == scope.UserId);
    }

    public bool CanCorrectPublishedProject(TeachingTask task)
    {
        var scope = current;
        return scope.IsInRole(SystemRoles.SuperAdmin) ||
               scope.IsInRole(SystemRoles.AcademicAdmin) ||
               scope.IsInRole(SystemRoles.CollegeAdmin) ||
               task.Teachers.Any(item =>
                   item.Teacher?.UserId == scope.UserId);
    }

    public Task<Student?> CurrentStudentAsync(
        CancellationToken cancellationToken) =>
        db.Students.FirstOrDefaultAsync(x =>
            x.UserId == current.UserId &&
            x.Status == StudentStatus.Active,
            cancellationToken);

    public Task<List<Guid>> RosterUserIdsAsync(
        Guid teachingTaskId,
        CancellationToken cancellationToken) =>
        TeachingTaskRosterQuery.ForTask(db, teachingTaskId)
            .Where(x => x.UserId.HasValue)
            .Select(x => x.UserId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
}
