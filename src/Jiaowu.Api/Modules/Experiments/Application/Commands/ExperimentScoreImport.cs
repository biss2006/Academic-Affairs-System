using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using static Jiaowu.Api.Modules.Experiments.Application.ExperimentScoreWorkbook;
using static Jiaowu.Api.Modules.Experiments.Domain.ExperimentScoreRules;

namespace Jiaowu.Api.Modules.Experiments.Application.Commands;

internal sealed class ExperimentScoreImport(AppDbContext db, ExperimentScoreAccess access)
{
    public async Task<ExperimentResult> ImportRecords(
        Guid id,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        var sheet = await access.Scope.ScopedSheets().AsNoTracking()
            .Include(x => x.Items)
            .Include(x => x.ExperimentProject).ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Teachers).ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (sheet is null) return ExperimentResult.Missing();
        if (!access.CanEdit(sheet.ExperimentProject!.TeachingTask!)) return ExperimentResult.Forbidden();
        if (sheet.Status is not (ExperimentGradeSheetStatus.Draft or ExperimentGradeSheetStatus.Returned))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Import.DraftOrReturnedOnly"));

        var headers = TabularExport.DefaultHeaders(HeaderKeys);
        var required = headers.Take(6).Append(headers[7]).Concat(sheet.Items.Select(item => item.Name)).ToArray();
        IReadOnlyList<ExcelRow> rows;
        try
        {
            rows = await ExcelWorkbookHelper.ReadAsync(file, required, cancellationToken,
                preserveTime: true, localizedHeaderKeys: HeaderKeys);
        }
        catch (InvalidDataException exception)
        {
            return ExperimentResult.Invalid(exception.Message);
        }
        if (rows.Count == 0) return ExperimentResult.Invalid(SharedResourceText.Get("ExperimentGrades.Import.NoData"));

