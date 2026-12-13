using System.Globalization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Grades.Application.GradeWorkbook;
using static Jiaowu.Api.Modules.Grades.Domain.GradeRecordRules;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal sealed record GradeImportResult(
    GradeEntryResult? Failure = null, IReadOnlyList<string>? Errors = null, int Updated = 0, int Total = 0);

internal sealed class GradeImportCommand(AppDbContext db, GradeSheetAccess access)
{
    public async Task<GradeImportResult> ExecuteAsync(Guid id, IFormFile file, CancellationToken cancellationToken)
    {
        var sheet = await access.AccessibleSheets()
            .Include(x => x.Items.OrderBy(i => i.SortOrder))
            .Include(x => x.Records)
            .ThenInclude(x => x.ItemScores)
            .Include(x => x.Records)
            .ThenInclude(x => x.ScoreSubmissions)
            .Include(x => x.Records)
            .ThenInclude(x => x.Student)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return new GradeImportResult(Failure: GradeEntryResult.NotFound);
        if (!access.CanEditScores(sheet.TeachingTask!)) return new GradeImportResult(Failure: GradeEntryResult.Forbidden);
        if (sheet.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned))
            return new GradeImportResult(Failure: GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.GradesCanOnlyBeImportedIntoDraftOrReturnedGradeSheets")));
        var headers = Headers(sheet.Items.Select(item => item.Name), importing: true);

        IReadOnlyList<ExcelRow> rows;
        try
        {
            rows = await ExcelWorkbookHelper.ReadAsync(file, headers, cancellationToken,
                localizedHeaderKeys: HeaderKeys);
        }
        catch (InvalidDataException exception)
        {
            return new GradeImportResult(Failure: GradeEntryResult.Invalid(exception.Message));
        }

        if (rows.Count == 0)
            return new GradeImportResult(Failure: GradeEntryResult.Invalid(SharedResourceText.Get("Grades.Errors.TheExcelFileContainsNoGradesToImport")));

        var studentMap = sheet.Records.ToDictionary(
            x => x.Student!.StudentNumber,
            StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        var firstRowsByStudent = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var pending = new List<ImportedGrade>();

        // ExcelWorkbookHelper resolves both languages to the original Chinese column names.
        foreach (var row in rows)
        {
            var studentNumber = row["学号"]?.Trim();
            if (string.IsNullOrWhiteSpace(studentNumber))
            {
                errors.Add(SharedResourceText.Get("Grades.Messages.Import.StudentNumberRequired", row.RowNumber));
                continue;
            }
            if (!studentMap.TryGetValue(studentNumber, out var record))
            {
                errors.Add(SharedResourceText.Get("Grades.Messages.Import.StudentNotOnSheet", row.RowNumber, studentNumber));
                continue;
            }
            if (!firstRowsByStudent.TryAdd(studentNumber, row.RowNumber))
            {
                var firstRow = firstRowsByStudent[studentNumber];
                errors.Add(SharedResourceText.Get("Grades.Messages.Import.DuplicateStudent", row.RowNumber, studentNumber, firstRow));
                continue;
            }
            var examStatusText = row["考试状态"];
            var examStatus = ParseExamStatus(examStatusText);
            if (record.ExamStatus == GradeExamStatus.Disqualified)
            {
                if (examStatus != GradeExamStatus.Disqualified)
                    errors.Add(SharedResourceText.Get("Grades.Messages.Import.StudentDisqualified", row.RowNumber));
                continue;
            }
            if (record.ExamStatus == GradeExamStatus.Makeup || examStatus == GradeExamStatus.Makeup)
            {
                if (record.ExamStatus != GradeExamStatus.Makeup || examStatus != GradeExamStatus.Makeup)
                    errors.Add(SharedResourceText.Get("Grades.Messages.Import.ManageMakeupInMakeupExams", row.RowNumber));
                continue;
            }

            var errorCountBeforeRow = errors.Count;
            var regularScore = ParseOptionalDecimal(row, "平时成绩", 0, 100, errors, "Exports.Columns.RegularScore");
            var finalScore = ParseOptionalDecimal(row, "期末成绩", 0, 100, errors, "Exports.Columns.FinalScore");

            var currentItemScores = record.ItemScores.ToDictionary(score => score.GradeItemId);
            var itemScores = new List<(GradeItemScore Existing, decimal? Score)>();
            foreach (var item in sheet.Items)
            {
                var score = ParseOptionalDecimal(row, item.Name, 0, 100, errors);
                currentItemScores.TryGetValue(item.Id, out var existing);
                if (item.SourceType == GradeItemSourceType.ExperimentSummary)
                {
                    if (score.HasValue && score != existing?.Score)
                        errors.Add(SharedResourceText.Get("Grades.Messages.Import.LabSnapshotPreserveValue", row.RowNumber, item.Name));
                    continue;
                }
                if (existing is not null) itemScores.Add((existing, score));
            }

            if (examStatus == GradeExamStatus.Disqualified) examStatus = null;
            if (examStatus is null)
                errors.Add(SharedResourceText.Get("Grades.Messages.Import.InvalidExamStatus", row.RowNumber, examStatusText));

            var result = ParseGradeResult(
                row["最终评价"], sheet.EvaluationMethod, row.RowNumber, errors);
            if (examStatus is null || errors.Count != errorCountBeforeRow) continue;
            var notes = Normalize(row["备注"]);

            if ((HasSubmission(record, GradeScoreComponentType.RegularScore) &&
                 record.RegularScore != regularScore) ||
                (HasSubmission(record, GradeScoreComponentType.FinalScore) &&
                 record.FinalScore != finalScore) ||
                (HasSubmission(record, GradeScoreComponentType.FinalEvaluation) &&
                 record.Result != result) ||
                (record.ScoreSubmissions.Count != 0 && record.ExamStatus != examStatus) ||
                (record.ScoreSubmissions.Any(submission =>
                    submission.GradeSubmissionBatchId.HasValue) && record.Notes != notes) ||
                itemScores.Any(itemScore =>
                    HasSubmission(
                        record,
                        GradeScoreComponentType.GradeItemScore,
                        itemScore.Existing.GradeItemId) &&
                    itemScore.Existing.Score != itemScore.Score))
            {
                errors.Add(SharedResourceText.Get("Grades.Messages.Import.CannotOverwritePublished", row.RowNumber));
                continue;
            }

            pending.Add(new ImportedGrade(record, regularScore, finalScore, examStatus.Value, result, notes, itemScores));
        }

        if (errors.Count > 0)
            return new GradeImportResult(Errors: errors);

        foreach (var change in pending)
        {
            var record = change.Record;
            record.RegularScore = change.Regular;
            record.FinalScore = change.Final;
            record.ExamStatus = change.Status;
            record.Result = change.Result;
            record.Notes = change.Notes;
            foreach (var (existing, score) in change.Items)
                existing.Score = score;
            Recalculate(sheet, record);
        }
        await db.SaveChangesAsync(cancellationToken);
        return new GradeImportResult(Updated: pending.Count, Total: rows.Count);
    }

    private sealed record ImportedGrade(
        GradeRecord Record, decimal? Regular, decimal? Final, GradeExamStatus Status, GradeResult? Result,
        string? Notes, List<(GradeItemScore Existing, decimal? Score)> Items);

    private static decimal? ParseOptionalDecimal(
        ExcelRow row,
        string header,
        decimal minimum,
        decimal maximum,
        List<string> errors,
        string? headerKey = null)
    {
        var value = row[header];
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (decimal.TryParse(
                value,
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var result) &&
            result >= minimum &&
            result <= maximum)
            return result;
        var label = headerKey is null ? header : SharedResourceText.Get(headerKey);
        errors.Add(SharedResourceText.Get("Grades.Messages.Import.NumericRange", row.RowNumber, label, minimum, maximum));
        return null;
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static GradeResult? ParseGradeResult(
        string? value,
        GradeEvaluationMethod method,
        int row,
        List<string> errors)
    {
        value = value?.Trim();
        if (method == GradeEvaluationMethod.Percentage)
            return null;
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (method == GradeEvaluationMethod.PassFail)
        {
            if (value == "通过" || Matches(value, "Exports.Values.Pass")) return GradeResult.Pass;
            if (value == "未通过" || Matches(value, "Exports.Values.Fail")) return GradeResult.Fail;
            errors.Add(SharedResourceText.Get("Grades.Messages.Import.InvalidPassFail", row));
            return null;
        }
        if (Enum.TryParse<GradeResult>(value, true, out var result) &&
            result is >= GradeResult.A and <= GradeResult.E)
            return result;
        errors.Add(SharedResourceText.Get("Grades.Messages.Import.InvalidLetterGrade", row));
        return null;
    }
}
