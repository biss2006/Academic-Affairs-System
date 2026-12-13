using System.Globalization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Grades.Application.GradeWorkbook;

namespace Jiaowu.Api.Modules.Grades.Application.Queries;

internal sealed record GradeTemplate(byte[] Content, string Name);
internal sealed record GradeExport(List<string> Headers, IReadOnlyList<IReadOnlyList<object?>> Rows);

internal sealed class GradeWorkbookQuery(AppDbContext db, GradeSheetAccess access)
{
    public async Task<GradeExport?> ExportAsync(Guid id, bool columnsOnly, CancellationToken cancellationToken)
    {
        var sheet = await access.AccessibleSheets().AsNoTracking()
            .Where(sheet => sheet.Id == id)
            .Select(sheet => new
            {
                TermName = sheet.TeachingTask!.AcademicTerm!.Name,
                CollegeName = sheet.TeachingTask.Course!.College!.Name,
                CourseCode = sheet.TeachingTask.Course.Code,
                CourseName = sheet.TeachingTask.Course.Name,
                sheet.TeachingTask.TaskNumber,
                Items = sheet.Items.OrderBy(item => item.SortOrder).ThenBy(item => item.Id)
                    .Select(item => new { item.Id, item.Name }).ToList()
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (sheet is null) return null;

        var headers = TabularExport.LocalizeHeaders(
            "Term", "OfferingCollege", "CourseCode", "CourseName", "TeachingClass", "StudentNumber", "Name", "AdministrativeClass", "RegularScore").ToList();
        headers.AddRange(sheet.Items.Select(item => item.Name));
        headers.AddRange(TabularExport.LocalizeHeaders(
            "FinalScore", "OverallGrade", "GradePoint", "FinalEvaluation", "ExamStatus", "PublishedAtUtc", "Notes"));
        if (columnsOnly) return new GradeExport(headers, []);

        var records = await db.GradeRecords.AsNoTracking()
            .Where(record => record.GradeSheetId == id)
            .OrderBy(record => record.Student!.StudentNumber)
            .Select(record => new
            {
                record.Student!.StudentNumber,
                record.Student.Name,
                ClassName = record.Student.AdministrativeClass!.Name,
                record.RegularScore,
                ItemScores = record.ItemScores.Select(score => new { score.GradeItemId, score.Score }).ToList(),
                record.FinalScore,
                record.TotalScore,
                record.GradePoint,
                record.Result,
                record.ExamStatus,
                PublishedAt = record.PublishedAt ?? record.GradeSheet!.PublishedAt,
                record.Notes
            })
            .ToListAsync(cancellationToken);
        var rows = records.Select(record =>
        {
            var values = new List<object?>
            {
                sheet.TermName, sheet.CollegeName, sheet.CourseCode, sheet.CourseName, sheet.TaskNumber,
                record.StudentNumber, record.Name, record.ClassName, record.RegularScore
            };
            var scores = record.ItemScores.ToDictionary(score => score.GradeItemId, score => score.Score);
            values.AddRange(sheet.Items.Select(item => (object?)scores.GetValueOrDefault(item.Id)));
            values.AddRange([
                record.FinalScore, record.TotalScore, record.GradePoint, GradeResultName(record.Result),
                GradeExamStatusName(record.ExamStatus), record.PublishedAt, record.Notes
            ]);
            return (IReadOnlyList<object?>)values;
        }).ToList();
        return new GradeExport(headers, rows);
    }

    public async Task<(bool Forbidden, GradeTemplate? File)> TemplateAsync(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await access.AccessibleSheets().AsNoTracking()
            .Include(x => x.Items.OrderBy(i => i.SortOrder))
            .Include(x => x.Records.OrderBy(r => r.Student!.StudentNumber))
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .ThenInclude(x => x!.AdministrativeClass)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return (false, null);
        if (!access.CanEditScores(sheet.TeachingTask!)) return (true, null);

        var itemNames = sheet.Items.Select(i => i.Name).ToList();
        var headers = Headers(itemNames, importing: false);

        var rows = sheet.Records.Select(record =>
        {
            var values = new List<object?>
            {
                record.Student!.StudentNumber,
                record.Student.Name,
                record.Student.AdministrativeClass!.Name,
                record.RegularScore
            };
            foreach (var item in sheet.Items)
            {
                var score = record.ItemScores
                    .FirstOrDefault(s => s.GradeItemId == item.Id)?.Score;
                values.Add(score);
            }
            values.Add(record.FinalScore);
            values.Add(record.ExamStatus == GradeExamStatus.Makeup ? record.TotalScore : null);
            values.Add(GradeResultName(record.Result));
            values.Add(GradeExamStatusName(record.ExamStatus));
            values.Add(record.Notes);
            return (IReadOnlyList<object?>)values;
        }).ToList();

        string Guide(string key) => SharedResourceText.Get($"ExcelImport.Grades.{key}");
        var instructions = new List<string>
        {
            Guide("Identity"), Guide("Scores"), Guide("Total"),
            sheet.EvaluationMethod switch
            {
                GradeEvaluationMethod.PassFail => Guide("PassFail"),
                GradeEvaluationMethod.LetterGrade => Guide("Letters"),
                _ => Guide("Percentage")
            },
            Guide("Status"), Guide("ReadOnly"), Guide("Lab"),
            SharedResourceText.Get("ExcelImport.Grades.Components", itemNames.Count,
                string.Join(SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"), itemNames)),
            Guide("Recalculate")
        };

        var regularColumn = 4;
        var itemColumns = Enumerable.Range(5, sheet.Items.Count).ToArray();
        var finalColumn = regularColumn + itemColumns.Length + 1;
        var totalColumn = finalColumn + 1;
        var statusColumn = totalColumn + 2;
        var weightedColumns = new List<(int Column, decimal Weight)> { (regularColumn, sheet.RegularWeight) };
        weightedColumns.AddRange(sheet.Items.Select((item, index) =>
            (itemColumns[index], item.Weight)));
        weightedColumns.Add((finalColumn, sheet.FinalWeight));
        var requiredColumns = weightedColumns.Where(x => x.Weight > 0).ToArray();
        var scoreColumns = weightedColumns.Select(x => x.Column)
            .Append(totalColumn)
            .ToArray();

        var bytes = ExcelWorkbookHelper.Create(
            Guide("Sheet"), headers, rows, instructions,
            (worksheet, rowNumber) =>
            {
                var componentReferences = requiredColumns
                    .Select(x => $"{ColumnLetter(x.Column)}{rowNumber}")
                    .ToArray();
                var weightedExpression = string.Join("+", requiredColumns.Select(x =>
                    $"{ColumnLetter(x.Column)}{rowNumber}*{x.Weight.ToString("G29", CultureInfo.InvariantCulture)}/100"));
                var statusReference = $"{ColumnLetter(statusColumn)}{rowNumber}";
                var formula =
                    $"=IF(OR({statusReference}=\"{GradeExamStatusName(GradeExamStatus.Absent)}\",{statusReference}=\"{GradeExamStatusName(GradeExamStatus.Exempt)}\",{statusReference}=\"{GradeExamStatusName(GradeExamStatus.Disqualified)}\"),\"\",IF(COUNT({string.Join(",", componentReferences)})={requiredColumns.Length},ROUND({weightedExpression},1),\"\"))";
                var cell = worksheet.Cell(rowNumber, totalColumn);
                if (worksheet.Cell(rowNumber, statusColumn).GetString() != GradeExamStatusName(GradeExamStatus.Makeup))
                    cell.FormulaA1 = formula;
                cell.Style.NumberFormat.Format = "0.0";
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#E8F1FB");

                foreach (var scoreColumn in scoreColumns)
                {
                    var conditionalFormat = worksheet
                        .Range(rowNumber, scoreColumn, rowNumber, scoreColumn)
                        .AddConditionalFormat();
                    var failingScoreFormat = conditionalFormat.WhenLessThan(60);
                    failingScoreFormat.Fill.BackgroundColor =
                        ClosedXML.Excel.XLColor.FromHtml("#FDECEC");
                    failingScoreFormat.Font.FontColor =
                        ClosedXML.Excel.XLColor.FromHtml("#B42318");
                }
            }, validateTemplate: true,
            evaluationOptions: sheet.EvaluationMethod == GradeEvaluationMethod.PassFail
                ? [SharedResourceText.Get("Exports.Values.Pass"), SharedResourceText.Get("Exports.Values.Fail")]
                : sheet.EvaluationMethod == GradeEvaluationMethod.LetterGrade
                    ? ["A", "B", "C", "D", "E"] : null);
        var taskName = sheet.TeachingTask!.Name;
        return (false, new GradeTemplate(bytes,
            DownloadFileName.Document(Guide("File"), ".xlsx", taskName, Guide("Suffix"))));
    }

    private static string ColumnLetter(int column)
    {
        var result = string.Empty;
        while (column > 0)
        {
            column--;
            result = (char)('A' + column % 26) + result;
            column /= 26;
        }
        return result;
    }
}
