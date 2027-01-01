using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Operations.Application.Queries;

internal sealed class FailedJobRow
{
    public Guid Id { get; init; }
    public BackgroundJobKind Kind { get; init; }
    public int Variant { get; init; }
    public string? Context { get; init; }
    public string? Error { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? StartedAt { get; init; }
    public DateTime? CompletedAt { get; init; }
}

internal sealed class FailedJobSources(AppDbContext db)
{
    // Keep the projection translatable. Decode stored errors and localize labels only after paging.
    public IEnumerable<IQueryable<FailedJobRow>> For(BackgroundJobKind? kind)
    {
        if (kind is null or BackgroundJobKind.AutomaticSchedule)
            yield return db.AutomaticScheduleJobs.AsNoTracking()
                .Where(x => x.Status == AutomaticScheduleJobStatus.Failed)
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.AutomaticSchedule, Variant = 0,
                    Context = x.SchedulePlan!.Name, Error = x.ErrorMessage,
                    CreatedAt = x.CreatedAt, StartedAt = x.StartedAt, CompletedAt = x.CompletedAt
                });

        if (kind is null or BackgroundJobKind.SchedulePublish)
            yield return db.SchedulePublishJobs.AsNoTracking()
                .Where(x => x.Status == SchedulePublishJobStatus.Failed)
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.SchedulePublish, Variant = 0,
                    Context = x.SchedulePlan!.Name, Error = x.ErrorMessage,
                    CreatedAt = x.CreatedAt, StartedAt = x.StartedAt, CompletedAt = x.CompletedAt
                });

        if (kind is null or BackgroundJobKind.MakeupExamAuto)
            yield return db.MakeupExamAutoJobs.AsNoTracking()
                .Where(x => x.Status == MakeupExamAutoJobStatus.Failed)
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.MakeupExamAuto, Variant = 0,
                    Context = x.MakeupExamPlan!.Name, Error = x.ErrorMessage,
                    CreatedAt = x.CreatedAt, StartedAt = x.StartedAt, CompletedAt = x.CompletedAt
                });

        if (kind is null or BackgroundJobKind.ExamArrangement)
            yield return db.ExamArrangementJobs.AsNoTracking()
                .Where(x => x.Status == ExamArrangementJobStatus.Failed)
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.ExamArrangement, Variant = (int)x.Kind,
                    Context = null, Error = x.ErrorMessage,
                    CreatedAt = x.CreatedAt, StartedAt = x.StartedAt, CompletedAt = x.CompletedAt
                });

        if (kind is null or BackgroundJobKind.ExamSignInExport)
            yield return db.ExamSignInExportJobs.AsNoTracking()
                .Where(x => x.Status == ExamSignInExportJobStatus.Failed)
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.ExamSignInExport, Variant = 0,
                    Context = null, Error = x.ErrorMessage,
                    CreatedAt = x.CreatedAt, StartedAt = x.StartedAt, CompletedAt = x.CompletedAt
                });

        if (kind is null or BackgroundJobKind.ExamPublish)
            yield return db.ExamPublishJobs.AsNoTracking()
                .Where(x => x.Status == ExamPublishJobStatus.Failed)
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.ExamPublish, Variant = (int)x.Kind,
                    Context = null, Error = x.ErrorMessage,
                    CreatedAt = x.CreatedAt, StartedAt = x.StartedAt, CompletedAt = x.CompletedAt
                });

        if (kind is null or BackgroundJobKind.CourseGradeStatisticsRefresh)
            yield return db.CourseGradeStatisticsRefreshJobs.AsNoTracking()
                .Where(x => x.Status == CourseGradeStatisticsRefreshJobStatus.Failed)
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.CourseGradeStatisticsRefresh, Variant = 0,
                    Context = null, Error = x.ErrorMessage,
                    CreatedAt = x.CreatedAt, StartedAt = x.StartedAt, CompletedAt = x.CompletedAt
                });

        if (kind is null or BackgroundJobKind.GraduationAuditCalculation)
            yield return db.GraduationAuditBatches.AsNoTracking()
                .Where(x => x.CalculationStatus == AuditCalculationStatus.Failed)
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.GraduationAuditCalculation, Variant = 0,
                    Context = x.Name, Error = x.CalculationError,
                    CreatedAt = x.CreatedAt, StartedAt = null, CompletedAt = x.CalculatedAt
                });

        if (kind is null or BackgroundJobKind.DegreeAwardCalculation)
            yield return db.DegreeAwardBatches.AsNoTracking()
                .Where(x => x.CalculationStatus == AuditCalculationStatus.Failed)
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.DegreeAwardCalculation, Variant = 0,
                    Context = x.Name, Error = x.CalculationError,
                    CreatedAt = x.CreatedAt, StartedAt = null, CompletedAt = x.CalculatedAt
                });

        if (kind is null or BackgroundJobKind.DormitoryAutomaticAllocation)
            yield return db.DormitoryAllocationBatches.AsNoTracking()
                .Where(x => x.Status == DormitoryAllocationBatchStatus.Failed)
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.DormitoryAutomaticAllocation, Variant = 0,
                    Context = x.Name, Error = x.ErrorMessage,
                    CreatedAt = x.CreatedAt, StartedAt = null, CompletedAt = x.CompletedAt
                });

        if (kind is null or BackgroundJobKind.DormitoryHygieneCalculation)
            yield return db.DormitoryHygieneCalculations.AsNoTracking()
                .Where(x => x.Status == DormitoryHygieneCalculationStatus.Failed)
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.DormitoryHygieneCalculation, Variant = 0,
                    Context = x.AcademicTerm!.Name, Error = x.ErrorMessage,
                    CreatedAt = x.CreatedAt, StartedAt = x.StartedAt, CompletedAt = x.CompletedAt
                });

        if (kind is null or BackgroundJobKind.ComprehensiveAssessmentCalculation)
            yield return db.ComprehensiveAssessmentBatches.AsNoTracking()
                .Where(x => (x.CalculationStatus == ComprehensiveAssessmentCalculationStatus.Failed ||
                     x.LiveCalculationStatus == ComprehensiveAssessmentCalculationStatus.Failed))
                .Select(x => new FailedJobRow
                {
                    Id = x.Id, Kind = BackgroundJobKind.ComprehensiveAssessmentCalculation, Variant = 0,
                    Context = x.Name, Error = x.LiveCalculationStatus == ComprehensiveAssessmentCalculationStatus.Failed
                        ? x.LiveCalculationError : x.CalculationError,
                    CreatedAt = x.CreatedAt, StartedAt = null, CompletedAt = x.LiveCalculatedAt ?? x.CalculatedAt
                });
    }
}
