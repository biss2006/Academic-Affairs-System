using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.BackgroundJobs;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Assessments;

public sealed class ComprehensiveAssessmentLiveRefreshWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<ComprehensiveAssessmentLiveRefreshWorker> logger) : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), timeProvider);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await EnqueueStalePlansAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Comprehensive assessment live refresh scan failed.");
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken)) break;
        }
    }

    private async Task EnqueueStalePlansAsync(CancellationToken token)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var staleBefore = timeProvider.GetUtcNow().UtcDateTime - RefreshInterval;
        var batches = await db.ComprehensiveAssessmentBatches
            .Where(x => x.PlanPublishedAt.HasValue && x.LiveEstimationEnabled &&
                        (x.Status == ComprehensiveAssessmentBatchStatus.Collecting ||
                         x.Status == ComprehensiveAssessmentBatchStatus.Reviewing) &&
                        x.CalculationStatus != ComprehensiveAssessmentCalculationStatus.Queued &&
                        x.CalculationStatus != ComprehensiveAssessmentCalculationStatus.Running &&
                        x.LiveCalculationStatus != ComprehensiveAssessmentCalculationStatus.Queued &&
                        x.LiveCalculationStatus != ComprehensiveAssessmentCalculationStatus.Running &&
                        x.LiveCalculationStatus != ComprehensiveAssessmentCalculationStatus.Failed &&
                        (!x.LiveCalculatedAt.HasValue || x.LiveCalculatedAt < staleBefore) &&
                        x.DimensionLocks.Any(d => d.Status != ComprehensiveAssessmentDimensionLockStatus.Locked))
            .OrderBy(x => x.LiveCalculatedAt)
            .Take(10)
            .ToListAsync(token);
        if (batches.Count == 0) return;

        var batchIds = batches.Select(x => x.Id).ToArray();
        var outboxByBatch = await db.BackgroundJobOutboxMessages
            .Where(x => x.JobKind == BackgroundJobKind.ComprehensiveAssessmentCalculation &&
                        batchIds.Contains(x.JobId))
            .ToDictionaryAsync(x => x.JobId, token);
        foreach (var batch in batches)
        {
            batch.PendingCalculationMode = ComprehensiveAssessmentCalculationMode.Live;
            batch.LiveCalculationStatus = ComprehensiveAssessmentCalculationStatus.Queued;
            batch.LiveCalculationError = null;
            if (!outboxByBatch.TryGetValue(batch.Id, out var outbox))
            {
                db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
                    BackgroundJobKind.ComprehensiveAssessmentCalculation, batch.Id));
                continue;
            }
            outbox.State = BackgroundJobOutboxState.Pending;
            outbox.CompletedAt = null;
            outbox.ProcessingToken = null;
            outbox.LeaseExpiresAt = null;
            outbox.LastError = null;
            outbox.ProcessingAttempts = 0;
        }
        await db.SaveChangesAsync(token);
        logger.LogInformation("Queued {Count} comprehensive assessment live refresh jobs.", batches.Count);
    }
}
