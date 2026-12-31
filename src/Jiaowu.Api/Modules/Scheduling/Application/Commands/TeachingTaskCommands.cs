using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Scheduling.Domain;
using Jiaowu.Api.Modules.Scheduling.Contracts;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed partial class TeachingTaskCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope, IAppCache cache)
{
    private readonly TeachingTaskAccess access = new(db, currentUserDataScope);

    internal async Task<ScheduleResult> Create(
        TeachingTaskRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await ValidateRequestAsync(request, cancellationToken);
        if (validation is not null) return validation;
        var task = new TeachingTask
        {
            TaskNumber = request.TaskNumber.Trim(),
            Name = request.Name.Trim(),
            AcademicTermId = request.AcademicTermId,
            CourseId = request.CourseId,
            Capacity = request.Capacity,
            StartWeek = request.StartWeek,
            EndWeek = request.EndWeek,
            WeeklyHours = request.WeeklyHours,
            SchedulingMode = request.SchedulingMode,
            Notes = ScheduleRules.Normalize(request.Notes)
        };
        SetAssignments(task, request);
        db.TeachingTasks.Add(task);
        return await SaveAsync(task.Id, true, cancellationToken);
    }

    internal async Task<ScheduleResult> Update(
        Guid id,
        TeachingTaskRequest request,
        CancellationToken cancellationToken)
    {
        var task = await access.ScopedTasks()
            .Include(x => x.Course)
            .Include(x => x.Teachers)
            .Include(x => x.Classes)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (task is null) return ScheduleResult.Missing();
        if (!access.CanManage(task.Course!)) return new ScheduleResult(ScheduleStatus.Denied);
        if (task.Status != TeachingTaskStatus.Draft)
            return ScheduleResult.Conflict(SharedResourceText.Get("TeachingTasks.Messages.PublishedOrClosedCannotEdit"));
        var validation = await ValidateRequestAsync(request, cancellationToken);
        if (validation is not null) return validation;

        task.TaskNumber = request.TaskNumber.Trim();
        task.Name = request.Name.Trim();
        task.AcademicTermId = request.AcademicTermId;
        task.CourseId = request.CourseId;
        task.Capacity = request.Capacity;
        task.StartWeek = request.StartWeek;
        task.EndWeek = request.EndWeek;
        task.WeeklyHours = request.WeeklyHours;
        task.SchedulingMode = request.SchedulingMode;
        task.Notes = ScheduleRules.Normalize(request.Notes);
        db.TeachingTaskTeachers.RemoveRange(task.Teachers);
        db.TeachingTaskClasses.RemoveRange(task.Classes);
        task.Teachers = [];
        task.Classes = [];
        SetAssignments(task, request);
        return await SaveAsync(task.Id, false, cancellationToken);
    }

    internal async Task<ScheduleResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var task = await access.ScopedTasks()
            .Include(x => x.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (task is null) return ScheduleResult.Missing();
        if (!access.CanManage(task.Course!)) return new ScheduleResult(ScheduleStatus.Denied);
        if (task.Status is not (TeachingTaskStatus.Draft or TeachingTaskStatus.Closed))
            return ScheduleResult.Conflict(SharedResourceText.Get("TeachingTasks.Messages.OnlyDraftOrArchivedCanDelete"));
        db.TeachingTasks.Remove(task);
        return await SaveAsync(
            id,
            false,
            cancellationToken,
            SharedResourceText.Get("TeachingTasks.Messages.ReferencedCannotDelete"));
    }

    internal async Task<ScheduleResult> Publish(Guid id, CancellationToken cancellationToken)
    {
        var task = await access.ScopedTasks()
            .Include(x => x.Course)
            .Include(x => x.Teachers)
            .Include(x => x.Classes)
            .ThenInclude(x => x.AdministrativeClass)
            .ThenInclude(x => x!.Students)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (task is null) return ScheduleResult.Missing();
        if (!access.CanManage(task.Course!)) return new ScheduleResult(ScheduleStatus.Denied);
        var validation = await ValidatePublishingTasksAsync([task], cancellationToken);
        if (validation is not null) return ScheduleResult.Conflict(validation);

        task.Status = TeachingTaskStatus.Published;
        task.PublishedAt = DateTime.UtcNow;
        return await SaveAsync(id, false, cancellationToken);
    }

    internal async Task<ScheduleResult> Close(Guid id, CancellationToken cancellationToken)
    {
        var task = await access.ScopedTasks()
            .Include(x => x.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (task is null) return ScheduleResult.Missing();
        if (!access.CanManage(task.Course!)) return new ScheduleResult(ScheduleStatus.Denied);
        if (task.Status != TeachingTaskStatus.Published)
            return ScheduleResult.Conflict(SharedResourceText.Get("TeachingTasks.Messages.OnlyPublishedCanArchive"));
        task.Status = TeachingTaskStatus.Closed;
        return await SaveAsync(id, false, cancellationToken);
    }

    internal async Task<ScheduleResult> Unarchive(Guid id, CancellationToken cancellationToken)
    {
        var task = await access.ScopedTasks()
            .Include(x => x.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (task is null) return ScheduleResult.Missing();
        if (!access.CanManage(task.Course!)) return new ScheduleResult(ScheduleStatus.Denied);
        if (task.Status != TeachingTaskStatus.Closed)
            return ScheduleResult.Conflict(SharedResourceText.Get("TeachingTasks.Messages.OnlyArchivedCanRestore"));
        if (await HasArchivedDependenciesAsync([task.Id], cancellationToken))
            return ScheduleResult.Conflict(SharedResourceText.Get("TeachingTasks.Messages.RestoreDependenciesFirst"));
        task.Status = TeachingTaskStatus.Published;
        return await SaveAsync(id, false, cancellationToken);
    }

    internal async Task<ScheduleResult> Batch(
        TeachingTaskBatchRequest request,
        CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToArray();
        if (ids.Length == 0) return ScheduleResult.Invalid(SharedResourceText.Get("Experiments.Task.Required"));
        if (ids.Length > 100) return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.BatchTooLarge"));

        var tasks = await access.ScopedTasks()
            .Include(x => x.Course)
            .Include(x => x.Teachers)
            .Include(x => x.Classes)
            .ThenInclude(x => x.AdministrativeClass)
            .ThenInclude(x => x!.Students)
            .WhereIn(ids, x => x.Id)
            .OrderBy(x => x.TaskNumber)
            .ToListAsync(cancellationToken);
        if (tasks.Count != ids.Length)
            return ScheduleResult.Conflict(SharedResourceText.Get("TeachingTasks.Messages.TasksOutsideScope"));
        if (tasks.Any(x => !access.CanManage(x.Course!))) return new ScheduleResult(ScheduleStatus.Denied);

        switch (request.Operation)
        {
            case TeachingTaskBatchOperation.Publish:
                {
                    var validation = await ValidatePublishingTasksAsync(tasks, cancellationToken);
                    if (validation is not null) return ScheduleResult.Conflict(validation);
                    var publishedAt = DateTime.UtcNow;
                    foreach (var task in tasks)
                    {
                        task.Status = TeachingTaskStatus.Published;
                        task.PublishedAt = publishedAt;
                    }
                    break;
                }
            case TeachingTaskBatchOperation.Delete:
                if (tasks.Any(x =>
                        x.Status is not (TeachingTaskStatus.Draft or TeachingTaskStatus.Closed)))
                    return ScheduleResult.Conflict(
                        SharedResourceText.Get("TeachingTasks.Batch.DeleteInvalidStatus", tasks.First(x => x.Status is not (TeachingTaskStatus.Draft or TeachingTaskStatus.Closed)).Name));
                db.TeachingTasks.RemoveRange(tasks);
                break;
            case TeachingTaskBatchOperation.Archive:
                if (tasks.Any(x => x.Status != TeachingTaskStatus.Published))
                    return ScheduleResult.Conflict(
                        SharedResourceText.Get("TeachingTasks.Batch.ArchiveInvalidStatus", tasks.First(x => x.Status != TeachingTaskStatus.Published).Name));
                foreach (var task in tasks) task.Status = TeachingTaskStatus.Closed;
                break;
            case TeachingTaskBatchOperation.Unarchive:
                if (await HasArchivedDependenciesAsync(ids, cancellationToken))
                    return ScheduleResult.Conflict(SharedResourceText.Get("TeachingTasks.Messages.RestoreDependenciesFirst"));
                if (tasks.Any(x => x.Status != TeachingTaskStatus.Closed))
                    return ScheduleResult.Conflict(
                        SharedResourceText.Get("TeachingTasks.Batch.RestoreInvalidStatus", tasks.First(x => x.Status != TeachingTaskStatus.Closed).Name));
                foreach (var task in tasks) task.Status = TeachingTaskStatus.Published;
                break;
            default:
                return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.UnsupportedBatchAction"));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await cache.RemoveByTagAsync(AppCacheTags.Timetables, cancellationToken);
            return ScheduleResult.Updated(new { AffectedCount = tasks.Count });
        }
        catch (DbUpdateException)
        {
            return ScheduleResult.Conflict(SharedResourceText.Get("TeachingTasks.Messages.BatchBlockedByReferences"));
        }
    }

    private Task<bool> HasArchivedDependenciesAsync(Guid[] ids, CancellationToken ct) =>
        db.TeachingTasks.WhereIn(ids, x => x.Id).AnyAsync(x =>
            x.AcademicTerm!.IsArchived || x.Course!.IsArchived || x.Teachers.Any(t => t.Teacher!.IsArchived), ct);

    private async Task<ScheduleResult> SaveAsync(
        Guid id,
        bool created,
        CancellationToken cancellationToken,
        string? conflictMessage = null)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await cache.RemoveByTagAsync(AppCacheTags.Timetables, cancellationToken);
            return created ? ScheduleResult.Created(id) : ScheduleResult.Updated();
        }
        catch (DbUpdateException)
        {
            return ScheduleResult.Conflict(conflictMessage ?? SharedResourceText.Get("TeachingTasks.Messages.SaveConflict"));
        }
    }
}
