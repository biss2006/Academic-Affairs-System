using System.Diagnostics;
using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

public sealed class AutomaticScheduleJobProcessor(
    AppDbContext db,
    AutomaticScheduleGenerator generator,
    IServiceScopeFactory scopeFactory,
    ILogger<AutomaticScheduleJobProcessor> logger)
{
    public async Task ProcessAsync(Guid jobId, CancellationToken stoppingToken)
    {
        try
        {
            var started = await CommandTransaction.ExecuteAsync<(AutomaticScheduleJob Job, SchedulePlan Plan)?>(db, async () =>
            {
                var pending = await db.AutomaticScheduleJobs
                    .FirstOrDefaultAsync(x => x.Id == jobId, stoppingToken);
                if (pending is null ||
                    pending.Status is AutomaticScheduleJobStatus.Succeeded
                        or AutomaticScheduleJobStatus.Failed)
                {
                    return null;
                }

                await ScheduleJobAccess.RequireManagerAsync(db, pending.RequestedByUserId, stoppingToken);
                var draft = await db.SchedulePlans.FirstOrDefaultAsync(
                    x => x.Id == pending.SchedulePlanId,
                    stoppingToken);
                if (draft is null || draft.Status != SchedulePlanStatus.Draft)
                    throw new ScheduleJobException(NotificationText.Resource("Schedules.Job.DraftUnavailable"));

                pending.Status = AutomaticScheduleJobStatus.Running;
                pending.StartedAt = DateTime.UtcNow;
                pending.CompletedAt = null;
                pending.ErrorMessage = null;
                pending.TotalTasks = await db.TeachingTasks.CountAsync(
                    x =>
                        x.AcademicTermId == draft.AcademicTermId &&
                        x.Status == TeachingTaskStatus.Published &&
                        x.SchedulingMode == TeachingTaskSchedulingMode.Standard,
                    stoppingToken);
                pending.ProcessedTasks = 0;
                pending.CreatedEntries = 0;
                pending.CompletedTasks = 0;
                pending.CurrentGeneration = 0;
                pending.TotalGenerations = 0;
                pending.MessagesJson = null;
                return (Job: pending, Plan: draft);
            }, value => value is not null, null, stoppingToken);
            if (started is null) return;
            var (job, plan) = started.Value;

            var progressClock = Stopwatch.StartNew();
            var lastPersistedTaskCount = 0;

            async Task ReportProgress(
                AutomaticScheduleProgress progress,
                CancellationToken cancellationToken)
            {
                var isFinal = progress.ProcessedTasks >= progress.TotalTasks;
                var hasBatch = progress.ProcessedTasks - lastPersistedTaskCount >= 5;
                if (!isFinal && !hasBatch && progressClock.ElapsedMilliseconds < 500)
                    return;

                await PersistProgressAsync(jobId, progress, cancellationToken);
                lastPersistedTaskCount = progress.ProcessedTasks;
                progressClock.Restart();
            }

            var result = await generator.GenerateAsync(
                plan,
                ReportProgress,
                false,
                stoppingToken);
            // Keep genetic search outside the transaction. Reattach only new entries on each attempt.
            var saved = await CommandTransaction.ExecuteAsync(db, async () =>
            {
                var current = await db.AutomaticScheduleJobs.SingleAsync(x => x.Id == jobId, stoppingToken);
                if (current.Status != AutomaticScheduleJobStatus.Running) return false;
                await ScheduleJobAccess.RequireManagerAsync(db, current.RequestedByUserId, stoppingToken);
                if (current.SchedulePlanId != plan.Id ||
                    !await db.SchedulePlans.AnyAsync(x => x.Id == plan.Id &&
                        x.AcademicTermId == plan.AcademicTermId && x.Status == SchedulePlanStatus.Draft, stoppingToken))
                    throw new ScheduleJobException(NotificationText.Resource("Schedules.Job.DraftUnavailable"));
                foreach (var entry in result.Entries)
                    db.Entry(entry).State = EntityState.Added;
                current.Status = AutomaticScheduleJobStatus.Succeeded;
                current.ActiveSchedulePlanId = null;
                current.TotalTasks = result.TotalTasks;
                current.ProcessedTasks = result.ProcessedTasks;
                current.CreatedEntries = result.CreatedEntries;
                current.CompletedTasks = result.CompletedTasks;
                current.CurrentGeneration = result.TotalGenerations;
                current.TotalGenerations = result.TotalGenerations;
                current.MessagesJson = JsonSerializer.Serialize(result.Diagnostics.Select(ScheduleJobText.Store));
                current.CompletedAt = DateTime.UtcNow;
                return true;
            }, success => success, null, stoppingToken);
            if (!saved) return;

            logger.LogInformation(
                "Automatic schedule job {JobId} completed with {CreatedEntries} entries.",
                job.Id,
                result.CreatedEntries);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation(
                "Automatic schedule job {JobId} was interrupted by application shutdown.",
                jobId);
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Automatic schedule job {JobId} failed.",
                jobId);
            await MarkFailedAsync(jobId, exception);
        }
    }

    private async Task PersistProgressAsync(
        Guid jobId,
        AutomaticScheduleProgress progress,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var progressDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var updatedAt = DateTime.UtcNow;
            await progressDb.AutomaticScheduleJobs
                .Where(x =>
                    x.Id == jobId &&
                    x.Status == AutomaticScheduleJobStatus.Running)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.TotalTasks, progress.TotalTasks)
                        .SetProperty(x => x.ProcessedTasks, progress.ProcessedTasks)
                        .SetProperty(x => x.CreatedEntries, progress.CreatedEntries)
                        .SetProperty(x => x.CompletedTasks, progress.CompletedTasks)
                        .SetProperty(x => x.CurrentGeneration, progress.CurrentGeneration)
                        .SetProperty(x => x.TotalGenerations, progress.TotalGenerations)
                        .SetProperty(x => x.UpdatedAt, updatedAt),
                    cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Could not persist progress for automatic schedule job {JobId}.",
                jobId);
        }
    }

    private async Task MarkFailedAsync(Guid jobId, Exception exception)
    {
        db.ChangeTracker.Clear();
        var message = ScheduleJobText.Failure(exception);
        var now = DateTime.UtcNow;
        await db.AutomaticScheduleJobs
            .Where(x => x.Id == jobId && x.Status != AutomaticScheduleJobStatus.Succeeded &&
                x.Status != AutomaticScheduleJobStatus.Failed)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, AutomaticScheduleJobStatus.Failed)
                .SetProperty(x => x.ActiveSchedulePlanId, (Guid?)null)
                .SetProperty(x => x.ErrorMessage, message)
                .SetProperty(x => x.UpdatedAt, now)
                .SetProperty(x => x.CompletedAt, now), CancellationToken.None);
    }
}
