using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Graduation.Application.GraduationResult;

namespace Jiaowu.Api.Modules.Graduation.Application.Queries;

internal sealed class GraduationAuditQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public async Task<GraduationResult> GetBatches(CancellationToken token)
    {
        var collegeId = currentUserDataScope.Current.ReviewCollege();
        return Found(await db.GraduationAuditBatches.AsNoTracking()
            .OrderByDescending(x => x.GraduationYear)
            .ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.GraduationYear,
                x.EnrollmentYear,
                x.Status,
                x.Notes,
                x.CalculatedAt,
                x.CalculationStatus,
                CalculationError = GraduationText.Error(x.CalculationError),
                x.PublishedAt,
                x.CreatedAt,
                ResultCount = x.Results.Count(result =>
                    !collegeId.HasValue ||
                    result.Student!.AdministrativeClass!.Major!.CollegeId == collegeId),
                EligibleCount = x.Results.Count(result =>
                    (!collegeId.HasValue ||
                     result.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) &&
                    result.Conclusion == GraduationAuditConclusion.Eligible),
                IneligibleCount = x.Results.Count(result =>
                    (!collegeId.HasValue ||
                     result.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) &&
                    result.Conclusion == GraduationAuditConclusion.Ineligible),
                OverrideCount = x.Results.Count(result =>
                    (!collegeId.HasValue ||
                     result.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) &&
                    result.IsOverridden)
            }).ToListAsync(token));
    }

    public async Task<GraduationResult> GetBatch(
        Guid id,
        int page = 1,
        int pageSize = 20,
        string? keyword = null,
        GraduationAuditConclusion? conclusion = null,
        int? grade = null,
        Guid? collegeId = null,
        Guid? majorId = null,
        Guid? administrativeClassId = null,
        CancellationToken token = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var batch = await db.GraduationAuditBatches.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return Missing();

        var results = ScopedResults(id, grade, collegeId, majorId, administrativeClassId);
        var summary = await results
            .GroupBy(_ => 1)
            .Select(group => new
            {
                ResultCount = group.Count(),
                EligibleCount = group.Count(x =>
                    x.Conclusion == GraduationAuditConclusion.Eligible),
                IneligibleCount = group.Count(x =>
                    x.Conclusion == GraduationAuditConclusion.Ineligible),
                OverrideCount = group.Count(x => x.IsOverridden)
            })
            .FirstOrDefaultAsync(token);

        results = Filter(results, keyword, conclusion);
        var total = await results.CountAsync(token);
        var items = await results
            .OrderBy(x => x.Student!.StudentNumber).ThenBy(x => x.Id)
            .Skip((int)Math.Min((long)(page - 1) * pageSize, int.MaxValue))
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                CollegeName = x.Student.AdministrativeClass.Major.College!.Name,
                x.StudentStatusSnapshot,
                PlanName = x.CurriculumPlan != null ? x.CurriculumPlan.Name : null,
                x.RequiredCredits,
                x.EarnedCredits,
                x.RequiredCourseCount,
                x.PassedRequiredCourseCount,
                x.FailedCourseCount,
                MissingCourseNames = GraduationText.English ? x.MissingCourseNamesEn ?? x.MissingCourseNames : x.MissingCourseNames,
                x.CalculatedConclusion,
                x.Conclusion,
                x.IsOverridden,
                x.ReviewComment,
                x.ReviewedAt
            }).ToListAsync(token);

        return Found(new
        {
            batch.Id,
            batch.Name,
            batch.GraduationYear,
            batch.EnrollmentYear,
            batch.Status,
            batch.Notes,
            batch.CalculatedAt,
            batch.CalculationStatus,
            CalculationError = GraduationText.Error(batch.CalculationError),
            batch.PublishedAt,
            ResultCount = summary?.ResultCount ?? 0,
            EligibleCount = summary?.EligibleCount ?? 0,
            IneligibleCount = summary?.IneligibleCount ?? 0,
            OverrideCount = summary?.OverrideCount ?? 0,
            Results = new
            {
                Items = items,
                Total = total,
                Page = page,
                PageSize = pageSize
            }
        });
    }

    public async Task<GraduationExport?> Export(
        Guid id,
        string? keyword,
        GraduationAuditConclusion? conclusion,
        int? grade,
        Guid? collegeId,
        Guid? majorId,
        Guid? administrativeClassId,
        CancellationToken token)
    {
        var batch = await db.GraduationAuditBatches.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return null;
        var results = Filter(ScopedResults(id, grade, collegeId, majorId, administrativeClassId), keyword, conclusion);
        var rows = await results.OrderBy(x => x.Student!.StudentNumber).ThenBy(x => x.Id).Select(x => new
        {
            x.Student!.StudentNumber,
            x.Student.Name,
            College = x.Student.AdministrativeClass!.Major!.College!.Name,
            Major = x.Student.AdministrativeClass.Major!.Name,
            Class = x.Student.AdministrativeClass.Name,
            x.RequiredCredits,
            x.EarnedCredits,
            x.RequiredCourseCount,
            x.PassedRequiredCourseCount,
            x.FailedCourseCount,
            MissingCourseNames = GraduationText.English ? x.MissingCourseNamesEn ?? x.MissingCourseNames : x.MissingCourseNames,
            x.Conclusion,
            x.IsOverridden,
            x.ReviewComment
        }).ToListAsync(token);
        var exportRows = rows.Select(x => (IReadOnlyList<object?>)[x.StudentNumber, x.Name, x.College, x.Major, x.Class,
                x.RequiredCredits, x.EarnedCredits, $"{x.PassedRequiredCourseCount}/{x.RequiredCourseCount}", x.FailedCourseCount,
                x.MissingCourseNames, x.Conclusion == GraduationAuditConclusion.Eligible ? SharedResourceText.Get("Exports.Values.GraduationEligible") : SharedResourceText.Get("Exports.Values.GraduationIneligible"),
                x.IsOverridden ? SharedResourceText.Get("Exports.Values.Yes") : SharedResourceText.Get("Exports.Values.No"), x.ReviewComment]).ToList();
        return new(batch.GraduationYear, batch.EnrollmentYear, exportRows);
    }

    public async Task<GraduationResult> GetMyResult(CancellationToken token)
    {
        var userId = currentUserDataScope.Current.UserId;
        var result = await db.GraduationAuditResults.AsNoTracking()
            .Where(x => x.Student!.UserId == userId &&
                        x.GraduationAuditBatch!.Status ==
                            GraduationAuditBatchStatus.Published)
            .OrderByDescending(x => x.GraduationAuditBatch!.GraduationYear)
            .ThenByDescending(x => x.GraduationAuditBatch!.PublishedAt).ThenByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id,
                BatchName = x.GraduationAuditBatch!.Name,
                x.GraduationAuditBatch.GraduationYear,
                x.Student!.StudentNumber,
                x.Student.Name,
                MajorName = x.Student.AdministrativeClass!.Major!.Name,
                PlanName = x.CurriculumPlan != null ? x.CurriculumPlan.Name : null,
                x.RequiredCredits,
                x.EarnedCredits,
                x.RequiredCourseCount,
                x.PassedRequiredCourseCount,
                x.FailedCourseCount,
                MissingCourseNames = GraduationText.English ? x.MissingCourseNamesEn ?? x.MissingCourseNames : x.MissingCourseNames,
                x.Conclusion,
                x.IsOverridden,
                x.ReviewComment,
                x.GraduationAuditBatch.PublishedAt
            }).FirstOrDefaultAsync(token);
        return Found(result);
    }

    private IQueryable<GraduationAuditResult> ScopedResults(Guid id, int? grade, Guid? collegeId,
        Guid? majorId, Guid? administrativeClassId)
    {
        var restrictedCollegeId = currentUserDataScope.Current.ReviewCollege();
        var results = db.GraduationAuditResults.AsNoTracking()
            .Where(x => x.GraduationAuditBatchId == id);
        if (restrictedCollegeId.HasValue)
            results = results.Where(x =>
                x.Student!.AdministrativeClass!.Major!.CollegeId == restrictedCollegeId);
        if (grade.HasValue)
            results = results.Where(x => x.Student!.AdministrativeClass!.Grade == grade);
        if (collegeId.HasValue)
            results = results.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue)
            results = results.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId);
        if (administrativeClassId.HasValue)
            results = results.Where(x => x.Student!.AdministrativeClassId == administrativeClassId);
        return results;
    }

    private static IQueryable<GraduationAuditResult> Filter(IQueryable<GraduationAuditResult> results,
        string? keyword, GraduationAuditConclusion? conclusion)
    {
        var normalizedKeyword = keyword?.Trim();
        if (!string.IsNullOrWhiteSpace(normalizedKeyword))
            results = results.Where(x =>
                x.Student!.StudentNumber.Contains(normalizedKeyword) ||
                x.Student.Name.Contains(normalizedKeyword) ||
                x.Student.AdministrativeClass!.Name.Contains(normalizedKeyword) ||
                x.Student.AdministrativeClass.Major!.Name.Contains(normalizedKeyword));
        if (conclusion.HasValue)
            results = results.Where(x => x.Conclusion == conclusion.Value);
        return results;
    }
}
