using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Experiments.Domain;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Experiments.Application.Commands;

internal sealed class PublishProjectsJob(AppDbContext db)
{
    public async Task<bool> ExecuteAsync(Guid id, CancellationToken token)
    {
        var outcome = await CommandTransaction.ExecuteAsync(db, async () =>
        {
            var job = await db.ExamPublishJobs.SingleOrDefaultAsync(x =>
                x.Id == id && x.Kind == ExamPublishJobKind.ExperimentProjects, token);
            if (job is null || job.Status is ExamPublishJobStatus.Succeeded or ExamPublishJobStatus.Failed)
                return Outcome.Skipped;

            job.StartedAt ??= DateTime.UtcNow;
            var error = await PublishAsync(job, token);
            job.Status = error is null ? ExamPublishJobStatus.Succeeded : ExamPublishJobStatus.Failed;
            job.ErrorMessage = error;
            job.CurrentStep = $"Experiments.Job.{job.Status}";
            job.ActivePlanId = null;
            job.CompletedAt = DateTime.UtcNow;
            return error is null ? Outcome.Published : Outcome.Rejected;
        }, result => result is Outcome.Published or Outcome.Rejected,
            null, token);
        return outcome == Outcome.Published;
    }

    private async Task<string?> PublishAsync(ExamPublishJob job, CancellationToken token)
    {
        var ids = JsonSerializer.Deserialize<Guid[]>(job.ProjectIdsJson ?? "[]");
        if (ids is null || ids.Length is 0 or > 100 || ids.Contains(Guid.Empty))
            return "Experiments.Job.Invalid";

        const string unavailable = "Experiments.Messages.ProjectsOutsideScope";
        var user = await db.Users.AsNoTracking()
            .Where(x => x.Id == job.RequestedByUserId && x.IsEnabled)
            .Select(x => new { x.Id, x.CollegeId, x.LockoutEnabled, x.LockoutEnd }).SingleOrDefaultAsync(token);
        if (user is null || (user.LockoutEnabled && user.LockoutEnd > DateTimeOffset.UtcNow)) return unavailable;
        var roles = (await (from assignment in db.UserRoles
                           join role in db.Roles on assignment.RoleId equals role.Id
                           where assignment.UserId == user.Id && role.Name != null
                           select role.Name!).ToListAsync(token)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!roles.Overlaps([SystemRoles.SuperAdmin, SystemRoles.AcademicAdmin, SystemRoles.CollegeAdmin, SystemRoles.Teacher]))
            return unavailable;

        var scope = new CurrentUserScope(user.Id, null, user.CollegeId, EffectiveDataScopeResolver.Resolve(roles), roles);
        var access = new ExperimentAccess(db, scope);
        var projects = await access.ScopedProjects()
            .Include(x => x.Sessions).ThenInclude(x => x.Instructors)
            .Include(x => x.TeachingTask).ThenInclude(x => x!.Course)
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(token);
        if (projects.Count != ids.Length) return unavailable;
        foreach (var project in projects)
            if (ExperimentRules.PublicationError(project) is { } error) return error;

        foreach (var project in projects)
            await ExperimentPublication.StageAsync(db, access, project, token);
        return null;
    }

    private enum Outcome { Skipped, Rejected, Published }
}
