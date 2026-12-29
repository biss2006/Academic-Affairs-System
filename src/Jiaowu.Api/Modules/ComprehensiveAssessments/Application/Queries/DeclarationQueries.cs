using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;
using static Jiaowu.Api.Modules.ComprehensiveAssessments.Application.AssessmentResult;
using Jiaowu.Api.Contracts;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Queries;

internal sealed class DeclarationQueries(AppDbContext context, AssessmentReviewAccess review)
    : AssessmentAccess(context, review)
{
    public async Task<AssessmentResult> MyDeclarations(CancellationToken token)
    {
        var studentId = await CurrentStudentIdAsync(token);
        if (!studentId.HasValue) return new Missing();
        var query = db.ComprehensiveAssessmentDeclarations.AsNoTracking()
            .Where(x => x.StudentId == studentId).OrderByDescending(x => x.CreatedAt);
        return new Data(await DeclarationProjection(query).ToListAsync(token));
    }

    public async Task<AssessmentResult> PendingDeclarations(
        int page = 1, int pageSize = 30, Guid? batchId = null, string? keyword = null,
        CancellationToken token = default, Guid? id = null)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var query = ReviewAccess.PendingDeclarations().AsNoTracking();
        if (id.HasValue) query = query.Where(x => x.Id == id.Value);
        if (batchId.HasValue) query = query.Where(x => x.ComprehensiveAssessmentBatchId == batchId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            query = query.Where(x => x.Student!.StudentNumber.Contains(value) ||
                                     x.Student.Name.Contains(value) ||
                                     x.Student.AdministrativeClass!.Name.Contains(value) ||
                                     x.Title.Contains(value));
        }
        var total = await query.CountAsync(token);
        var items = await DeclarationProjection(query.OrderBy(x => x.SubmittedAt).ThenBy(x => x.Id))
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);
        return new Data(new PagedResult<AssessmentDeclarationView>(items, total, page, pageSize));
    }

    public async Task<AssessmentResult> GetAppeals(
        int page = 1, int pageSize = 30, Guid? batchId = null,
        ComprehensiveAssessmentAppealStatus? status = null, string? keyword = null,
        CancellationToken token = default, Guid? id = null)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var query = ReviewAccess.VisibleAppeals().AsNoTracking();
        if (id.HasValue) query = query.Where(x => x.Id == id.Value);
        if (batchId.HasValue) query = query.Where(x => x.ComprehensiveAssessmentBatchId == batchId);
        if (status.HasValue) query = query.Where(x => x.Status == status);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            query = query.Where(x => x.Student!.StudentNumber.Contains(value) ||
                                     x.Student.Name.Contains(value) ||
                                     x.Student.AdministrativeClass!.Name.Contains(value) ||
                                     x.Reason.Contains(value));
        }
        var total = await query.CountAsync(token);
        var items = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Select(x => new
        {
            x.Id,
            x.ComprehensiveAssessmentBatchId,
            BatchName = x.Batch!.Name,
            x.StudentId,
            x.Student!.StudentNumber,
            x.Student.Name,
            ClassName = x.Student.AdministrativeClass!.Name,
            x.ComprehensiveAssessmentResultDetailId,
            DimensionName = x.ResultDetail != null ? x.ResultDetail.Dimension!.Name : null,
            x.Reason,
            x.Status,
            x.ReviewComment,
            x.ReviewedAt,
            x.CreatedAt
        }).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);
        return new Data(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    private static IQueryable<AssessmentDeclarationView> DeclarationProjection(IQueryable<ComprehensiveAssessmentDeclaration> query) =>
        query.Select(x => new AssessmentDeclarationView(
            x.Id, x.ComprehensiveAssessmentBatchId, x.Batch!.Name, x.StudentId,
            x.Student!.StudentNumber, x.Student.Name, x.Student.AdministrativeClass!.Name,
            x.ComprehensiveAssessmentDimensionId, x.Dimension!.Name, x.Dimension.MaxScore, x.ComprehensiveAssessmentRuleId,
            x.Title, x.Category, x.Level, x.OccurredOn, x.EvidenceDescription, x.EvidenceUrl,
            x.ClaimedScore, x.ApprovedScore, x.Status, x.SubmittedAt, x.CounselorComment, x.CollegeComment, x.CreatedAt));
}
