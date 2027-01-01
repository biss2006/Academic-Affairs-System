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
using Jiaowu.Api.Modules.Dormitories.Contracts;
using Jiaowu.Api.Modules.Dormitories.Application.Queries;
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

public sealed partial class BackgroundJobRunner(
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
        var result = await new AutomaticAllocation(db).BuildAutomaticAssignments(payload.StudentIds, payload.BuildingIds, token);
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
}
