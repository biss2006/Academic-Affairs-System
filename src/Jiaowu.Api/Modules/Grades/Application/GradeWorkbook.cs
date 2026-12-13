using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Modules.Grades.Application;

internal static class GradeWorkbook
{
    public static readonly string[] HeaderKeys =
        ["StudentNumber", "Name", "Class", "RegularScore", "FinalScore", "CalculatedTotal", "FinalEvaluation", "ExamStatus", "Notes"];

    public static string[] Headers(IEnumerable<string> items, bool importing)
    {
        var headers = importing ? TabularExport.DefaultHeaders(HeaderKeys) : TabularExport.LocalizeHeaders(HeaderKeys);
        // The calculated total and final evaluation are optional in older uploads.
        return importing
            ? [.. headers[..4], .. items, headers[4], .. headers[7..]]
            : [.. headers[..4], .. items, .. headers[4..]];
    }

    public static string GradeExamStatusName(GradeExamStatus status) =>
        SharedResourceText.Get(StatusKey(status));

    private static string StatusKey(GradeExamStatus status) => status switch
    {
        GradeExamStatus.Absent => "Exports.Values.Exam.Absent",
        GradeExamStatus.Deferred => "Exports.Values.Exam.Deferred",
        GradeExamStatus.Exempt => "Exports.Values.Exam.Exempt",
        GradeExamStatus.Makeup => "Exports.Values.Exam.Makeup",
        GradeExamStatus.Disqualified => "Exports.Values.Exam.Disqualified",
        _ => "Exports.Values.Exam.Normal"
    };

    public static GradeExamStatus? ParseExamStatus(string text)
    {
        if (text.Length == 0) return GradeExamStatus.Normal;
        foreach (var status in Enum.GetValues<GradeExamStatus>())
            if (Matches(text, StatusKey(status))) return status;
        return null;
    }

    public static bool Matches(string text, string key) =>
        AppCultures.Supported.Any(culture =>
            string.Equals(text, SharedResourceText.GetForCulture(culture, key), StringComparison.OrdinalIgnoreCase));

    public static string? GradeResultName(GradeResult? result) => result switch
    {
        GradeResult.Pass => SharedResourceText.Get("Exports.Values.Pass"),
        GradeResult.Fail => SharedResourceText.Get("Exports.Values.Fail"),
        >= GradeResult.A and <= GradeResult.E => result.ToString(),
        _ => null
    };
}
