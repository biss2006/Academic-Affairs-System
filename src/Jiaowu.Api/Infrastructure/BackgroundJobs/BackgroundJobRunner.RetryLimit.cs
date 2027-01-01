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

public sealed partial class BackgroundJobRunner
{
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
}
