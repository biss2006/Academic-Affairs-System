using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;
using static Jiaowu.Api.Modules.ComprehensiveAssessments.Application.AssessmentResult;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Queries;

internal sealed class CatalogQueries(AppDbContext context, AssessmentReviewAccess review)
    : AssessmentAccess(context, review)
{
    public async Task<AssessmentResult> GetSchemes(CancellationToken token)
    {
        var query = db.ComprehensiveAssessmentSchemes.AsNoTracking();
        var collegeId = RestrictedCollegeId();
        if (collegeId.HasValue) query = query.Where(x => x.CollegeId == collegeId ||
            x.CollegeId == null && x.Status == ComprehensiveAssessmentSchemeStatus.Published);
        return new Data(await query.OrderByDescending(x => x.CreatedAt).Select(x => new
        {
            x.Id,
            x.Name,
            x.Version,
            x.CollegeId,
            CollegeName = x.College != null ? x.College.Name : "全校",
            x.Status,
            x.RankingScope,
            x.PublicityDays,
            x.Notes,
            x.PublishedAt,
            Dimensions = x.Dimensions.OrderBy(d => d.SortOrder).Select(d => new
            { d.Id, d.Code, d.Name, d.SourceType, d.Weight, d.MaxScore, d.IsRequired, d.SortOrder }),
            Rules = x.Rules.OrderBy(r => r.SortOrder).Select(r => new
            { r.Id, r.ComprehensiveAssessmentDimensionId, r.Category, r.Level, r.Score, r.CategoryCap, r.SortOrder })
        }).ToListAsync(token));
    }

    public async Task<AssessmentResult> GetBatches(CancellationToken token)
    {
        var studentId = AssessmentScope.Scope == DataScope.Self ? await CurrentStudentIdAsync(token) : null;
        var query = db.ComprehensiveAssessmentBatches.AsNoTracking();
        if (studentId.HasValue)
        {
            var collegeId = await db.Students.Where(x => x.Id == studentId).Select(x => x.AdministrativeClass!.Major!.CollegeId).FirstAsync(token);
            query = query.Where(x => (x.CollegeId == null || x.CollegeId == collegeId) &&
                (x.Status == ComprehensiveAssessmentBatchStatus.Collecting ||
                 x.Status == ComprehensiveAssessmentBatchStatus.Publicizing ||
                 x.Status == ComprehensiveAssessmentBatchStatus.Published));
        }
        else if (AssessmentScope.Scope == DataScope.Self) query = query.Where(_ => false);
        else query = ApplyBatchScope(query);
        return new Data(await query.OrderByDescending(x => x.CreatedAt).Select(x => new
        {
            x.Id,
            x.Name,
            x.AcademicYear,
            x.AcademicTermId,
            TermName = x.AcademicTerm != null ? x.AcademicTerm.Name : null,
            x.CollegeId,
            CollegeName = x.College != null ? x.College.Name : "全校",
            x.Status,
            x.CalculationStatus,
            x.CalculationError,
            x.CalculatedAt,
            x.PublicityStartsAt,
            x.PublicityEndsAt,
            x.PublishedAt,
            x.PublicationCount,
            x.Notes,
            x.PlanPublishedAt,
            x.LiveEstimationEnabled,
            x.LiveCalculationStatus,
            x.LiveCalculationError,
            x.LiveCalculatedAt,
            SchemeName = x.Scheme!.Name,
            SchemeVersion = x.Scheme.Version,
            ResultCount = x.Results.Count,
            DeclarationCount = x.Declarations.Count,
            PendingDeclarationCount = x.Declarations.Count(d =>
                d.Status == ComprehensiveAssessmentDeclarationStatus.Submitted ||
                d.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved),
            PendingAppealCount = db.ComprehensiveAssessmentAppeals.Count(a =>
                a.ComprehensiveAssessmentBatchId == x.Id &&
                a.Status == ComprehensiveAssessmentAppealStatus.Submitted),
            AcceptedAppealCount = db.ComprehensiveAssessmentAppeals.Count(a =>
                a.ComprehensiveAssessmentBatchId == x.Id &&
                a.Status == ComprehensiveAssessmentAppealStatus.Approved),
            Dimensions = x.Scheme.Dimensions.OrderBy(d => d.SortOrder).Select(d => new
            { d.Id, d.Name, d.SourceType, d.Weight, d.MaxScore, d.IsRequired }),
            ScheduleNodes = x.ScheduleNodes.OrderBy(n => n.ScheduledAt).Select(n => new
            { n.Id, n.NodeType, n.ScheduledAt, n.ExecutionMode, n.Status, n.CompletedAt, n.Note }),
            DimensionLocks = x.DimensionLocks.OrderBy(l => l.Dimension!.SortOrder).Select(l => new
            {
                l.Id,
                l.ComprehensiveAssessmentDimensionId,
                DimensionName = l.Dimension!.Name,
                l.Dimension.SourceType,
                l.Dimension.IsRequired,
                l.Status,
                l.PlannedLockAt,
                l.DataCutoffAt,
                l.LockedAt,
                l.Version,
                l.StudentCount,
                l.MissingCount,
                l.ExemptCount,
                l.LastError,
                l.UnlockReason
            }),
            Rules = x.Scheme.Rules.OrderBy(r => r.SortOrder).Select(r => new
            {
                r.Id,
                r.ComprehensiveAssessmentDimensionId,
                DimensionName = r.Dimension!.Name,
                r.Category,
                r.Level,
                r.Score,
                r.CategoryCap
            })
        }).ToListAsync(token));
    }
}
