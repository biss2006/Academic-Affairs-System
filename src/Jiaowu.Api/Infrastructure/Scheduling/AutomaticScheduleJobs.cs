using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Scheduling;

public sealed class AutomaticScheduleJobQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

    public void Enqueue(Guid jobId)
    {
        if (!_channel.Writer.TryWrite(jobId))
            throw new InvalidOperationException("自动排课任务队列当前不可用。");
    }

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

public sealed class AutomaticScheduleJobWorker(
    IServiceScopeFactory scopeFactory,
    AutomaticScheduleJobQueue queue,
    ILogger<AutomaticScheduleJobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverInterruptedJobsAsync(stoppingToken);

        try
        {
            await foreach (var jobId in queue.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var processor = scope.ServiceProvider
                        .GetRequiredService<AutomaticScheduleJobProcessor>();
                    await processor.ProcessAsync(jobId, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    logger.LogError(
                        exception,
                        "Unexpected failure while dispatching automatic schedule job {JobId}.",
                        jobId);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Automatic schedule job worker is stopping.");
        }
    }

    private async Task RecoverInterruptedJobsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var jobs = await db.AutomaticScheduleJobs
            .Where(x =>
                x.Status == AutomaticScheduleJobStatus.Queued ||
                x.Status == AutomaticScheduleJobStatus.Running)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        foreach (var job in jobs)
        {
            job.Status = AutomaticScheduleJobStatus.Queued;
            job.ActiveSchedulePlanId = job.SchedulePlanId;
            job.StartedAt = null;
            job.CompletedAt = null;
            job.ErrorMessage = null;
        }

        if (jobs.Count > 0)
            await db.SaveChangesAsync(cancellationToken);
        foreach (var job in jobs)
            queue.Enqueue(job.Id);

        if (jobs.Count > 0)
        {
            logger.LogInformation(
                "Recovered {JobCount} queued or interrupted automatic schedule jobs.",
                jobs.Count);
        }
    }
}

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
            var job = await db.AutomaticScheduleJobs
                .FirstOrDefaultAsync(x => x.Id == jobId, stoppingToken);
            if (job is null ||
                job.Status is AutomaticScheduleJobStatus.Succeeded
                    or AutomaticScheduleJobStatus.Failed)
            {
                return;
            }

            var plan = await db.SchedulePlans.FirstOrDefaultAsync(
                x => x.Id == job.SchedulePlanId,
                stoppingToken);
            if (plan is null || plan.Status != SchedulePlanStatus.Draft)
                throw new InvalidOperationException("排课草稿不存在或已不允许修改。");

            job.Status = AutomaticScheduleJobStatus.Running;
            job.StartedAt = DateTime.UtcNow;
            job.CompletedAt = null;
            job.ErrorMessage = null;
            job.TotalTasks = await db.TeachingTasks.CountAsync(
                x =>
                    x.AcademicTermId == plan.AcademicTermId &&
                    x.Status == TeachingTaskStatus.Published,
                stoppingToken);
            job.ProcessedTasks = 0;
            job.CreatedEntries = 0;
            job.CompletedTasks = 0;
            job.MessagesJson = null;
            await db.SaveChangesAsync(stoppingToken);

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
            job.Status = AutomaticScheduleJobStatus.Succeeded;
            job.ActiveSchedulePlanId = null;
            job.TotalTasks = result.TotalTasks;
            job.ProcessedTasks = result.ProcessedTasks;
            job.CreatedEntries = result.CreatedEntries;
            job.CompletedTasks = result.CompletedTasks;
            job.MessagesJson = JsonSerializer.Serialize(result.Messages);
            job.CompletedAt = DateTime.UtcNow;
            await using var transaction =
                await db.Database.BeginTransactionAsync(stoppingToken);
            await db.SaveChangesAsync(stoppingToken);
            await transaction.CommitAsync(stoppingToken);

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
        var job = await db.AutomaticScheduleJobs.FirstOrDefaultAsync(
            x => x.Id == jobId,
            CancellationToken.None);
        if (job is null)
            return;

        var message = exception.GetBaseException().Message;
        job.Status = AutomaticScheduleJobStatus.Failed;
        job.ActiveSchedulePlanId = null;
        job.ErrorMessage = message.Length <= 2000 ? message : message[..2000];
        job.CompletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(CancellationToken.None);
    }
}
