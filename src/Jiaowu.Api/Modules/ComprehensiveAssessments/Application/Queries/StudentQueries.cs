using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;
using static Jiaowu.Api.Modules.ComprehensiveAssessments.Application.AssessmentResult;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Queries;

internal sealed class StudentQueries(AppDbContext context, AssessmentReviewAccess review)
    : AssessmentAccess(context, review)
{
    public async Task<AssessmentResult> Mine(CancellationToken token)
    {
        var studentId = await CurrentStudentIdAsync(token);
        if (!studentId.HasValue) return new Missing(SharedResourceText.Get("Exams.StudentProfile.NotLinked"));
        var results = await db.ComprehensiveAssessmentResults.AsNoTracking()
            .Where(x => x.StudentId == studentId && (x.Batch!.Status == ComprehensiveAssessmentBatchStatus.Publicizing || x.Batch!.Status == ComprehensiveAssessmentBatchStatus.Published))
            .OrderByDescending(x => x.Batch!.AcademicYear).ThenByDescending(x => x.Batch!.CreatedAt)
            .Select(x => new
            {
                x.Id,
                BatchId = x.ComprehensiveAssessmentBatchId,
                BatchName = x.Batch!.Name,
                x.Batch.AcademicYear,
                x.Batch.Status,
                x.Batch.PublicityStartsAt,
                x.Batch.PublicityEndsAt,
                x.Batch.PublishedAt,
                x.TotalScore,
                x.ClassRank,
                x.MajorRank,
                x.CollegeRank,
                x.MissingRequiredDimensionCount,
                Details = x.Details.OrderBy(d => d.Dimension!.SortOrder).Select(d => new
                { d.Id, d.Dimension!.Name, d.Dimension.SourceType, d.Dimension.Weight, d.SourceStatus, d.RawScore, d.WeightedScore, d.Explanation })
            }).ToListAsync(token);
        return new Data(results);
    }

    public async Task<AssessmentResult> MyLive(CancellationToken token)
    {
        var studentId = await CurrentStudentIdAsync(token);
        if (!studentId.HasValue) return new Missing(SharedResourceText.Get("Exams.StudentProfile.NotLinked"));
        var results = await db.ComprehensiveAssessmentLiveResults.AsNoTracking()
            .Where(x => x.StudentId == studentId && x.Batch!.PlanPublishedAt.HasValue &&
                        x.Batch.LiveEstimationEnabled && x.Batch.Status != ComprehensiveAssessmentBatchStatus.Published)
            .OrderByDescending(x => x.Batch!.AcademicYear).ThenByDescending(x => x.Batch!.CreatedAt)
            .Select(x => new
            {
                x.Id,
                BatchId = x.ComprehensiveAssessmentBatchId,
                BatchName = x.Batch!.Name,
                x.Batch.AcademicYear,
                x.Batch.Status,
                x.EstimatedTotalScore,
                x.MissingRequiredDimensionCount,
                x.CalculatedAt,
                ScheduleNodes = x.Batch.ScheduleNodes.OrderBy(n => n.ScheduledAt).Select(n => new
                { n.NodeType, n.ScheduledAt, n.Status }),
                Details = x.Details.OrderBy(d => d.Dimension!.SortOrder).Select(d => new
                {
                    d.Id,
                    d.ComprehensiveAssessmentDimensionId,
                    d.Dimension!.Name,
                    d.Dimension.SourceType,
                    d.Dimension.Weight,
                    d.SourceStatus,
                    d.RawScore,
                    d.WeightedScore,
                    d.IsLocked,
                    d.LockVersion,
                    d.Explanation
                })
            }).ToListAsync(token);
        return new Data(results);
    }
}
