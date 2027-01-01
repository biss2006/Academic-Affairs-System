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

internal sealed partial class ProjectCommands(
    AppDbContext db, ExperimentAccess access, IStringLocalizer<SharedResource>? localizer)
{
    public Task<ExperimentResult> CreateProject(
        ExperimentProjectRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => CreateProjectCore(request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> CreateProjectCore(
        ExperimentProjectRequest request,
        CancellationToken cancellationToken)
    {
        var task = await access.AccessibleTeachingTasks().AsNoTracking()
            .Include(x => x.AcademicTerm)
            .FirstOrDefaultAsync(x =>
                x.Id == request.TeachingTaskId &&
                x.Status == TeachingTaskStatus.Published,
                cancellationToken);
        if (task is null)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Task.Unavailable"));

        var problem = ValidateProjectRequest(request, task.AcademicTerm!);
        if (problem is not null) return ExperimentResult.Invalid(problem);
        var scheduleEntry = await ValidateScheduleEntryAsync(
            request, task.Id, cancellationToken);
        if (scheduleEntry.Problem is not null) return ExperimentResult.Invalid(scheduleEntry.Problem);

        var code = request.Code.Trim();
        if (await db.ExperimentProjects.AnyAsync(x =>
                x.TeachingTaskId == request.TeachingTaskId &&
                x.Code == code,
                cancellationToken))
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.DuplicateCode"));

        var project = new ExperimentProject
        {
            TeachingTaskId = request.TeachingTaskId,
            ScheduleEntryId = scheduleEntry.Entry?.Id,
            Code = code,
            Name = request.Name.Trim(),
            ArrangementMode = request.ArrangementMode,
            Description = Normalize(request.Description),
            Requirements = Normalize(request.Requirements),
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            SelectionStartsAt = NormalizeSelectionTime(request.SelectionStartsAt),
            SelectionEndsAt = NormalizeSelectionTime(request.SelectionEndsAt)
        };
        db.ExperimentProjects.Add(project);
        return ExperimentResult.Created(new { project.Id });
    }

    public Task<ExperimentResult> UpdateProject(
        Guid id,
        ExperimentProjectRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => UpdateProjectCore(id, request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> UpdateProjectCore(
        Guid id,
        ExperimentProjectRequest request,
        CancellationToken cancellationToken)
    {
        var project = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.AcademicTerm)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (!IsTaskOperable(project.TeachingTask!))
            return ExperimentResult.Archived();
        if (project.Status != ExperimentProjectStatus.Draft)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.DraftOnlyForEdit"));
        if (project.TeachingTaskId != request.TeachingTaskId)
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.TaskCannotChange"));

        var problem = ValidateProjectRequest(
            request,
            project.TeachingTask!.AcademicTerm!);
        if (problem is not null) return ExperimentResult.Invalid(problem);
        var scheduleEntry = await ValidateScheduleEntryAsync(
            request, project.TeachingTaskId, cancellationToken);
        if (scheduleEntry.Problem is not null) return ExperimentResult.Invalid(scheduleEntry.Problem);

        var code = request.Code.Trim();
        if (await db.ExperimentProjects.AnyAsync(x =>
                x.Id != id &&
                x.TeachingTaskId == request.TeachingTaskId &&
                x.Code == code,
                cancellationToken))
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.DuplicateCode"));

        project.Code = code;
        project.Name = request.Name.Trim();
        project.ArrangementMode = request.ArrangementMode;
        project.ScheduleEntryId = scheduleEntry.Entry?.Id;
        project.Description = Normalize(request.Description);
        project.Requirements = Normalize(request.Requirements);
        project.StartDate = request.StartDate;
        project.EndDate = request.EndDate;
        project.SelectionStartsAt = NormalizeSelectionTime(request.SelectionStartsAt);
        project.SelectionEndsAt = NormalizeSelectionTime(request.SelectionEndsAt);
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> DeleteProject(
        Guid id,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => DeleteProjectCore(id, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> DeleteProjectCore(
        Guid id,
        CancellationToken cancellationToken)
    {
        var project = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (project is null) return ExperimentResult.Missing();
        if (!IsTaskOperable(project.TeachingTask!))
            return ExperimentResult.Archived();
        if (project.Status != ExperimentProjectStatus.Draft)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.DraftOnlyForDelete"));

        db.ExperimentProjects.Remove(project);
        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> UpdateProjectNames(
        ExperimentProjectBatchNamesRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => UpdateProjectNamesCore(request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> UpdateProjectNamesCore(
        ExperimentProjectBatchNamesRequest request,
        CancellationToken cancellationToken)
    {
        var ids = ValidateBulkProjectIds(request.ProjectIds);
        if (ids is null) return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.SelectionCountRange"));

        var names = NormalizeBatchProjectNames(request.Names);
        if (names is null || names.Count != ids.Count || names.Any(name => string.IsNullOrWhiteSpace(name) || name.Length > 120))
            return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.NamePerSelectionRequired"));

        var projects = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(cancellationToken);
        if (projects.Count != ids.Count) return ExperimentResult.Missing();
        if (projects.Any(x => x.Status != ExperimentProjectStatus.Draft))
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.BulkRenameDraftOnly"));
        if (projects.Any(x => !IsTaskOperable(x.TeachingTask!)))
            return ExperimentResult.Archived();

        var projectsById = projects.ToDictionary(x => x.Id);
        for (var index = 0; index < ids.Count; index++)
            projectsById[ids[index]].Name = names[index];

        return ExperimentResult.Updated();
    }

    public Task<ExperimentResult> DeleteProjects(
        ExperimentProjectBulkRequest request,
        CancellationToken cancellationToken) =>
        ExperimentTransaction.ExecuteAsync(db, () => DeleteProjectsCore(request, cancellationToken), cancellationToken);

    private async Task<ExperimentResult> DeleteProjectsCore(
        ExperimentProjectBulkRequest request,
        CancellationToken cancellationToken)
    {
        var ids = ValidateBulkProjectIds(request.ProjectIds);
        if (ids is null) return ExperimentResult.Invalid(SharedResourceText.Get("Experiments.Project.SelectionCountRange"));
        var projects = await access.ScopedProjects()
            .Include(x => x.TeachingTask)
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(cancellationToken);
        if (projects.Count != ids.Count) return ExperimentResult.Missing();
        if (projects.Any(x => x.Status != ExperimentProjectStatus.Draft))
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Project.BulkDeleteDraftOnly"));
        if (projects.Any(x => !IsTaskOperable(x.TeachingTask!)))
            return ExperimentResult.Archived();

        db.ExperimentProjects.RemoveRange(projects);
        return ExperimentResult.Updated();
    }

    private static List<Guid>? ValidateBulkProjectIds(IReadOnlyList<Guid>? projectIds)
    {
        var ids = projectIds?.Where(x => x != Guid.Empty).Distinct().ToList();
        return ids is { Count: > 0 and <= 100 } ? ids : null;
    }

    private string? ValidateProjectRequest(
        ExperimentProjectRequest request,
        AcademicTerm term)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
            return SharedResourceText.Get(localizer, "Experiments.Project.CodeRequired");
        if (string.IsNullOrWhiteSpace(request.Name))
            return SharedResourceText.Get(localizer, "Experiments.Project.NameRequired");
        if (!Enum.IsDefined(request.ArrangementMode))
            return SharedResourceText.Get(localizer, "Experiments.Project.ArrangementModeInvalid");
        if (request.StartDate > request.EndDate)
            return SharedResourceText.Get(localizer, "Experiments.Project.DateRangeInvalid");
        if (request.ArrangementMode == ExperimentArrangementMode.SelfScheduled &&
            request.SelectionStartsAt.HasValue != request.SelectionEndsAt.HasValue)
            return SharedResourceText.Get(localizer, "Experiments.Project.EnrollmentTimesRequiredTogether");
        if (request.SelectionStartsAt.HasValue && request.SelectionEndsAt.HasValue &&
            request.SelectionStartsAt >= request.SelectionEndsAt)
            return SharedResourceText.Get(localizer, "Experiments.Project.EnrollmentTimeRangeInvalid");
        if (request.StartDate < term.StartDate ||
            request.EndDate > term.EndDate)
            return SharedResourceText.Get(localizer, "Experiments.Project.DatesOutsideTerm");
        return null;
    }

    private async Task<(ScheduleEntry? Entry, string? Problem)> ValidateScheduleEntryAsync(
        ExperimentProjectRequest request,
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        if (request.ArrangementMode == ExperimentArrangementMode.SelfScheduled)
            return request.ScheduleEntryId.HasValue
                ? (null, SharedResourceText.Get("Experiments.Project.SelfScheduledBinding"))
                : (null, null);
        if (!request.ScheduleEntryId.HasValue)
            return (null, SharedResourceText.Get("Experiments.Project.CentralizedBinding"));

        var entry = await db.ScheduleEntries
            .Include(x => x.SchedulePlan)
            .FirstOrDefaultAsync(x => x.Id == request.ScheduleEntryId, cancellationToken);
        if (entry is null || entry.SchedulePlan!.Status != SchedulePlanStatus.Published ||
            entry.Kind != ScheduleEntryKind.Experiment || !entry.ClassroomId.HasValue ||
            entry.TeachingTaskId != teachingTaskId)
            return (null, SharedResourceText.Get("Experiments.Project.InvalidScheduleEntry"));
        if (!await access.AccessibleTeachingTasks().AnyAsync(x => x.Id == teachingTaskId, cancellationToken))
            return (null, SharedResourceText.Get("Experiments.Task.OutsideScope"));
        return (entry, null);
    }
}
