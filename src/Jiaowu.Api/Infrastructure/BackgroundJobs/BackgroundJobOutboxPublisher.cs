using System.Diagnostics;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.BackgroundJobs;

public sealed class BackgroundJobOutboxPublisher(
    IServiceScopeFactory scopeFactory,
    IBackgroundJobTransport transport,
    BackgroundJobOptions options,
    BackgroundJobTelemetry telemetry,
    ILogger<BackgroundJobOutboxPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await PrepareForStartupAsync(stoppingToken);
        var nextMaintenanceAt = DateTime.MinValue;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (DateTime.UtcNow >= nextMaintenanceAt)
                {
                    await RecoverExpiredProcessingAsync(stoppingToken);
                    await CleanupCompletedAsync(stoppingToken);
                    nextMaintenanceAt = DateTime.UtcNow.AddSeconds(
                        options.MaintenanceIntervalSeconds);
                }

                var claimed = await ClaimNextAsync(stoppingToken);
                if (claimed is null)
                {
                    await Task.Delay(options.PollIntervalMilliseconds, stoppingToken);
                    continue;
                }

                await PublishClaimedAsync(claimed.Value.Message, claimed.Value.Token,
                    claimed.Value.Attempt, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Background job outbox publishing failed.");
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }
    }

    internal async Task PrepareForStartupAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (!transport.IsDurable)
        {
            await db.BackgroundJobOutboxMessages
                .Where(x => x.State == BackgroundJobOutboxState.Published)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.State, BackgroundJobOutboxState.Pending)
                        .SetProperty(x => x.ProcessingToken, (Guid?)null)
                        .SetProperty(x => x.LeaseExpiresAt, (DateTime?)null),
                    cancellationToken);
        }

        await AddMissingOutboxMessagesAsync(db, cancellationToken);
    }

    private async Task AddMissingOutboxMessagesAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var automaticJobs = await db.AutomaticScheduleJobs.AsNoTracking()
            .Where(x =>
                (x.Status == AutomaticScheduleJobStatus.Queued ||
                 x.Status == AutomaticScheduleJobStatus.Running) &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.AutomaticSchedule &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var publishJobs = await db.SchedulePublishJobs.AsNoTracking()
            .Where(x =>
                (x.Status == SchedulePublishJobStatus.Queued ||
                 x.Status == SchedulePublishJobStatus.Running) &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.SchedulePublish &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var makeupJobs = await db.MakeupExamAutoJobs.AsNoTracking()
            .Where(x =>
                (x.Status == MakeupExamAutoJobStatus.Queued ||
                 x.Status == MakeupExamAutoJobStatus.Running) &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.MakeupExamAuto &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var arrangementJobs = await db.ExamArrangementJobs.AsNoTracking()
            .Where(x =>
                (x.Status == ExamArrangementJobStatus.Queued ||
                 x.Status == ExamArrangementJobStatus.Running) &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.ExamArrangement &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var exportJobs = await db.ExamSignInExportJobs.AsNoTracking()
            .Where(x =>
                (x.Status == ExamSignInExportJobStatus.Queued ||
                 x.Status == ExamSignInExportJobStatus.Running) &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.ExamSignInExport &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var publishJobs2 = await db.ExamPublishJobs.AsNoTracking()
            .Where(x =>
                (x.Status == ExamPublishJobStatus.Queued ||
                 x.Status == ExamPublishJobStatus.Running) &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.ExamPublish &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var gradeStatisticsJobs = await db.CourseGradeStatisticsRefreshJobs.AsNoTracking()
            .Where(x =>
                (x.Status == CourseGradeStatisticsRefreshJobStatus.Queued ||
                 x.Status == CourseGradeStatisticsRefreshJobStatus.Running) &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.CourseGradeStatisticsRefresh &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var dormitoryAllocationJobs = await db.DormitoryAllocationBatches.AsNoTracking()
            .Where(x =>
                (x.Status == DormitoryAllocationBatchStatus.Queued ||
                 x.Status == DormitoryAllocationBatchStatus.Running) &&
                x.Mode == DormitoryAllocationMode.Automatic &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.DormitoryAutomaticAllocation &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var dormitoryHygieneCalculationJobs = await db.DormitoryHygieneCalculations.AsNoTracking()
            .Where(x =>
                (x.Status == DormitoryHygieneCalculationStatus.Queued ||
                 x.Status == DormitoryHygieneCalculationStatus.Running) &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.DormitoryHygieneCalculation &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var comprehensiveAssessmentJobs = await db.ComprehensiveAssessmentBatches.AsNoTracking()
            .Where(x =>
                ((x.PendingCalculationMode == ComprehensiveAssessmentCalculationMode.Final &&
                  (x.CalculationStatus == ComprehensiveAssessmentCalculationStatus.Queued ||
                   x.CalculationStatus == ComprehensiveAssessmentCalculationStatus.Running)) ||
                 (x.PendingCalculationMode == ComprehensiveAssessmentCalculationMode.Live &&
                  (x.LiveCalculationStatus == ComprehensiveAssessmentCalculationStatus.Queued ||
                   x.LiveCalculationStatus == ComprehensiveAssessmentCalculationStatus.Running))) &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.ComprehensiveAssessmentCalculation &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        var auditJobs = await db.GraduationAuditBatches.AsNoTracking()
            .Where(x => x.Status == GraduationAuditBatchStatus.Draft &&
                (x.CalculationStatus == AuditCalculationStatus.Queued ||
                 x.CalculationStatus == AuditCalculationStatus.Running) &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.GraduationAuditCalculation &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var awardJobs = await db.DegreeAwardBatches.AsNoTracking()
            .Where(x => x.Status == DegreeAwardBatchStatus.Draft &&
                (x.CalculationStatus == AuditCalculationStatus.Queued ||
                 x.CalculationStatus == AuditCalculationStatus.Running) &&
                !db.BackgroundJobOutboxMessages.Any(message =>
                    message.JobKind == BackgroundJobKind.DegreeAwardCalculation &&
                    message.JobId == x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        var missingKeys = automaticJobs
            .Select(id => (BackgroundJobKind.AutomaticSchedule, id))
            .Concat(auditJobs.Select(id =>
                (BackgroundJobKind.GraduationAuditCalculation, id)))
            .Concat(awardJobs.Select(id =>
                (BackgroundJobKind.DegreeAwardCalculation, id)))
            .Concat(publishJobs.Select(id =>
                (BackgroundJobKind.SchedulePublish, id)))
            .Concat(makeupJobs.Select(id =>
                (BackgroundJobKind.MakeupExamAuto, id)))
            .Concat(arrangementJobs.Select(id =>
                (BackgroundJobKind.ExamArrangement, id)))
            .Concat(exportJobs.Select(id =>
                (BackgroundJobKind.ExamSignInExport, id)))
            .Concat(publishJobs2.Select(id =>
                (BackgroundJobKind.ExamPublish, id)))
            .Concat(gradeStatisticsJobs.Select(id =>
                (BackgroundJobKind.CourseGradeStatisticsRefresh, id)))
            .Concat(dormitoryAllocationJobs.Select(id =>
                (BackgroundJobKind.DormitoryAutomaticAllocation, id)))
            .Concat(dormitoryHygieneCalculationJobs.Select(id =>
                (BackgroundJobKind.DormitoryHygieneCalculation, id)))
            .Concat(comprehensiveAssessmentJobs.Select(id =>
                (BackgroundJobKind.ComprehensiveAssessmentCalculation, id)))
            .ToList();
        foreach (var (kind, jobId) in missingKeys)
        {
            db.BackgroundJobOutboxMessages.Add(
                BackgroundJobOutboxMessage.Create(kind, jobId));
        }

        if (!db.ChangeTracker.HasChanges())
            return;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            foreach (var (kind, jobId) in missingKeys)
            {
                var recovered = await db.BackgroundJobOutboxMessages
                    .AsNoTracking()
                    .AnyAsync(
                        message => message.JobKind == kind &&
                                   message.JobId == jobId,
                        cancellationToken);
                if (!recovered)
                    throw;
            }

            logger.LogInformation(
                "Another application instance recovered {Count} missing outbox messages first.",
                missingKeys.Count);
        }
    }

    private async Task CleanupCompletedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cutoff = DateTime.UtcNow.AddDays(-options.CompletedRetentionDays);
        var completedIds = await db.BackgroundJobOutboxMessages.AsNoTracking()
            .Where(x =>
                x.State == BackgroundJobOutboxState.Completed &&
                x.CompletedAt != null &&
                x.CompletedAt < cutoff)
            .OrderBy(x => x.CompletedAt).ThenBy(x => x.Id)
            .Select(x => x.Id)
            .Take(options.CleanupBatchSize)
            .ToListAsync(cancellationToken);
        if (completedIds.Count == 0)
            return;

        // A new calculation can reuse the same outbox row after selection.
        var deleted = await db.BackgroundJobOutboxMessages
            .Where(x => completedIds.Contains(x.Id) &&
                x.State == BackgroundJobOutboxState.Completed && x.CompletedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
        telemetry.RecordCleaned(deleted);
        logger.LogInformation(
            "Removed {Count} completed background job outbox messages older than {Cutoff}.",
            deleted,
            cutoff);
    }

    internal async Task RecoverExpiredProcessingAsync(
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        // An expired lease does not prove delivery, even on a durable transport.
        await db.BackgroundJobOutboxMessages
            .Where(x =>
                (x.State == BackgroundJobOutboxState.Publishing ||
                 x.State == BackgroundJobOutboxState.Processing) &&
                x.LeaseExpiresAt != null &&
                x.LeaseExpiresAt < now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.State, BackgroundJobOutboxState.Pending)
                    .SetProperty(x => x.ProcessingToken, (Guid?)null)
                    .SetProperty(x => x.LeaseExpiresAt, (DateTime?)null),
                cancellationToken);
    }

    internal async Task<(BackgroundJobEnvelope Message, Guid Token, int Attempt)?> ClaimNextAsync(
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        // Pending rows use the lease deadline as the earliest time for another delivery.
        var eligible = db.BackgroundJobOutboxMessages.Where(x =>
            x.State == BackgroundJobOutboxState.Pending &&
            (x.LeaseExpiresAt == null || x.LeaseExpiresAt <= now));
        var candidate = await eligible.AsNoTracking()
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.JobKind, x.JobId, x.PublishAttempts })
            .FirstOrDefaultAsync(cancellationToken);
        if (candidate is null)
            return null;

        var token = Guid.NewGuid();
        var leaseExpiresAt = DateTime.UtcNow.AddSeconds(options.LeaseSeconds);
        var claimed = await eligible
            .Where(x => x.Id == candidate.Id && x.PublishAttempts == candidate.PublishAttempts)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.State, BackgroundJobOutboxState.Publishing)
                    .SetProperty(x => x.ProcessingToken, token)
                    .SetProperty(x => x.LeaseExpiresAt, leaseExpiresAt)
                    .SetProperty(x => x.PublishAttempts, x => x.PublishAttempts + 1)
                    .SetProperty(x => x.LastError, (string?)null),
                cancellationToken);
        if (claimed == 0)
            return null;

        var message = new BackgroundJobEnvelope(candidate.Id, candidate.JobKind, candidate.JobId);
        return (message, token, candidate.PublishAttempts + 1);
    }

    internal static TimeSpan PublishRetryDelay(int attempt) =>
        TimeSpan.FromSeconds(Math.Min(60, 5 << Math.Clamp(attempt - 1, 0, 4)));

    internal async Task PublishClaimedAsync(
        BackgroundJobEnvelope message,
        Guid token,
        int attempt,
        CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        using var activity = telemetry.StartPublish(message, transport.IsDurable);
        try
        {
            if (activity is { IdFormat: ActivityIdFormat.W3C })
                message = message with { TraceParent = activity.Id };
            await transport.PublishAsync(message, cancellationToken);

            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.BackgroundJobOutboxMessages
                .Where(x =>
                    x.Id == message.OutboxMessageId &&
                    x.State == BackgroundJobOutboxState.Publishing &&
                    x.ProcessingToken == token)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.State, BackgroundJobOutboxState.Published)
                        .SetProperty(x => x.PublishedAt, DateTime.UtcNow)
                        .SetProperty(x => x.ProcessingToken, (Guid?)null)
                        .SetProperty(x => x.LeaseExpiresAt, (DateTime?)null),
                    cancellationToken);
            BackgroundJobTelemetry.Finish(activity, "published");
            telemetry.RecordPublish(
                message.JobKind,
                transport.IsDurable,
                "published",
                Stopwatch.GetElapsedTime(startedAt));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            BackgroundJobTelemetry.Finish(activity, "cancelled");
            throw;
        }
        catch (Exception exception)
        {
            BackgroundJobTelemetry.Finish(activity, "failed", error: true);
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var retryAt = DateTime.UtcNow + PublishRetryDelay(attempt);
            var messageText = exception.GetBaseException().Message;
            if (messageText.Length > 2000)
                messageText = messageText[..2000];
            await db.BackgroundJobOutboxMessages
                .Where(x =>
                    x.Id == message.OutboxMessageId &&
                    x.State == BackgroundJobOutboxState.Publishing &&
                    x.ProcessingToken == token)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.State, BackgroundJobOutboxState.Pending)
                        .SetProperty(x => x.ProcessingToken, (Guid?)null)
                        .SetProperty(x => x.LeaseExpiresAt, retryAt)
                        .SetProperty(x => x.LastError, messageText),
                    cancellationToken);
            telemetry.RecordPublish(
                message.JobKind,
                transport.IsDurable,
                "failed",
                Stopwatch.GetElapsedTime(startedAt));
            throw;
        }
    }
}
