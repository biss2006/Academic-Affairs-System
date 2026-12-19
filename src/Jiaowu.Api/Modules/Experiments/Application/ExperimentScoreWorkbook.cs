using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Modules.Experiments.Application;

internal static class ExperimentScoreWorkbook
{
    public static readonly string[] HeaderKeys =
        ["StudentNumber", "Name", "Class", "LabParticipation", "LabSafety", "LabAttempts",
         "LabCalculatedTotal", "LabTeacherComment", "LabSubmission", "SubmittedAt", "LabLate"];

    public static List<string> ExperimentImportHeaders(IEnumerable<ExperimentGradeItem> items)
    {
        var headers = TabularExport.LocalizeHeaders(HeaderKeys);
        var ordered = items.OrderBy(item => item.SortOrder).ToList();
        return [.. headers.Take(4), .. ordered.Select(item => item.Name), .. headers.Skip(4),
            .. ordered.Select(item => SharedResourceText.Get("Exports.Columns.LabItemComment", item.Name))];
    }

    public static string ParticipationLabel(ExperimentParticipationStatus status) =>
        SharedResourceText.Get($"ExcelImport.LabGrades.Status.{status}");

    public static string Flag(bool value) => SharedResourceText.Get(value ? "Exports.Values.Yes" : "Exports.Values.No");

    public static string? CommentHeader(ExcelRow row, string name)
    {
        foreach (var culture in AppCultures.Supported)
        {
            var header = SharedResourceText.GetForCulture(culture, "Exports.Columns.LabItemComment", name);
            if (row.Values.ContainsKey(header)) return header;
        }
        return null;
    }
}
