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

internal sealed class ResultQueries(AppDbContext context, AssessmentReviewAccess review)
    : ResultSelection(context, review)
{
    public async Task<AssessmentResult> GetResults(
        Guid id, int page = 1, int pageSize = 30, string? keyword = null,
        int? grade = null, Guid? collegeId = null, Guid? majorId = null, Guid? classId = null,
        CancellationToken token = default)
    {
        if (!await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking()).AnyAsync(x => x.Id == id, token)) return new Missing();
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 10, 100);
        var query = FinalResults(id, keyword, grade, collegeId, majorId, classId);
        var total = await query.CountAsync(token);
        var items = await query.OrderBy(x => x.ClassRank).ThenBy(x => x.Student!.StudentNumber)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(x => new
            {
                x.Id,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                CollegeName = x.Student.AdministrativeClass.Major.College!.Name,
                x.TotalScore,
                x.ClassRank,
                x.MajorRank,
                x.CollegeRank,
                x.MissingRequiredDimensionCount,
                Details = x.Details.OrderBy(d => d.Dimension!.SortOrder).Select(d => new
                {
                    d.Id,
                    d.ComprehensiveAssessmentDimensionId,
                    d.Dimension!.Name,
                    d.Dimension.SourceType,
                    d.SourceStatus,
                    d.RawScore,
                    d.WeightedScore,
                    d.Explanation
                })
            }).ToListAsync(token);
        return new Data(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    public async Task<AssessmentResult> GetLiveResults(
        Guid id, int page = 1, int pageSize = 30, string? keyword = null,
        int? grade = null, Guid? collegeId = null, Guid? majorId = null, Guid? classId = null,
        CancellationToken token = default)
    {
        if (!await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking())
                .AnyAsync(x => x.Id == id && x.PlanPublishedAt.HasValue, token))
            return new Missing();
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var query = LiveResults(id, keyword, grade, collegeId, majorId, classId);
        var total = await query.CountAsync(token);
        var items = await query
            .OrderBy(x => x.Student!.AdministrativeClass!.Code)
            .ThenBy(x => x.Student!.StudentNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new ComprehensiveAssessmentLiveResultView(
                x.Id, x.StudentId, x.Student!.StudentNumber, x.Student.Name,
                x.Student.AdministrativeClass!.Name,
                x.Student.AdministrativeClass.Major!.Name,
                x.Student.AdministrativeClass.Major.College!.Name,
                x.EstimatedTotalScore, x.MissingRequiredDimensionCount, x.CalculatedAt,
                x.Details.OrderBy(d => d.Dimension!.SortOrder)
                    .Select(d => new ComprehensiveAssessmentLiveResultDetailView(
                        d.Id, d.ComprehensiveAssessmentDimensionId, d.Dimension!.Name,
                        d.Dimension.SourceType, d.Dimension.Weight, d.SourceStatus,
                        d.RawScore, d.WeightedScore, d.IsLocked, d.LockVersion,
                        d.Explanation)).ToList()))
            .ToListAsync(token);
        return new Data(new PagedResult<ComprehensiveAssessmentLiveResultView>(items, total, page, pageSize));
    }

    public async Task<AssessmentResult> GetResultFilterOptions(Guid id, CancellationToken token)
    {
        var batch = await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking())
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return new Missing();
        var students = ApplyStudentScope(db.Students.AsNoTracking())
            .Where(x => !x.IsArchived &&
                        (x.Status == StudentStatus.Active || x.Status == StudentStatus.Suspended) &&
                        (!batch.CollegeId.HasValue ||
                         x.AdministrativeClass!.Major!.CollegeId == batch.CollegeId));
        return new Data(new
        {
            Grades = await students.Select(x => x.EnrollmentYear).Distinct()
                .OrderByDescending(x => x).ToListAsync(token),
            Colleges = await students.Select(x => new
            { x.AdministrativeClass!.Major!.CollegeId, x.AdministrativeClass.Major.College!.Name })
                .Distinct().OrderBy(x => x.Name).ToListAsync(token),
            Majors = await students.Select(x => new
            {
                Id = x.AdministrativeClass!.MajorId,
                x.AdministrativeClass.Major!.Name,
                x.AdministrativeClass.Major.CollegeId
            })
                .Distinct().OrderBy(x => x.Name).ToListAsync(token),
            Classes = await students.Select(x => new
            {
                Id = x.AdministrativeClassId,
                x.AdministrativeClass!.Name,
                x.AdministrativeClass.Grade,
                x.AdministrativeClass.MajorId
            })
                .Distinct().OrderBy(x => x.Grade).ThenBy(x => x.Name).ToListAsync(token)
        });
    }
}
