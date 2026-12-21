using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

public sealed class SchedulePublishJobProcessor(
    AppDbContext db,
    SchedulePlanPublisher publisher,
    IAppCache cache,
    ILogger<SchedulePublishJobProcessor> logger)
{
    public async Task ProcessAsync(Guid jobId, CancellationToken stoppingToken)
    {
        var validatedSteps = 0;
        try
        {
            var started = await CommandTransaction.ExecuteAsync<SchedulePublishJob?>(db, async () =>
            {
                var pending = await db.SchedulePublishJobs
                    .FirstOrDefaultAsync(x => x.Id == jobId, stoppingToken);
                if (pending is null ||
                    pending.Status is SchedulePublishJobStatus.Succeeded
                        or SchedulePublishJobStatus.Failed)
                {
                    return null;
                }

                await ScheduleJobAccess.RequireManagerAsync(db, pending.RequestedByUserId, stoppingToken);
                pending.Status = SchedulePublishJobStatus.Running;
                pending.StartedAt = DateTime.UtcNow;
                pending.CompletedAt = null;
                pending.CompletedSteps = 0;
                pending.CurrentStep = "Schedules.Job.ReadPlan";
                pending.ErrorMessage = null;
                return pending;
            }, value => value is not null, null, stoppingToken);
            if (started is null) return;
            var job = started;

            async Task ReportProgress(int steps, string stage, CancellationToken token)
            {
                validatedSteps = steps;
                await db.SchedulePublishJobs
                    .Where(x => x.Id == jobId && x.Status == SchedulePublishJobStatus.Running)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.CompletedSteps, steps)
                        .SetProperty(x => x.CurrentStep, stage)
                        .SetProperty(x => x.UpdatedAt, DateTime.UtcNow), token);
            }

            // Publish progress outside the transaction. Validate the write snapshot again on every retry.
            var publishedPlanId = job.SchedulePlanId;
            await publisher.ValidateAsync(publishedPlanId, ReportProgress, stoppingToken);
            var committed = await CommandTransaction.ExecuteAsync(db, async () =>
            {
                var publishJob = await db.SchedulePublishJobs.SingleAsync(x => x.Id == jobId, stoppingToken);
                if (publishJob.Status != SchedulePublishJobStatus.Running) return false;
                await ScheduleJobAccess.RequireManagerAsync(db, publishJob.RequestedByUserId, stoppingToken);
                if (publishJob.SchedulePlanId != publishedPlanId)
                    throw new ScheduleJobException(NotificationText.Resource("Schedules.Job.Changed"));
                var publishPlan = await publisher.ValidateAsync(publishedPlanId, null, stoppingToken);
                if (publishPlan.AcademicTermId != publishJob.AcademicTermId)
                    throw new ScheduleJobException(NotificationText.Resource("Schedules.Job.Changed"));

                var previous = await db.SchedulePlans
                    .Where(x =>
                        x.Id != publishPlan.Id &&
                        x.AcademicTermId == publishPlan.AcademicTermId &&
                        x.Status == SchedulePlanStatus.Published)
                    .ToListAsync(stoppingToken);
                foreach (var oldPlan in previous)
                    oldPlan.Status = SchedulePlanStatus.Archived;
                await new PublishedTimetableProjectionService(db)
                    .RebuildAsync(publishPlan, stoppingToken);
                publishPlan.Status = SchedulePlanStatus.Published;
                publishPlan.PublishedAt = DateTime.UtcNow;
                publishJob.Status = SchedulePublishJobStatus.Succeeded;
                publishJob.ActiveAcademicTermId = null;
                publishJob.CompletedSteps = publishJob.TotalSteps;
                publishJob.CurrentStep = "Schedules.Job.Published";
                publishJob.CompletedAt = DateTime.UtcNow;
                return true;
            }, success => success, null, stoppingToken);
            if (!committed) return;

            try
            {
                await cache.RemoveByTagAsync(AppCacheTags.Timetables, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Timetable cache invalidation failed after publishing job {JobId}.", jobId);
            }
            logger.LogInformation(
                "Schedule publish job {JobId} published plan {SchedulePlanId}.",
                jobId,
                publishedPlanId);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation(
                "Schedule publish job {JobId} was interrupted by application shutdown.",
                jobId);
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Schedule publish job {JobId} failed.", jobId);
            await MarkFailedAsync(jobId, validatedSteps, exception);
        }
    }

    private async Task MarkFailedAsync(Guid jobId, int validatedSteps, Exception exception)
    {
        db.ChangeTracker.Clear();
        var message = ScheduleJobText.Failure(exception);
        var now = DateTime.UtcNow;
        await db.SchedulePublishJobs
            .Where(x => x.Id == jobId && x.Status != SchedulePublishJobStatus.Succeeded &&
                x.Status != SchedulePublishJobStatus.Failed)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, SchedulePublishJobStatus.Failed)
                .SetProperty(x => x.ActiveAcademicTermId, (Guid?)null)
                .SetProperty(x => x.CompletedSteps, validatedSteps)
                .SetProperty(x => x.CurrentStep, "Schedules.Job.Failed")
                .SetProperty(x => x.ErrorMessage, message)
                .SetProperty(x => x.UpdatedAt, now)
                .SetProperty(x => x.CompletedAt, now), CancellationToken.None);
    }
}
