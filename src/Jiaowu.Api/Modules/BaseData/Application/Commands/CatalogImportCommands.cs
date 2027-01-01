using static Jiaowu.Api.Infrastructure.Excel.ExcelRowParser;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Common;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.BaseData.Application.Commands;

internal sealed partial class CatalogImportCommands(AppDbContext db, IAppCache cache)
{
    internal Task<CatalogImportOutcome> ImportAsync(
        string kind, IReadOnlyList<ExcelRow> rows, bool validateOnly, CancellationToken cancellationToken) =>
        CatalogImportTransaction.RunAsync(db, cache, AppCacheTags.BaseData, validateOnly,
            errors => kind.ToLowerInvariant() switch
            {
                "campuses" => ImportCampusesAsync(
                    rows, errors, cancellationToken),
                "colleges" => ImportCollegesAsync(
                    rows, errors, cancellationToken),
                "majors" => ImportMajorsAsync(
                    rows, errors, cancellationToken),
                "classes" => ImportClassesAsync(
                    rows, errors, cancellationToken),
                "terms" => ImportTermsAsync(
                    rows, errors, cancellationToken),
                "buildings" => ImportBuildingsAsync(
                    rows, errors, cancellationToken),
                "classrooms" => ImportClassroomsAsync(
                    rows, errors, cancellationToken),
                "course-categories" => ImportCourseCategoriesAsync(
                    rows, errors, cancellationToken),
                _ => throw new InvalidOperationException()
            }, cancellationToken);

    private static void ApplyCatalog(
        CatalogEntity entity,
        ExcelRow row,
        string name,
        List<string> errors)
    {
        entity.Name = name;
        entity.SortOrder = string.IsNullOrWhiteSpace(row["排序"])
            ? 0
            : ParseInt(row, "排序", 0, int.MaxValue, errors) ?? 0;
        entity.IsEnabled = ParseEnabled(row, errors);
    }

    private static bool ParseEnabled(ExcelRow row, List<string> errors)
    {
        var value = row["状态"];
        if (value is "启用" or "是" or "1" || value.Equals("enabled", StringComparison.OrdinalIgnoreCase) ||
            (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("yes", StringComparison.OrdinalIgnoreCase))) return true;
        if (value is "停用" or "否" or "0" || value.Equals("disabled", StringComparison.OrdinalIgnoreCase) ||
            (value.Equals("false", StringComparison.OrdinalIgnoreCase) || value.Equals("no", StringComparison.OrdinalIgnoreCase))) return false;
        errors.Add(SharedResourceText.Get("ExcelImport.Row.InvalidEnabledValue", row.RowNumber));
        return true;
    }

    private static bool ParseBoolean(
        ExcelRow row, string header, bool defaultValue, List<string> errors)
    {
        var value = row[header];
        if (string.IsNullOrWhiteSpace(value)) return defaultValue;
        if (value is "是" or "1" || (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("yes", StringComparison.OrdinalIgnoreCase)))
            return true;
        if (value is "否" or "0" || (value.Equals("false", StringComparison.OrdinalIgnoreCase) || value.Equals("no", StringComparison.OrdinalIgnoreCase)))
            return false;
        errors.Add(SharedResourceText.Get("ExcelImport.Row.InvalidYesNo", row.RowNumber, header));
        return defaultValue;
    }

    private static TermSeason? ParseSeason(ExcelRow row, List<string> errors)
    {
        var value = row["学期季"];
        if (value is "秋季" or "秋季学期" ||
            value.Equals("Autumn", StringComparison.OrdinalIgnoreCase)) return TermSeason.Autumn;
        if (value is "春季" or "春季学期" ||
            value.Equals("Spring", StringComparison.OrdinalIgnoreCase)) return TermSeason.Spring;
        if (value is "夏季" or "夏季学期" ||
            value.Equals("Summer", StringComparison.OrdinalIgnoreCase)) return TermSeason.Summer;
        errors.Add(SharedResourceText.Get("BaseData.Import.InvalidTermSeason", row.RowNumber));
        return null;
    }
}
