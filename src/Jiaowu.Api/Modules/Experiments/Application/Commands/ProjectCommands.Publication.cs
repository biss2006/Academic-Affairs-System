using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Modules.Experiments.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using System.Text.Json;
using static Jiaowu.Api.Modules.Experiments.Domain.ExperimentRules;

namespace Jiaowu.Api.Modules.Experiments.Application.Commands;

internal sealed partial class ProjectCommands
{
    public Task<ExperimentResult> CorrectPublishedProjectDetails(
        Guid id,
        PublishedExperimentProjectCorrectionRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CorrectPublishedProjectDetailsCore(id, request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CorrectPublishedProjectDetailsCore(
        Guid id,
        PublishedExperimentProjectCorrectionRequest request,
        CancellationToken cancellationToken)
    {
        var project = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (!IsTaskOperable(project.TeachingTask!))
            return ExperimentResult.Archived();
        if (project.Status != ExperimentProjectStatus.Published)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.PublishedOnlyForContentEdit"));
        if (!access.CanCorrectPublishedProject(project.TeachingTask!)) return ExperimentResult.Forbidden();
        if (string.IsNullOrWhiteSpace(request.Name))
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.NameRequired"));

        var changed = project.Name != request.Name.Trim() ||
                      project.Description != Normalize(request.Description) ||
                      project.Requirements != Normalize(request.Requirements);
        project.Name = request.Name.Trim();
        project.Description = Normalize(request.Description);
        project.Requirements = Normalize(request.Requirements);
        if (changed)
            await NotifyProjectCorrectionAsync(project, cancellationToken);
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> PublishProject(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => PublishProjectCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> PublishProjectCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var project = await access.ScopedProjects()
            .Include(x => x.Sessions)
            .ThenInclude(x => x.Instructors)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (PublicationError(project) is { } error)
            return ExperimentResult.Conflict(SharedResourceText.Get(error));
        await ExperimentPublication.StageAsync(db, access, project, cancellationToken);
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> PublishProjects(
        ExperimentProjectBulkRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => PublishProjectsCore(request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> PublishProjectsCore(
        ExperimentProjectBulkRequest request,
        CancellationToken cancellationToken)
    {
        var ids = ValidateBulkProjectIds(request.ProjectIds);
        if (ids is null) return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.SelectionCountRange"));
        var projects = await access.ScopedProjects().AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.TeachingTask!.Status })
            .ToListAsync(cancellationToken);
        if (projects.Count != ids.Count)
            return ExperimentResult.Missing();
        if (projects.Any(x => x.Status != TeachingTaskStatus.Published))
            return ExperimentResult.Archived();
        var userId = access.Scope.UserId;
        if (userId == Guid.Empty) return ExperimentResult.Forbidden();
        var job = new ExamPublishJob
        {
            Kind = ExamPublishJobKind.ExperimentProjects,
            PlanId = ids[0],
            RequestedByUserId = userId,
            ProjectIdsJson = JsonSerializer.Serialize(ids),
            CurrentStep = "Experiments.Job.Queued"
        };
        db.ExamPublishJobs.Add(job);
        db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
            BackgroundJobKind.ExamPublish, job.Id));
        return ExperimentResult.Queued(new { JobId = job.Id, Status = job.Status, Message = SharedResourceText.Get("Experiments.Messages.PublishQueued") });
    }

    public Task<ExperimentResult> CloseProject(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CloseProjectCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CloseProjectCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var project = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (!IsTaskOperable(project.TeachingTask!))
            return ExperimentResult.Archived();
        if (project.Status != ExperimentProjectStatus.Published)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.PublishedOnlyForClose"));
        project.Status = ExperimentProjectStatus.Closed;
        project.ClosedAt = DateTime.UtcNow;
        return ExperimentResult.Updated();
    }

    private async Task NotifyProjectCorrectionAsync(
        ExperimentProject project,
        CancellationToken cancellationToken)
    {
        var userIds = await access.RosterUserIdsAsync(project.TeachingTaskId, cancellationToken);
        if (userIds.Count == 0) return;
        NotificationService.StageToUserIds(
            db,
            userIds,
            NotificationText.Resource("Notifications.Templates.Experiments.ProjectUpdated"),
            NotificationText.Resource("Notifications.Templates.Experiments.ProjectUpdatedDetail", project.TeachingTask!.Course!.Name, project.Name),
            "/experiments",
            NotificationCategory.Schedule);
    }
}
