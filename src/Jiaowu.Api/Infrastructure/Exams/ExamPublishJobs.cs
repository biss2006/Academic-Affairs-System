using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Examinations.Application.Commands;
using Jiaowu.Api.Modules.Experiments.Application.Commands;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Exams;

public sealed class ExamPublishJobProcessor(
    AppDbContext db,
    IAppCache cache,
    ILogger<ExamPublishJobProcessor> logger)
{
    public async Task ProcessAsync(Guid jobId, CancellationToken stoppingToken)
    {
        var experiment = await db.ExamPublishJobs.AnyAsync(x => x.Id == jobId &&
            x.Kind == ExamPublishJobKind.ExperimentProjects, stoppingToken);
        if (!experiment)
        {
            var published = await new PublishExamJob(db).ExecuteAsync(jobId, stoppingToken);
            if (published is not null)
            {
                logger.LogInformation("Published {ExamKind} plan {PlanId} in job {JobId}.",
                    published.Kind, published.PlanId, published.JobId);
                // The plan is committed. A cancelled delivery must not skip cache invalidation.
                await ExamJobCache.InvalidateAsync(cache, logger, published.JobId, CancellationToken.None);
            }
            return;
        }

        try
        {
            await db.ExamPublishJobs.Where(x => x.Id == jobId && x.Status == ExamPublishJobStatus.Queued)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(x => x.Status, ExamPublishJobStatus.Running)
                    .SetProperty(x => x.StartedAt, DateTime.UtcNow)
                    .SetProperty(x => x.CurrentStep, "Experiments.Job.Running"), stoppingToken);
            if (await new PublishProjectsJob(db).ExecuteAsync(jobId, stoppingToken))
                await ExamJobCache.InvalidateAsync(cache, logger, jobId, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Experiment publish job {JobId} failed.", jobId);
            // A retry may have committed before the original attempt observed an error.
            await db.ExamPublishJobs.Where(x => x.Id == jobId &&
                    x.Status != ExamPublishJobStatus.Succeeded && x.Status != ExamPublishJobStatus.Failed)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(x => x.Status, ExamPublishJobStatus.Failed)
                    .SetProperty(x => x.ActivePlanId, (Guid?)null)
                    .SetProperty(x => x.CurrentStep, "Experiments.Job.Failed")
                    .SetProperty(x => x.ErrorMessage, "Experiments.Job.Error")
                    .SetProperty(x => x.CompletedAt, DateTime.UtcNow), CancellationToken.None);
        }
    }
}

internal static class ExamJobCache
{
    public static async Task InvalidateAsync(IAppCache cache, ILogger logger, Guid jobId, CancellationToken token)
    {
        try
        {
            await cache.RemoveByTagAsync(AppCacheTags.Timetables, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Timetable cache invalidation failed after job {JobId} committed.", jobId);
        }
    }
}