        return await ExperimentTransaction.ExecuteAsync(db, () => ApplyAsync(sheet, rows, cancellationToken), cancellationToken);
    }

    private async Task<ExperimentResult> ApplyAsync(
        ExperimentGradeSheet template, IReadOnlyList<ExcelRow> rows, CancellationToken cancellationToken)
    {
        var sheet = await access.LoadEditableSheetAsync(template.Id, cancellationToken);
        if (sheet is null) return ExperimentResult.Missing();
        if (!access.CanEdit(sheet.ExperimentProject!.TeachingTask!)) return ExperimentResult.Forbidden();
        if (sheet.Status is not (ExperimentGradeSheetStatus.Draft or ExperimentGradeSheetStatus.Returned))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Import.DraftOrReturnedOnly"));

        if (sheet.ContributionWeight != template.ContributionWeight || sheet.PassScore != template.PassScore ||
            !sheet.Items.OrderBy(x => x.SortOrder).Select(x => (x.Id, x.Name, x.Weight, x.Kind))
                .SequenceEqual(template.Items.OrderBy(x => x.SortOrder).Select(x => (x.Id, x.Name, x.Weight, x.Kind))))
            return ExperimentResult.Conflict(SharedResourceText.Get("ExperimentGrades.Import.RubricChanged"));

        // The workbook reader maps both supported languages to the original column names.
        var records = sheet.Records.ToDictionary(record => record.Student!.StudentNumber,
            StringComparer.OrdinalIgnoreCase);
        var items = sheet.Items.OrderBy(item => item.SortOrder).ToList();
        // The reader uses one header map for every row, including legacy templates without comments.
        var commentHeaders = items.Select(item => CommentHeader(rows[0], item.Name)).ToArray();
        var errors = new List<string>();
        var updated = 0;
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var studentNumber = row["学号"];
            if (string.IsNullOrWhiteSpace(studentNumber))
            {
                errors.Add(SharedResourceText.Get("ExperimentGrades.Import.Row.StudentNumberRequired", row.RowNumber));
                continue;
            }
            if (!records.TryGetValue(studentNumber, out var record))
            {
                errors.Add(SharedResourceText.Get("ExperimentGrades.Import.Row.StudentNotInSheet", row.RowNumber, studentNumber));
                continue;
            }
            if (!TryParseParticipationStatus(row, out var participationStatus))
            {
                errors.Add(SharedResourceText.Get("ExperimentGrades.Import.Row.ParticipationStatusInvalid", row.RowNumber));
                continue;
            }
            if (!TryParseYesNo(row["安全违规"], out var safetyViolation))
            {
                errors.Add(SharedResourceText.Get("ExperimentGrades.Import.Row.SafetyViolationInvalid", row.RowNumber));
                continue;
            }
            if (!int.TryParse(row["实验次数"], out var attemptNumber) || attemptNumber is < 1 or > 20)
            {
                errors.Add(SharedResourceText.Get("ExperimentGrades.Import.Row.AttemptCountInvalid", row.RowNumber));
                continue;
            }
            var previousErrorCount = errors.Count;
            var scores = new List<decimal?>();
            foreach (var item in items)
            {
                var score = ParseOptionalDecimal(row, item.Name, 0, 100, errors);
                if (errors.Count > previousErrorCount) break;
                scores.Add(score);
            }
            if (scores.Count != items.Count) continue;

            DateTime? submittedAt = null;
            if (row.Values.ContainsKey("提交时间") && !string.IsNullOrWhiteSpace(row["提交时间"]))
            {
                if (!DateTime.TryParse(row["提交时间"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedTime))
                {
                    errors.Add(SharedResourceText.Get("ExperimentGrades.Import.Row.SubmissionTimeInvalid", row.RowNumber));
                    continue;
                }
                submittedAt = parsedTime;
            }
            var isLate = record.IsLate;
            if (row.Values.ContainsKey("迟交") && !TryParseYesNo(row["迟交"], out isLate))
            {
                errors.Add(SharedResourceText.Get("ExperimentGrades.Import.Row.LateFlagInvalid", row.RowNumber));
                continue;
            }
            if (row["提交物或报告地址"].Length > 500 || row["教师评语"].Length > 500 ||
                commentHeaders.Any(header => header is not null && row[header].Length > 300))
            {
                errors.Add(SharedResourceText.Get("ExperimentGrades.Import.Row.CommentsTooLong", row.RowNumber));
                continue;
            }

            record.ParticipationStatus = participationStatus;
            record.SafetyViolation = safetyViolation;
            record.AttemptNumber = attemptNumber;
            record.TeacherComment = Normalize(row["教师评语"]);
            if (row.Values.ContainsKey("提交物或报告地址")) record.SubmissionReference = Normalize(row["提交物或报告地址"]);
            if (row.Values.ContainsKey("提交时间")) record.SubmittedAt = submittedAt;
            record.IsLate = isLate;
            var scoreMap = record.ItemScores.ToDictionary(score => score.ExperimentGradeItemId);
            for (var index = 0; index < items.Count; index++)
            {
                scoreMap[items[index].Id].Score = scores[index];
                var commentHeader = commentHeaders[index];
                if (commentHeader is not null) scoreMap[items[index].Id].Comment = Normalize(row[commentHeader]);
            }
            Recalculate(sheet, record);
            updated++;
        }
        if (errors.Count > 0) return new ExperimentResult(ExperimentStatus.Invalid, errors);
        return ExperimentResult.Found(new { Updated = updated, Total = rows.Count });
    }

    private static bool TryParseParticipationStatus(ExcelRow row, out ExperimentParticipationStatus status)
    {
        foreach (var candidate in Enum.GetValues<ExperimentParticipationStatus>())
        {
            if (!SharedResourceText.MatchesTranslation(row["参与状态"], $"ExcelImport.LabGrades.Status.{candidate}")) continue;
            status = candidate;
            return true;
        }
        status = default;
        return false;
    }

    private static bool TryParseYesNo(string value, out bool result)
    {
        result = SharedResourceText.MatchesTranslation(value, "Exports.Values.Yes");
        return result || SharedResourceText.MatchesTranslation(value, "Exports.Values.No");
    }

    private static decimal? ParseOptionalDecimal(
        ExcelRow row,
        string header,
        decimal minimum,
        decimal maximum,
        List<string> errors)
    {
        var value = row[header];
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (decimal.TryParse(value, NumberStyles.Number,
                CultureInfo.InvariantCulture, out var result) &&
            result >= minimum && result <= maximum)
            return result;
        errors.Add(SharedResourceText.Get("ExperimentGrades.Import.Row.NumberInvalid", row.RowNumber, header, minimum, maximum));
        return null;
    }
}
