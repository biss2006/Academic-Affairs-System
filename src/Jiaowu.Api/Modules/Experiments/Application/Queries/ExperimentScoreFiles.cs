using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using System.Globalization;
using static Jiaowu.Api.Modules.Experiments.Application.ExperimentScoreWorkbook;

namespace Jiaowu.Api.Modules.Experiments.Application.Queries;

internal sealed record ScoreFile(byte[] Bytes, string Name);
internal sealed record ScoreTable(string Title, string[] Headers, IReadOnlyList<IReadOnlyList<object?>> Rows,
    string? Columns, string? Format);

internal sealed class ExperimentScoreFiles(AppDbContext db, ExperimentScoreAccess access)
{
    public async Task<ExperimentResult> ExportTeachingTaskScores(
        Guid teachingTaskId,
        CancellationToken cancellationToken, bool columnsOnly = false, string? columns = null, string? format = null)
    {
        var sheets = await access.Scope.ScopedSheets()
            .Where(sheet =>
                sheet.ExperimentProject!.TeachingTaskId == teachingTaskId)
            .Include(sheet => sheet.Records)
            .ThenInclude(record => record.Student)
            .ThenInclude(student => student!.AdministrativeClass)
            .Include(sheet => sheet.ExperimentProject)
            .ThenInclude(project => project!.TeachingTask)
            .ThenInclude(task => task!.AcademicTerm)
            .Include(sheet => sheet.ExperimentProject)
            .ThenInclude(project => project!.TeachingTask)
            .ThenInclude(task => task!.Course)
            .ThenInclude(course => course!.College)
            .AsSplitQuery()
            .AsNoTracking()
            .OrderBy(sheet => sheet.ExperimentProject!.Code)
            .ThenBy(sheet => sheet.Id)
            .ToListAsync(cancellationToken);
        if (sheets.Count == 0)
            return ExperimentResult.Missing();

        var task = sheets[0].ExperimentProject!.TeachingTask!;
        var course = task.Course!;
        var headers = TabularExport.LocalizeHeaders(
            "Term", "OfferingCollege", "CourseCode", "CourseName", "TeachingClass", "StudentNumber", "Name", "AdministrativeClass").ToList();
        headers.AddRange(sheets.Select(sheet =>
            SharedResourceText.Get("Exports.Columns.LabProject", sheet.ExperimentProject!.Code, sheet.ExperimentProject.Name, SheetStatusLabel(sheet.Status))));
        headers.Add(SharedResourceText.Get("Exports.Columns.AggregateLabScore"));
        if (columnsOnly) return ExperimentResult.Found(headers);

        var students = sheets
            .SelectMany(sheet => sheet.Records)
            .Select(record => record.Student!)
            .GroupBy(student => student.Id)
            .Select(group => group.First())
            .OrderBy(student => student.StudentNumber)
            .ToList();
        var aggregate = await ExperimentGradeAggregationService.CalculateAsync(
            db,
            teachingTaskId,
            students.Select(student => student.Id).ToArray(),
            cancellationToken);
        var recordsBySheet = sheets.Select(sheet => sheet.Records.ToLookup(record => record.StudentId)).ToArray();
        var rows = students.Select(student =>
        {
            var values = new List<object?>
            {
                task.AcademicTerm!.Name,
                course.College!.Name,
                course.Code,
                course.Name,
                task.TaskNumber,
                student.StudentNumber,
                student.Name,
                student.AdministrativeClass!.Name
            };
            values.AddRange(recordsBySheet.Select(records => (object?)records[student.Id]
                .FirstOrDefault()
                ?.TotalScore));
            values.Add(aggregate.Scores.GetValueOrDefault(student.Id));
            return (IReadOnlyList<object?>)values;
        }).ToList();
        if (columns is not null || format is not null)
            return ExperimentResult.Found(new ScoreTable( SharedResourceText.Get("Exports.Sheets.ExperimentGrades"), headers.ToArray(), rows, columns, format));
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.Sheets.ExperimentGrades"), headers, rows);
        return ExperimentResult.Found(new ScoreFile(bytes,
            DownloadFileName.Export(
                SharedResourceText.Get("Exports.Sheets.ExperimentGrades"),
                ".xlsx",
                course.Code,
                task.TaskNumber)));
    }

