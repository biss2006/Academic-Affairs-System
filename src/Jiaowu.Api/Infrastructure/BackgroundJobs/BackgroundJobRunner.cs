using Jiaowu.Api.Modules.Graduation.Application;
using Jiaowu.Api.Modules.Graduation.Application.Commands;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Modules.Examinations.Application;
using System.Text.Json;
using System.Diagnostics;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Exams;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Application.Commands;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Dormitories;
using Jiaowu.Api.Infrastructure.Assessments;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.BackgroundJobs;

public sealed record BackgroundJobRunResult(
    BackgroundJobRunOutcome Outcome,
    TimeSpan RetryAfter)
{
    public static BackgroundJobRunResult Completed { get; } =
        new(BackgroundJobRunOutcome.Completed, TimeSpan.Zero);

    public static BackgroundJobRunResult Retry(TimeSpan retryAfter) =>
        new(BackgroundJobRunOutcome.Retry, retryAfter);
}

public enum BackgroundJobRunOutcome
{
    Completed,
    Retry
}

public sealed class BackgroundJobRunner(
    IServiceScopeFactory scopeFactory,
    IBackgroundJobTransport transport,
    BackgroundJobOptions options,
    BackgroundJobTelemetry telemetry,
    ILogger<BackgroundJobRunner> logger)
{
    private static readonly TimeSpan ProcessingRetryDelay = TimeSpan.FromSeconds(2);

    public async Task<BackgroundJobRunResult> RunAsync(
        BackgroundJobEnvelope message,
        CancellationToken cancellationToken)
    {
        using var activity = telemetry.StartProcessing(message, transport.IsDurable);
        try
        {
            return await ProcessMessageAsync(message, activity, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            BackgroundJobTelemetry.Finish(activity, "cancelled");
            throw;
        }
        catch
        {
            BackgroundJobTelemetry.Finish(activity, "failed", error: true);
            throw;
        }
    }

    private async Task<BackgroundJobRunResult> ProcessMessageAsync(
        BackgroundJobEnvelope message, Activity? activity, CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        var token = Guid.NewGuid();
        var claim = await TryClaimAsync(message, token, cancellationToken);
        if (!claim.Claimed)
        {
            BackgroundJobTelemetry.Finish(activity, claim.Completed ? "ignored" : "busy");
            return claim.Completed
                ? BackgroundJobRunResult.Completed
                : BackgroundJobRunResult.Retry(claim.RetryAfter);
        }

        if (claim.AttemptsExceeded)
        {
            await MarkJobRetryLimitExceededAsync(message, cancellationToken);
            await MarkCompletedAsync(message.OutboxMessageId, token,
                cancellationToken, clearError: false);
            BackgroundJobTelemetry.Finish(activity, "retry-limit", error: true);
            telemetry.RecordProcessing(
                message.JobKind,
                "retry-limit",
                Stopwatch.GetElapsedTime(startedAt));
            return BackgroundJobRunResult.Completed;
        }

        using var heartbeatCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var heartbeat = RunHeartbeatAsync(
            message.OutboxMessageId,
            token,
            heartbeatCancellation.Token);

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            switch (message.JobKind)
            {
                case BackgroundJobKind.AutomaticSchedule:
                    await scope.ServiceProvider
                        .GetRequiredService<AutomaticScheduleJobProcessor>()
                        .ProcessAsync(message.JobId, cancellationToken);
                    break;
                case BackgroundJobKind.SchedulePublish:
                    await scope.ServiceProvider
                        .GetRequiredService<SchedulePublishJobProcessor>()
                        .ProcessAsync(message.JobId, cancellationToken);
                    break;
                case BackgroundJobKind.MakeupExamAuto:
                    await scope.ServiceProvider
                        .GetRequiredService<MakeupExamAutoJobProcessor>()
                        .ProcessAsync(message.JobId, cancellationToken);
                    break;
                case BackgroundJobKind.ExamArrangement:
                    await scope.ServiceProvider
                        .GetRequiredService<ExamArrangementJobProcessor>()
                        .ProcessAsync(message.JobId, cancellationToken);
                    break;
                case BackgroundJobKind.ExamSignInExport:
                    await scope.ServiceProvider
                        .GetRequiredService<ExamSignInExportJobProcessor>()
                        .ProcessAsync(message.JobId, cancellationToken);
                    break;
                case BackgroundJobKind.ExamPublish:
                    await scope.ServiceProvider
                        .GetRequiredService<ExamPublishJobProcessor>()
                        .ProcessAsync(message.JobId, cancellationToken);
                    break;
                case BackgroundJobKind.CourseGradeStatisticsRefresh:
                    await scope.ServiceProvider
                        .GetRequiredService<CourseGradeStatisticsRefreshJobProcessor>()
                        .ProcessAsync(message.JobId, cancellationToken);
                    break;
                case BackgroundJobKind.GraduationAuditCalculation:
                    await new GraduationAuditCalculation(scope.ServiceProvider.GetRequiredService<AppDbContext>())
                        .ProcessAsync(message.JobId, cancellationToken);
                    break;
                case BackgroundJobKind.DegreeAwardCalculation:
                    await new DegreeAwardCalculation(scope.ServiceProvider.GetRequiredService<AppDbContext>())
                        .ProcessAsync(message.JobId, cancellationToken);
                    break;
                case BackgroundJobKind.DormitoryAutomaticAllocation:
                    await ProcessDormitoryAutomaticAllocationAsync(
                        scope.ServiceProvider, message.JobId, cancellationToken);
                    break;
                case BackgroundJobKind.DormitoryHygieneCalculation:
                    await scope.ServiceProvider
                        .GetRequiredService<DormitoryHygieneCalculationProcessor>()
                        .ProcessAsync(message.JobId, cancellationToken);
                    break;
                case BackgroundJobKind.ComprehensiveAssessmentCalculation:
                    await scope.ServiceProvider
                        .GetRequiredService<ComprehensiveAssessmentCalculationProcessor>()
                        .ProcessAsync(message.JobId, cancellationToken);
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Unsupported background job kind '{message.JobKind}'.");
            }

            await MarkCompletedAsync(message.OutboxMessageId, token,
                cancellationToken);
            BackgroundJobTelemetry.Finish(activity, "completed");
            telemetry.RecordProcessing(
                message.JobKind,
                "completed",
                Stopwatch.GetElapsedTime(startedAt));
            return BackgroundJobRunResult.Completed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Background job {JobKind}/{JobId} will be retried.",
                message.JobKind,
                message.JobId);
            await ReleaseForRetryAsync(
                message.OutboxMessageId,
                token,
                exception,
                CancellationToken.None);
            BackgroundJobTelemetry.Finish(activity, "retry", error: true);
            telemetry.RecordProcessing(
                message.JobKind,
                "retry",
                Stopwatch.GetElapsedTime(startedAt));
            return BackgroundJobRunResult.Retry(ProcessingRetryDelay);
        }
        finally
        {
            await heartbeatCancellation.CancelAsync();
            try
            {
                await heartbeat;
            }
            catch (OperationCanceledException)
            {
                // Expected when processing completes or the application stops.
            }
        }
    }

    private static async Task ProcessDormitoryAutomaticAllocationAsync(
        IServiceProvider services, Guid batchId, CancellationToken token)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var batch = await db.DormitoryAllocationBatches.FirstOrDefaultAsync(x => x.Id == batchId, token);
        if (batch is null || batch.Status is DormitoryAllocationBatchStatus.PreviewReady or DormitoryAllocationBatchStatus.Committed)
            return;
        batch.Status = DormitoryAllocationBatchStatus.Running;
        batch.ErrorMessage = null;
        await db.SaveChangesAsync(token);
        var payload = JsonSerializer.Deserialize<DormitoryAllocationJobPayload>(batch.RequestPayload ?? "")
            ?? throw new InvalidDataException("宿舍自动分配任务参数无效。");
        var controller = new DormitoryServicesController(
            db, services.GetRequiredService<ICurrentUserDataScope>());
        var result = await controller.BuildAutomaticAssignments(payload.StudentIds, payload.BuildingIds, token);
        batch.CompletedAt = DateTime.UtcNow;
        if (result.Error is not null)
        {
            batch.Status = DormitoryAllocationBatchStatus.Failed;
            batch.ErrorMessage = result.Error;
        }
        else
        {
            batch.Status = DormitoryAllocationBatchStatus.PreviewReady;
            batch.ResultPayload = JsonSerializer.Serialize(result);
        }
        await db.SaveChangesAsync(token);
    }

    private async Task<(
        bool Claimed,
        bool Completed,
        bool AttemptsExceeded,
        TimeSpan RetryAfter)>
        TryClaimAsync(
            BackgroundJobEnvelope message,
            Guid token,
            CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        var leaseExpiresAt = now.AddSeconds(options.LeaseSeconds);
        var claimed = await db.BackgroundJobOutboxMessages
            .Where(x =>
                x.Id == message.OutboxMessageId &&
                x.JobKind == message.JobKind &&
                x.JobId == message.JobId &&
                ((x.State == BackgroundJobOutboxState.Pending &&
                  (x.LeaseExpiresAt == null || x.LeaseExpiresAt <= now)) ||
                 x.State == BackgroundJobOutboxState.Publishing ||
                 x.State == BackgroundJobOutboxState.Published ||
                 (x.State == BackgroundJobOutboxState.Processing &&
                  x.LeaseExpiresAt != null &&
                  x.LeaseExpiresAt < now)))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.State, BackgroundJobOutboxState.Processing)
                    .SetProperty(x => x.ProcessingToken, token)
                    .SetProperty(x => x.LeaseExpiresAt, leaseExpiresAt)
                    .SetProperty(
                        x => x.ProcessingAttempts,
                        x => x.ProcessingAttempts + 1),
                cancellationToken);
        if (claimed == 1)
        {
            var attempts = await db.BackgroundJobOutboxMessages.AsNoTracking()
                .Where(x => x.Id == message.OutboxMessageId)
                .Select(x => x.ProcessingAttempts)
                .SingleAsync(cancellationToken);
            return (
                true,
                false,
                attempts > options.ProcessingAttemptLimit,
                TimeSpan.Zero);
        }

        var current = await db.BackgroundJobOutboxMessages.AsNoTracking()
            .Where(x => x.Id == message.OutboxMessageId)
            .Select(x => new { x.State, x.LeaseExpiresAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (current is null || current.State == BackgroundJobOutboxState.Completed)
            return (false, true, false, TimeSpan.Zero);

        var retryAfter = current.LeaseExpiresAt.HasValue
            ? current.LeaseExpiresAt.Value - now
            : TimeSpan.FromSeconds(2);
        retryAfter = TimeSpan.FromSeconds(Math.Clamp(
            retryAfter.TotalSeconds,
            1,
            options.LeaseSeconds));
        return (false, false, false, retryAfter);
    }

    private async Task MarkJobRetryLimitExceededAsync(
        BackgroundJobEnvelope message,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var completedAt = DateTime.UtcNow;
        var error = $"后台任务连续处理失败超过 {options.ProcessingAttemptLimit} 次，" +
                    "已停止自动重试，请检查服务日志后重新创建任务。";

        switch (message.JobKind)
        {
            case BackgroundJobKind.AutomaticSchedule:
                await db.AutomaticScheduleJobs
                    .Where(x =>
                        x.Id == message.JobId &&
                        x.Status != AutomaticScheduleJobStatus.Succeeded &&
                        x.Status != AutomaticScheduleJobStatus.Failed)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                x => x.Status,
                                AutomaticScheduleJobStatus.Failed)
                            .SetProperty(x => x.ActiveSchedulePlanId, (Guid?)null)
                            .SetProperty(x => x.ErrorMessage, error)
                            .SetProperty(x => x.CompletedAt, completedAt),
                        cancellationToken);
                break;
            case BackgroundJobKind.SchedulePublish:
                await db.SchedulePublishJobs
                    .Where(x =>
                        x.Id == message.JobId &&
                        x.Status != SchedulePublishJobStatus.Succeeded &&
                        x.Status != SchedulePublishJobStatus.Failed)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                x => x.Status,
                                SchedulePublishJobStatus.Failed)
                            .SetProperty(x => x.ActiveAcademicTermId, (Guid?)null)
                            .SetProperty(x => x.CurrentStep, "后台处理已停止")
                            .SetProperty(x => x.ErrorMessage, error)
                            .SetProperty(x => x.CompletedAt, completedAt),
                        cancellationToken);
                break;
            case BackgroundJobKind.MakeupExamAuto:
                await db.MakeupExamAutoJobs
                    .Where(x =>
                        x.Id == message.JobId &&
                        x.Status != MakeupExamAutoJobStatus.Succeeded &&
                        x.Status != MakeupExamAutoJobStatus.Failed)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                x => x.Status,
                                MakeupExamAutoJobStatus.Failed)
                            .SetProperty(x => x.ErrorMessage, "Exams.Job.RetryLimit")
                            .SetProperty(x => x.CompletedAt, completedAt),
                        cancellationToken);
                break;
            case BackgroundJobKind.ExamArrangement:
                await db.ExamArrangementJobs
                    .Where(x =>
                        x.Id == message.JobId &&
                        x.Status != ExamArrangementJobStatus.Succeeded &&
                        x.Status != ExamArrangementJobStatus.Failed)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                x => x.Status,
                                ExamArrangementJobStatus.Failed)
                            .SetProperty(x => x.ActivePlanId, (Guid?)null)
                            .SetProperty(x => x.CurrentStep, "Exams.Job.Stopped")
                            .SetProperty(x => x.ErrorMessage, "Exams.Job.RetryLimit")
                            .SetProperty(x => x.CompletedAt, completedAt),
                        cancellationToken);
                break;
            case BackgroundJobKind.ExamSignInExport:
                var signInError = ExamJobText.Store(NotificationText.Resource("Exams.Job.RetryStopped", options.ProcessingAttemptLimit));
                await db.ExamSignInExportJobs
                    .Where(x =>
                        x.Id == message.JobId &&
                        x.Status != ExamSignInExportJobStatus.Succeeded &&
                        x.Status != ExamSignInExportJobStatus.Failed)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                x => x.Status,
                                ExamSignInExportJobStatus.Failed)
                            .SetProperty(x => x.CurrentStep, "Exams.Job.Stopped")
                            .SetProperty(x => x.ErrorMessage, signInError)
                            .SetProperty(x => x.CompletedAt, completedAt),
                        cancellationToken);
                break;
            case BackgroundJobKind.ExamPublish:
                await db.ExamPublishJobs
                    .Where(x =>
                        x.Id == message.JobId &&
                        x.Status != ExamPublishJobStatus.Succeeded &&
                        x.Status != ExamPublishJobStatus.Failed)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                x => x.Status,
                                ExamPublishJobStatus.Failed)
                            .SetProperty(x => x.ActivePlanId, (Guid?)null)
                            .SetProperty(x => x.CurrentStep, x => x.Kind == ExamPublishJobKind.ExperimentProjects
                                ? "Experiments.Job.Failed" : "Exams.Job.Stopped")
                            .SetProperty(x => x.ErrorMessage, x => x.Kind == ExamPublishJobKind.ExperimentProjects
                                ? "Experiments.Job.Error" : "Exams.Job.RetryLimit")
                            .SetProperty(x => x.CompletedAt, completedAt),
                        cancellationToken);
                break;
            case BackgroundJobKind.CourseGradeStatisticsRefresh:
                await db.CourseGradeStatisticsRefreshJobs
                    .Where(x => x.Id == message.JobId &&
                                x.Status != CourseGradeStatisticsRefreshJobStatus.Succeeded &&
                                x.Status != CourseGradeStatisticsRefreshJobStatus.Failed)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(x => x.Status,
                                CourseGradeStatisticsRefreshJobStatus.Failed)
                            .SetProperty(x => x.ErrorMessage, error)
                            .SetProperty(x => x.CompletedAt, completedAt),
                        cancellationToken);
                break;
            case BackgroundJobKind.GraduationAuditCalculation:
                await db.GraduationAuditBatches.Where(x => x.Id == message.JobId &&
                        x.Status == GraduationAuditBatchStatus.Draft &&
                        (x.CalculationStatus == AuditCalculationStatus.Queued || x.CalculationStatus == AuditCalculationStatus.Running))
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.CalculationStatus, AuditCalculationStatus.Failed)
                        .SetProperty(x => x.CalculationError, GraduationText.RetryLimit), cancellationToken);
                break;
            case BackgroundJobKind.DegreeAwardCalculation:
                await db.DegreeAwardBatches.Where(x => x.Id == message.JobId &&
                        x.Status == DegreeAwardBatchStatus.Draft &&
                        (x.CalculationStatus == AuditCalculationStatus.Queued || x.CalculationStatus == AuditCalculationStatus.Running))
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.CalculationStatus, AuditCalculationStatus.Failed)
                        .SetProperty(x => x.CalculationError, GraduationText.RetryLimit), cancellationToken);
                break;
            case BackgroundJobKind.DormitoryAutomaticAllocation:
                await db.DormitoryAllocationBatches.Where(x => x.Id == message.JobId &&
                        x.Status != DormitoryAllocationBatchStatus.PreviewReady &&
                        x.Status != DormitoryAllocationBatchStatus.Committed)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.Status, DormitoryAllocationBatchStatus.Failed)
                        .SetProperty(x => x.ErrorMessage, error)
                        .SetProperty(x => x.CompletedAt, completedAt), cancellationToken);
                break;
            case BackgroundJobKind.DormitoryHygieneCalculation:
                await db.DormitoryHygieneCalculations.Where(x => x.Id == message.JobId &&
                        x.Status != DormitoryHygieneCalculationStatus.Succeeded)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.Status, DormitoryHygieneCalculationStatus.Failed)
                        .SetProperty(x => x.ErrorMessage, error)
                        .SetProperty(x => x.CompletedAt, completedAt), cancellationToken);
                break;
            case BackgroundJobKind.ComprehensiveAssessmentCalculation:
                var calculationMode = await db.ComprehensiveAssessmentBatches.AsNoTracking()
                    .Where(x => x.Id == message.JobId)
                    .Select(x => (ComprehensiveAssessmentCalculationMode?)x.PendingCalculationMode)
                    .FirstOrDefaultAsync(cancellationToken);
                if (calculationMode == ComprehensiveAssessmentCalculationMode.Live)
                {
                    await db.ComprehensiveAssessmentBatches.Where(x => x.Id == message.JobId &&
                            x.LiveCalculationStatus != ComprehensiveAssessmentCalculationStatus.Succeeded)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(x => x.LiveCalculationStatus, ComprehensiveAssessmentCalculationStatus.Failed)
                            .SetProperty(x => x.LiveCalculationError, x => x.LiveCalculationError ?? error), cancellationToken);
                }
                else
                {
                    await db.ComprehensiveAssessmentBatches.Where(x => x.Id == message.JobId &&
                            x.CalculationStatus != ComprehensiveAssessmentCalculationStatus.Succeeded)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(x => x.CalculationStatus, ComprehensiveAssessmentCalculationStatus.Failed)
                            .SetProperty(x => x.CalculationError, x => x.CalculationError ?? error), cancellationToken);
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(message.JobKind),
                    message.JobKind,
                    null);
        }

        logger.LogError(
            "Background job {JobKind}/{JobId} exceeded {AttemptLimit} processing attempts.",
            message.JobKind,
            message.JobId,
            options.ProcessingAttemptLimit);
    }

    private async Task RunHeartbeatAsync(
        Guid outboxMessageId,
        Guid token,
        CancellationToken cancellationToken)
    {
        var intervalSeconds = Math.Max(5, options.LeaseSeconds / 3);
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), cancellationToken);
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.BackgroundJobOutboxMessages
                .Where(x =>
                    x.Id == outboxMessageId &&
                    x.State == BackgroundJobOutboxState.Processing &&
                    x.ProcessingToken == token)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        x => x.LeaseExpiresAt,
                        DateTime.UtcNow.AddSeconds(options.LeaseSeconds)),
                    cancellationToken);
        }
    }

    private async Task MarkCompletedAsync(
        Guid outboxMessageId,
        Guid token,
        CancellationToken cancellationToken,
        bool clearError = true)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.BackgroundJobOutboxMessages
            .Where(x =>
                x.Id == outboxMessageId &&
                x.State == BackgroundJobOutboxState.Processing &&
                x.ProcessingToken == token)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.State, BackgroundJobOutboxState.Completed)
                    .SetProperty(x => x.CompletedAt, DateTime.UtcNow)
                    .SetProperty(x => x.ProcessingToken, (Guid?)null)
                    .SetProperty(x => x.LeaseExpiresAt, (DateTime?)null)
                    .SetProperty(x => x.LastError, x => clearError ? null : x.LastError),
                cancellationToken);
    }

    private async Task ReleaseForRetryAsync(
        Guid outboxMessageId,
        Guid token,
        Exception exception,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = exception.GetBaseException().Message;
        if (message.Length > 2000)
            message = message[..2000];
        DateTime? retryAt = transport.IsDurable ? null : DateTime.UtcNow + ProcessingRetryDelay;
        var state = transport.IsDurable
            ? BackgroundJobOutboxState.Published
            : BackgroundJobOutboxState.Pending;
        await db.BackgroundJobOutboxMessages
            .Where(x =>
                x.Id == outboxMessageId &&
                x.State == BackgroundJobOutboxState.Processing &&
                x.ProcessingToken == token)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.State, state)
                    .SetProperty(x => x.ProcessingToken, (Guid?)null)
                    .SetProperty(x => x.LeaseExpiresAt, retryAt)
                    .SetProperty(x => x.LastError, message),
                cancellationToken);
    }
}
