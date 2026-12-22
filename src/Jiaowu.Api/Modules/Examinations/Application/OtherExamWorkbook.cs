using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;

namespace Jiaowu.Api.Modules.Examinations.Application;

internal static class OtherExamWorkbook
{
    public static string[] Keys(OtherExamMetricKind kind) =>
        ["StudentNumber", kind switch
        {
            OtherExamMetricKind.Score => "OtherExamScore",
            OtherExamMetricKind.Level => "Level",
            _ => "OtherExamPassed"
        }, "Notes"];

    public static byte[] Create(OtherExamBatch batch) =>
        ExcelWorkbookHelper.Create(SharedResourceText.Get("ExcelImport.OtherExams.Sheet"),
            TabularExport.LocalizeHeaders(Keys(batch.MetricKind)), [],
            [SharedResourceText.Get("ExcelImport.OtherExams.Rows"), SharedResourceText.Get("ExcelImport.OtherExams.Match")],
            validateTemplate: true, maximumScore: batch.MaxScore);
}
