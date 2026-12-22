using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Graduation.Domain;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Graduation.Application.GraduationResult;

namespace Jiaowu.Api.Modules.Graduation.Application.Queries;

internal sealed class DegreeAwardQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public async Task<GraduationResult> GetBatches(CancellationToken token)
    {
        var collegeId = currentUserDataScope.Current.ReviewCollege();
        return Found(await db.DegreeAwardBatches.AsNoTracking()
            .OrderByDescending(x => x.GraduationYear)
            .ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.GraduationYear,
                x.EnrollmentYear,
                x.DegreeName,
                x.MinimumGradePoint,
                x.ThesisRequirement,
                x.Status,
                x.Notes,
                x.CalculatedAt,
                x.CalculationStatus,
                CalculationError = GraduationText.Error(x.CalculationError),
                x.PublishedAt,
                ResultCount = x.Results.Count(result =>
                    !collegeId.HasValue ||
                    result.Student!.AdministrativeClass!.Major!.CollegeId == collegeId),
                GrantedCount = x.Results.Count(result =>
                    (!collegeId.HasValue ||
                     result.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) &&
                    result.Conclusion == DegreeAwardConclusion.Granted),
                NotGrantedCount = x.Results.Count(result =>
                    (!collegeId.HasValue ||
                     result.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) &&
                    result.Conclusion == DegreeAwardConclusion.NotGranted),
                OverrideCount = x.Results.Count(result =>
                    (!collegeId.HasValue ||
                     result.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) &&
                    result.IsOverridden)
            }).ToListAsync(token));
    }

    public async Task<GraduationResult> GetBatch(
        Guid id,
        string? cursor = null,
        int pageSize = 20,
        string? keyword = null,
        DegreeAwardConclusion? conclusion = null,
        int? grade = null,
        Guid? collegeId = null,
        Guid? majorId = null,
        Guid? administrativeClassId = null,
        CancellationToken token = default)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<DegreeResultCursor>(cursor, out var after))
            return Invalid(SharedResourceText.Get("DegreeAwards.Messages.InvalidCursor"));
        var batch = await db.DegreeAwardBatches.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return Missing();
        var source = ScopedResults(id, grade, collegeId, majorId, administrativeClassId);
        var summary = await source
            .GroupBy(_ => 1)
            .Select(group => new
            {
                ResultCount = group.Count(),
                GrantedCount = group.Count(x =>
                    x.Conclusion == DegreeAwardConclusion.Granted),
                NotGrantedCount = group.Count(x =>
                    x.Conclusion == DegreeAwardConclusion.NotGranted),
                OverrideCount = group.Count(x => x.IsOverridden)
            })
            .FirstOrDefaultAsync(token);

        source = Filter(source, keyword, conclusion);
        var total = await source.CountAsync(token);
        if (after is not null)
        {
            source = source.Where(x => x.Student!.StudentNumber.CompareTo(after.StudentNumber) > 0 ||
                x.Student.StudentNumber == after.StudentNumber && x.Id.CompareTo(after.Id) > 0);
        }
        var rows = await source.OrderBy(x => x.Student!.StudentNumber).ThenBy(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                CollegeName = x.Student.AdministrativeClass.Major.College!.Name,
                x.AverageGradePoint,
                x.ThesisProjectId, x.ThesisTitle, x.ThesisScore, x.ThesisPublishedAt, x.ThesisStatus,
                x.CalculatedConclusion,
                x.Conclusion,
                ExceptionReason = ThesisReason(GraduationText.English ? x.ExceptionReasonEn ?? x.ExceptionReason : x.ExceptionReason, batch.ThesisRequirement, x.ThesisStatus),
                x.IsOverridden,
                x.ReviewComment,
                x.ReviewedAt
            }).ToListAsync(token);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();

        return Found(new
        {
            batch.Id,
            batch.Name,
            batch.GraduationYear,
            batch.EnrollmentYear,
            batch.DegreeName,
            batch.MinimumGradePoint,
            batch.ThesisRequirement,
            batch.Status,
            batch.Notes,
            batch.CalculatedAt,
            batch.CalculationStatus,
            CalculationError = GraduationText.Error(batch.CalculationError),
            batch.PublishedAt,
            ResultCount = summary?.ResultCount ?? 0,
            GrantedCount = summary?.GrantedCount ?? 0,
            NotGrantedCount = summary?.NotGrantedCount ?? 0,
            OverrideCount = summary?.OverrideCount ?? 0,
            Results = new
            {
                Items = items,
                Total = total,
                HasMore = hasMore,
                NextCursor = hasMore && last is not null
                    ? CursorToken.Encode(new DegreeResultCursor(last.StudentNumber, last.Id)) : null,
                PageSize = pageSize
            }
        });
    }

    public async Task<GraduationExport?> Export(
        Guid id,
        string? keyword,
        DegreeAwardConclusion? conclusion,
        int? grade,
        Guid? collegeId,
        Guid? majorId,
        Guid? administrativeClassId,
        CancellationToken token)
    {
        var batch = await db.DegreeAwardBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return null;
        var results = Filter(ScopedResults(id, grade, collegeId, majorId, administrativeClassId), keyword, conclusion);
        var rows = await results.OrderBy(x => x.Student!.StudentNumber).ThenBy(x => x.Id).Select(x => new
        {
            x.Student!.StudentNumber, x.Student.Name,
            College = x.Student.AdministrativeClass!.Major!.College!.Name,
            Major = x.Student.AdministrativeClass.Major!.Name, Class = x.Student.AdministrativeClass.Name,
            x.AverageGradePoint, x.ExceptionReason, x.ExceptionReasonEn, x.Conclusion, x.IsOverridden, x.ReviewComment, x.ThesisTitle, x.ThesisScore, x.ThesisStatus
        }).ToListAsync(token);
        var exportRows = rows.Select(x => (IReadOnlyList<object?>)[x.StudentNumber, x.Name, x.College, x.Major, x.Class,
                x.AverageGradePoint, x.Conclusion == DegreeAwardConclusion.Granted ? SharedResourceText.Get("Exports.Values.DegreeRecommended") : SharedResourceText.Get("Exports.Values.DegreeWithheld"),
                ThesisReason(GraduationText.English ? x.ExceptionReasonEn ?? x.ExceptionReason : x.ExceptionReason, batch.ThesisRequirement, x.ThesisStatus), x.IsOverridden ? SharedResourceText.Get("Exports.Values.Yes") : SharedResourceText.Get("Exports.Values.No"), x.ReviewComment,
                SharedResourceText.Get($"DegreeAwards.Thesis.Status.{x.ThesisStatus}"), x.ThesisTitle, x.ThesisScore]).ToList();
        return new(batch.GraduationYear, batch.EnrollmentYear, exportRows);
    }

    public async Task<GraduationResult> GetMyResult(CancellationToken token)
    {
        var userId = currentUserDataScope.Current.UserId;
        var result = await db.DegreeAwardResults.AsNoTracking()
            .Where(x => x.Student!.UserId == userId &&
                        x.DegreeAwardBatch!.Status == DegreeAwardBatchStatus.Published)
            .OrderByDescending(x => x.DegreeAwardBatch!.GraduationYear)
            .ThenByDescending(x => x.DegreeAwardBatch!.PublishedAt).ThenByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id,
                BatchName = x.DegreeAwardBatch!.Name,
                x.DegreeAwardBatch.GraduationYear,
                x.DegreeAwardBatch.DegreeName,
                x.DegreeAwardBatch.MinimumGradePoint,
                x.DegreeAwardBatch.ThesisRequirement,
                x.Student!.StudentNumber,
                x.Student.Name,
                MajorName = x.Student.AdministrativeClass!.Major!.Name,
                x.AverageGradePoint,
                x.ThesisProjectId, x.ThesisTitle, x.ThesisScore, x.ThesisPublishedAt, x.ThesisStatus,
                x.Conclusion,
                ExceptionReason = ThesisReason(GraduationText.English ? x.ExceptionReasonEn ?? x.ExceptionReason : x.ExceptionReason, x.DegreeAwardBatch.ThesisRequirement, x.ThesisStatus),
                x.IsOverridden,
                x.ReviewComment,
                x.DegreeAwardBatch.PublishedAt
            }).FirstOrDefaultAsync(token);
        return Found(result);
    }

    private sealed record DegreeResultCursor(string StudentNumber, Guid Id);

    private static string ThesisReason(string reason, DegreeThesisRequirement requirement, DegreeThesisStatus status)
    {
        if (DegreeAwardRules.ThesisEligible(requirement, status)) return reason;
        var key = status == DegreeThesisStatus.Passed ? "DegreeAwards.Thesis.ArchiveRequired" : $"DegreeAwards.Thesis.Reason.{status}";
        var thesisReason = SharedResourceText.Get(key);
        return string.IsNullOrEmpty(reason) ? thesisReason : SharedResourceText.Get("DegreeAwards.Thesis.CombinedReason", reason, thesisReason);
    }

    private IQueryable<DegreeAwardResult> ScopedResults(Guid id, int? grade, Guid? collegeId,
        Guid? majorId, Guid? administrativeClassId)
    {
        var restrictedCollegeId = currentUserDataScope.Current.ReviewCollege();
        var source = db.DegreeAwardResults.AsNoTracking()
            .Where(x => x.DegreeAwardBatchId == id);
        if (restrictedCollegeId.HasValue)
            source = source.Where(x =>
                x.Student!.AdministrativeClass!.Major!.CollegeId == restrictedCollegeId);
        if (grade.HasValue)
            source = source.Where(x => x.Student!.AdministrativeClass!.Grade == grade);
        if (collegeId.HasValue)
            source = source.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue)
            source = source.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId);
        if (administrativeClassId.HasValue)
            source = source.Where(x => x.Student!.AdministrativeClassId == administrativeClassId);
        return source;
    }

    private static IQueryable<DegreeAwardResult> Filter(IQueryable<DegreeAwardResult> source,
        string? keyword, DegreeAwardConclusion? conclusion)
    {
        var normalizedKeyword = keyword?.Trim();
        if (!string.IsNullOrWhiteSpace(normalizedKeyword))
            source = source.Where(x =>
                x.Student!.StudentNumber.Contains(normalizedKeyword) ||
                x.Student.Name.Contains(normalizedKeyword) ||
                x.Student.AdministrativeClass!.Name.Contains(normalizedKeyword) ||
                x.Student.AdministrativeClass.Major!.Name.Contains(normalizedKeyword));
        if (conclusion.HasValue)
            source = source.Where(x => x.Conclusion == conclusion.Value);
        return source;
    }
}
