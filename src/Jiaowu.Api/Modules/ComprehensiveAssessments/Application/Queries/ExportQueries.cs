using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;
using static Jiaowu.Api.Modules.ComprehensiveAssessments.Application.AssessmentResult;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Queries;

internal sealed class ExportQueries(AppDbContext context, AssessmentReviewAccess review)
    : ResultSelection(context, review)
{
    public async Task<AssessmentResult> ExportResults(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? classId = null, CancellationToken token = default, bool columnsOnly = false, string? columns = null, string? format = null)
    {
        var batch = await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking())
            .Include(x => x.Scheme).ThenInclude(x => x!.Dimensions)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return new Missing();
        var dimensions = batch.Scheme!.Dimensions.OrderBy(x => x.SortOrder).ToArray();
        var results = FinalResults(id, keyword, grade, collegeId, majorId, classId)
            .Include(x => x.Details)
            .Include(x => x.Student).ThenInclude(x => x!.AdministrativeClass)
                .ThenInclude(x => x!.Major).ThenInclude(x => x!.College);
        var resultRows = await results.OrderBy(x => x.Student!.AdministrativeClass!.Code)
            .ThenBy(x => x.ClassRank).ThenBy(x => x.Student!.StudentNumber).ToListAsync(token);
        var headers = TabularExport.LocalizeHeaders(
            "StudentNumber", "Name", "Cohort", "AdministrativeClass", "Major", "College", "TotalScore", "ClassRank", "MajorRank", "CollegeRank", "MissingRequiredDimensionCount").ToList();
        headers.AddRange(dimensions.Select(x => SharedResourceText.Get("Exports.Columns.DimensionRawScore", x.Name)));
        headers.AddRange(dimensions.Select(x => SharedResourceText.Get("Exports.Columns.DimensionWeightedScore", x.Name)));
        if (columnsOnly) return new Data(headers);
        var rows = resultRows.Select(result =>
        {
            var values = new List<object?>
            {
                result.Student!.StudentNumber, result.Student.Name, result.Student.EnrollmentYear,
                result.Student.AdministrativeClass!.Name,
                result.Student.AdministrativeClass.Major!.Name, result.Student.AdministrativeClass.Major.College!.Name,
                result.TotalScore, result.ClassRank, result.MajorRank, result.CollegeRank, result.MissingRequiredDimensionCount
            };
            var detailMap = result.Details.ToDictionary(x => x.ComprehensiveAssessmentDimensionId);
            values.AddRange(dimensions.Select(x => detailMap.GetValueOrDefault(x.Id)?.RawScore));
            values.AddRange(dimensions.Select(x => detailMap.GetValueOrDefault(x.Id)?.WeightedScore));
            return (IReadOnlyList<object?>)values;
        }).ToList();
        if (columns is not null || format is not null)
            return new Table(SharedResourceText.Get("Exports.Sheets.AssessmentResults"), headers.ToArray(), rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.Sheets.AssessmentResults"), headers, rows,
            [SharedResourceText.Get("Exports.Notes.StudentsWithinScope"), SharedResourceText.Get("Exports.Notes.AssessmentResultsSnapshot")]);
        return new Workbook(bytes,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.AssessmentResults"), ".xlsx", batch.Name));
    }

    public async Task<AssessmentResult> ExportLiveResults(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? classId = null, CancellationToken token = default, bool columnsOnly = false, string? columns = null, string? format = null)
    {
        var batch = await ApplyBatchScope(db.ComprehensiveAssessmentBatches.AsNoTracking())
            .Include(x => x.Scheme).ThenInclude(x => x!.Dimensions)
            .FirstOrDefaultAsync(x => x.Id == id && x.PlanPublishedAt.HasValue, token);
        if (batch is null) return new Missing();
        var dimensions = batch.Scheme!.Dimensions.OrderBy(x => x.SortOrder).ToArray();
        var query = LiveResults(id, keyword, grade, collegeId, majorId, classId)
            .Include(x => x.Details)
            .Include(x => x.Student).ThenInclude(x => x!.AdministrativeClass)
                .ThenInclude(x => x!.Major).ThenInclude(x => x!.College);
        var results = await query.OrderBy(x => x.Student!.AdministrativeClass!.Code)
            .ThenBy(x => x.Student!.StudentNumber).ToListAsync(token);
        var headers = TabularExport.LocalizeHeaders(
            "StudentNumber", "Name", "Cohort", "AdministrativeClass", "Major", "College", "EstimatedTotalScore", "MissingRequiredDimensionCount", "CalculatedAt").ToList();
        headers.AddRange(dimensions.Select(x => SharedResourceText.Get("Exports.Columns.DimensionRawScore", x.Name)));
        headers.AddRange(dimensions.Select(x => SharedResourceText.Get("Exports.Columns.DimensionWeightedScore", x.Name)));
        headers.AddRange(dimensions.Select(x => SharedResourceText.Get("Exports.Columns.DimensionStatus", x.Name)));
        if (columnsOnly) return new Data(headers);
        var rows = results.Select(result =>
        {
            var values = new List<object?>
            {
                result.Student!.StudentNumber, result.Student.Name, result.Student.EnrollmentYear,
                result.Student.AdministrativeClass!.Name, result.Student.AdministrativeClass.Major!.Name,
                result.Student.AdministrativeClass.Major.College!.Name, result.EstimatedTotalScore,
                result.MissingRequiredDimensionCount, result.CalculatedAt
            };
            var detailMap = result.Details.ToDictionary(x => x.ComprehensiveAssessmentDimensionId);
            values.AddRange(dimensions.Select(x => detailMap.GetValueOrDefault(x.Id)?.RawScore));
            values.AddRange(dimensions.Select(x => detailMap.GetValueOrDefault(x.Id)?.WeightedScore));
            values.AddRange(dimensions.Select(x =>
            {
                var detail = detailMap.GetValueOrDefault(x.Id);
                return detail?.IsLocked == true ? SharedResourceText.Get("Exports.Values.DimensionLocked", detail.LockVersion) : SharedResourceText.Get("Exports.Values.DimensionLive");
            }));
            return (IReadOnlyList<object?>)values;
        }).ToList();
        if (columns is not null || format is not null)
            return new Table(SharedResourceText.Get("Exports.Sheets.AssessmentForecast"), headers.ToArray(), rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.Sheets.AssessmentForecast"), headers, rows,
            [SharedResourceText.Get("Exports.Notes.FilteredByAccess"), SharedResourceText.Get("Exports.Notes.AssessmentForecastLimit")]);
        return new Workbook(bytes,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.AssessmentForecast"), ".xlsx", batch.Name));
    }
}