    public async Task<ExperimentResult> DownloadTemplate(
        Guid id,
        CancellationToken cancellationToken)
    {
        var sheet = await access.LoadEditableSheetAsync(id, cancellationToken);
        if (sheet is null) return ExperimentResult.Missing();
        if (!access.CanEdit(sheet.ExperimentProject!.TeachingTask!)) return ExperimentResult.Forbidden();

        var headers = ExperimentImportHeaders(sheet.Items);
        var rows = sheet.Records
            .OrderBy(record => record.Student!.StudentNumber)
            .Select(record =>
            {
                var values = new List<object?>
                {
                    record.Student!.StudentNumber,
                    record.Student.Name,
                    record.Student.AdministrativeClass!.Name,
                    ParticipationLabel(record.ParticipationStatus)
                };
                foreach (var item in sheet.Items.OrderBy(item => item.SortOrder))
                    values.Add(record.ItemScores.FirstOrDefault(score =>
                        score.ExperimentGradeItemId == item.Id)?.Score);
                values.Add(Flag(record.SafetyViolation));
                values.Add(record.AttemptNumber);
                values.Add(null);
                values.Add(record.TeacherComment);
                values.Add(record.SubmissionReference);
                values.Add(record.SubmittedAt?.ToString("yyyy-MM-dd HH:mm:ss"));
                values.Add(Flag(record.IsLate));
                foreach (var item in sheet.Items.OrderBy(item => item.SortOrder))
                    values.Add(record.ItemScores.FirstOrDefault(score =>
                        score.ExperimentGradeItemId == item.Id)?.Comment);
                return (IReadOnlyList<object?>)values;
            })
            .ToList();
        var itemCount = sheet.Items.Count;
        var totalColumn = 7 + itemCount;
        var scoreColumns = Enumerable.Range(5, itemCount).Append(totalColumn);
        var instructions = new List<string>
        {
            SharedResourceText.Get("ExcelImport.LabGrades.Identity"),
            SharedResourceText.Get("ExcelImport.LabGrades.Participation"),
            SharedResourceText.Get("ExcelImport.LabGrades.Scores"),
            SharedResourceText.Get("ExcelImport.LabGrades.Safety"),
            SharedResourceText.Get("ExcelImport.LabGrades.Total"),
            SharedResourceText.Get("ExcelImport.LabGrades.Submission"),
            SharedResourceText.Get("ExcelImport.LabGrades.Comments"),
            SharedResourceText.Get("ExcelImport.LabGrades.Items", itemCount,
                string.Join(SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"),
                    sheet.Items.OrderBy(item => item.SortOrder).Select(item => item.Name)))
        };
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.Get("ExcelImport.LabGrades.Sheet"), headers, rows, instructions,
            (worksheet, rowNumber) =>
            {
                var itemReferences = Enumerable.Range(5, itemCount)
                    .Select(column => $"{ColumnLetter(column)}{rowNumber}")
                    .ToArray();
                var weightedExpression = string.Join("+", sheet.Items
                    .OrderBy(item => item.SortOrder)
                    .Select((item, index) =>
                        $"{ColumnLetter(index + 5)}{rowNumber}*{item.Weight.ToString(CultureInfo.InvariantCulture)}/100"));
                var statusReference = $"D{rowNumber}";
                var safetyReference = $"{ColumnLetter(5 + itemCount)}{rowNumber}";
                worksheet.Cell(rowNumber, totalColumn).FormulaA1 =
                    $"=IF(OR({statusReference}=\"{ParticipationLabel(ExperimentParticipationStatus.Absent)}\",{safetyReference}=\"{Flag(true)}\"),0,IF(OR({statusReference}=\"{ParticipationLabel(ExperimentParticipationStatus.Pending)}\",{statusReference}=\"{ParticipationLabel(ExperimentParticipationStatus.Excused)}\",{statusReference}=\"{ParticipationLabel(ExperimentParticipationStatus.Exempt)}\"),\"\",IF(COUNT({string.Join(",", itemReferences)})={itemCount},ROUND({weightedExpression},1),\"\")))";
                var totalCell = worksheet.Cell(rowNumber, totalColumn);
                totalCell.Style.NumberFormat.Format = "0.0";
                totalCell.Style.Font.Bold = true;
                totalCell.Style.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#E8F1FB");
                foreach (var column in scoreColumns)
                {
                    var format = worksheet.Range(rowNumber, column, rowNumber, column)
                        .AddConditionalFormat().WhenLessThan(60);
                    format.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#FDECEC");
                    format.Font.FontColor = ClosedXML.Excel.XLColor.FromHtml("#B42318");
                }
            }, validateTemplate: true);
        var project = sheet.ExperimentProject!;
        var task = project.TeachingTask!;
        var course = await db.Courses.AsNoTracking()
            .Where(item => item.Id == task.CourseId)
            .Select(item => new { item.Code, item.Name })
            .FirstOrDefaultAsync(cancellationToken);
        return ExperimentResult.Found(new ScoreFile(bytes,
            DownloadFileName.Document(SharedResourceText.Get("ExcelImport.LabGrades.Title"), ".xlsx",
                course?.Code,
                course?.Name,
                task.TaskNumber,
                task.Name,
                project.Code,
                project.Name,
                SharedResourceText.Get("ExcelImport.Grades.Suffix"))));
    }

    private static string SheetStatusLabel(ExperimentGradeSheetStatus status) =>
        status switch
        {
            ExperimentGradeSheetStatus.Draft => SharedResourceText.Get("Exports.Values.LabGradeStatus.Draft"),
            ExperimentGradeSheetStatus.Submitted => SharedResourceText.Get("Exports.Values.LabGradeStatus.Submitted"),
            ExperimentGradeSheetStatus.Approved => SharedResourceText.Get("Exports.Values.LabGradeStatus.Approved"),
            ExperimentGradeSheetStatus.Published => SharedResourceText.Get("Exports.Values.LabGradeStatus.Published"),
            ExperimentGradeSheetStatus.Returned => SharedResourceText.Get("Exports.Values.LabGradeStatus.Returned"),
            _ => status.ToString()
        };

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
