using Jiaowu.Api.Infrastructure.Localization;
using System.Globalization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed class OtherExamCommands(AppDbContext db)
{
    private Task<ExamResult> WriteAsync(Func<Task<ExamResult>> change, CancellationToken ct) =>
        ExamTransaction.ExecuteAsync(db, null, change, ct, "OtherExams.Messages.BatchChanged");

    public Task<ExamResult> CreateBatchAsync(CreateOtherExamRequest request, CancellationToken ct) =>
        WriteAsync(async () =>
        {
            var code = Normalize(request.ExamCode)?.ToUpperInvariant();
            var name = Normalize(request.Name);
            if (code is null || name is null) return ExamResult.Invalid(SharedResourceText.Get("OtherExams.Messages.ExamCodeAndNameRequired"));
            var error = ValidateDefinition(request.MetricKind, request.MaxScore, request.LevelOptions);
            if (error is not null) return ExamResult.Invalid(error);
            var definitionConflict = await db.OtherExamBatches.AnyAsync(x =>
                x.ExamCode == code && (x.MetricKind != request.MetricKind || x.MaxScore != request.MaxScore || x.LevelOptions != Normalize(request.LevelOptions)), ct);
            if (definitionConflict) return ExamResult.Conflict(SharedResourceText.Get("OtherExams.Messages.EvaluationSettingsConflict"));
            var batch = new OtherExamBatch { ExamCode = code, Name = name, Organizer = Normalize(request.Organizer), ExamDate = request.ExamDate, MetricKind = request.MetricKind, MaxScore = request.MaxScore, LevelOptions = Normalize(request.LevelOptions) };
            db.OtherExamBatches.Add(batch);
            return ExamResult.Updated(new { batch.Id });
        }, ct);

    public Task<ExamResult> ReplaceResultsAsync(Guid id, ReplaceOtherExamResultsRequest request, CancellationToken ct) =>
        WriteAsync(() => MergeAsync(id, request.Results, null, ct), ct);

    public Task<ExamResult> PublishAsync(Guid id, CancellationToken ct) =>
        WriteAsync(async () =>
        {
            var batch = await db.OtherExamBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (batch is null) return ExamResult.Missing();
            if (!await db.OtherExamResults.AnyAsync(x => x.OtherExamBatchId == id, ct)) return ExamResult.Conflict(SharedResourceText.Get("OtherExams.Messages.NoGradesToPublish"));
            batch.Status = OtherExamBatchStatus.Published;
            batch.PublicationCount++;
            batch.PublishedAt = DateTime.UtcNow;
            return ExamResult.Updated(new { batch.PublicationCount, batch.PublishedAt });
        }, ct);

    public async Task<ExamResult> ImportAsync(Guid id, IFormFile file, CancellationToken ct)
    {
        var batch = await db.OtherExamBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return ExamResult.Missing();
        var keys = OtherExamWorkbook.Keys(batch.MetricKind);
        var headers = keys.Select(key => SharedResourceText.GetDefault($"Exports.Columns.{key}")).ToArray();
        IReadOnlyList<ExcelRow> rows;
        try { rows = await ExcelWorkbookHelper.ReadAsync(file, headers, ct, localizedHeaderKeys: keys); }
        catch (InvalidDataException ex) { return ExamResult.Invalid(ex.Message); }
        if (rows.Count == 0) return ExamResult.Invalid(SharedResourceText.Get("Grades.Errors.TheExcelFileContainsNoGradesToImport"));
        var inputs = new List<OtherExamResultRequest>();
        var errors = new List<string>();
        foreach (var row in rows)
        {
            var number = row[headers[0]].Trim();
            if (number.Length == 0) { errors.Add(SharedResourceText.Get("ExcelImport.Row.StudentNumberRequired", row.RowNumber)); continue; }
            var score = batch.MetricKind == OtherExamMetricKind.Score ? ParseScore(row, headers[1], batch, errors) : null;
            var level = batch.MetricKind == OtherExamMetricKind.Level ? Normalize(row[headers[1]]) : null;
            var passed = batch.MetricKind == OtherExamMetricKind.PassFail ? ParsePass(row[headers[1]], row.RowNumber, errors) : null;
            inputs.Add(new OtherExamResultRequest(number, score, level, passed, Normalize(row[headers[2]])));
        }
        if (errors.Count > 0) return new ExamResult(ExamStatus.Invalid, errors);
        return await WriteAsync(() => MergeAsync(id, inputs, batch, ct), ct);
    }

    private async Task<ExamResult> MergeAsync(Guid id, IReadOnlyList<OtherExamResultRequest> inputs,
        OtherExamBatch? template, CancellationToken ct)
    {
        var batch = await db.OtherExamBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return ExamResult.Missing();
        if (template is not null && (template.MetricKind != batch.MetricKind ||
            template.MaxScore != batch.MaxScore || template.LevelOptions != batch.LevelOptions))
            return ExamResult.Conflict(SharedResourceText.Get("OtherExams.Messages.BatchChanged"));
        if (inputs.Any(x => string.IsNullOrWhiteSpace(x?.StudentNumber)))
            return ExamResult.Invalid(SharedResourceText.Get("OtherExams.Messages.StudentNumberRequired"));
        var numbers = inputs.Select(x => x.StudentNumber.Trim()).ToList();
        if (numbers.Count != numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count()) return ExamResult.Invalid(SharedResourceText.Get("OtherExams.Messages.DuplicateStudentInImport"));
        var studentRows = await db.Students.AsNoTracking().Where(x => numbers.Contains(x.StudentNumber))
            .Select(x => new { x.Id, x.StudentNumber }).ToListAsync(ct);
        var students = studentRows.ToDictionary(x => x.StudentNumber, StringComparer.OrdinalIgnoreCase);
        if (students.Count != numbers.Count) return ExamResult.Invalid(SharedResourceText.Get("OtherExams.Messages.UnknownStudentNumbers"));
        foreach (var item in inputs)
        {
            var error = ValidateResult(batch, item.Score, item.Level, item.IsPassed, item.Notes);
            if (error is not null) return ExamResult.Invalid(error);
        }

        var ids = students.Values.Select(x => x.Id).ToArray();
        var existing = await db.OtherExamResults.Where(x => x.OtherExamBatchId == id && ids.Contains(x.StudentId))
            .ToDictionaryAsync(x => x.StudentId, ct);
        var newStudentIds = students.Values.Where(x => !existing.ContainsKey(x.Id)).Select(x => x.Id).ToList();
        var beforeCount = await db.OtherExamResults.AsNoTracking()
            .Where(x => x.OtherExamBatchId != batch.Id && newStudentIds.Contains(x.StudentId) &&
                (x.OtherExamBatch!.ExamCode == batch.ExamCode || (x.OtherExamBatch.ExamCode == null && batch.ExamCode == null && x.OtherExamBatch.Name == batch.Name)) &&
                (x.OtherExamBatch.ExamDate < batch.ExamDate || (x.OtherExamBatch.ExamDate == batch.ExamDate && x.OtherExamBatch.CreatedAt < batch.CreatedAt)))
            .GroupBy(x => x.StudentId).Select(x => new { StudentId = x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.StudentId, x => x.Count, ct);

        foreach (var item in inputs)
        {
            var student = students[item.StudentNumber.Trim()];
            if (existing.TryGetValue(student.Id, out var result))
            {
                result.Score = item.Score;
                result.Level = Normalize(item.Level);
                result.IsPassed = item.IsPassed;
                result.Notes = Normalize(item.Notes);
                continue;
            }
            db.OtherExamResults.Add(new OtherExamResult
            {
                OtherExamBatchId = batch.Id, StudentId = student.Id,
                AttemptNumber = beforeCount.GetValueOrDefault(student.Id) + 1,
                Score = item.Score, Level = Normalize(item.Level), IsPassed = item.IsPassed, Notes = Normalize(item.Notes)
            });
        }
        return template is null
            ? ExamResult.Updated(new { updated = inputs.Count })
            : ExamResult.Updated(new { imported = inputs.Count });
    }

    private static decimal? ParseScore(ExcelRow row, string header, OtherExamBatch batch, List<string> errors)
    {
        if (decimal.TryParse(row[header], NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value >= 0 && value <= batch.MaxScore) return value;
        errors.Add(SharedResourceText.Get("OtherExams.Import.ScoreOutOfRange", row.RowNumber, batch.MaxScore)); return null;
    }
    private static bool? ParsePass(string value, int row, List<string> errors)
    {
        if (value.Equals("Pass", StringComparison.OrdinalIgnoreCase) || value is "合格" or "是" or "通过" or "true" or "True") return true;
        if (value.Equals("Fail", StringComparison.OrdinalIgnoreCase) || value is "不合格" or "否" or "未通过" or "false" or "False") return false;
        errors.Add(SharedResourceText.Get("OtherExams.Import.InvalidPassFail", row)); return null;
    }
    private static string? ValidateDefinition(OtherExamMetricKind kind, decimal? max, string? levels) => kind switch
    {
        _ when !Enum.IsDefined(kind) => SharedResourceText.Get("OtherExams.Messages.InvalidMetric"),
        OtherExamMetricKind.Score when !max.HasValue || max <= 0 => SharedResourceText.Get("OtherExams.Messages.MaximumRequired"),
        OtherExamMetricKind.Level when string.IsNullOrWhiteSpace(levels) => SharedResourceText.Get("OtherExams.Messages.OptionsRequired"),
        _ => null
    };
    private static string? ValidateResult(OtherExamBatch b, decimal? score, string? level, bool? pass, string? notes)
    {
        if (Normalize(notes)?.Length > 500) return SharedResourceText.Get("OtherExams.Messages.NotesLength");
        return b.MetricKind switch
        {
            OtherExamMetricKind.Score when !score.HasValue || score < 0 || score > b.MaxScore => SharedResourceText.Get("OtherExams.Messages.ScoreRange"),
            OtherExamMetricKind.Score when decimal.Round(score.Value, 2) != score.Value => SharedResourceText.Get("OtherExams.Messages.ScorePrecision"),
            OtherExamMetricKind.Level when string.IsNullOrWhiteSpace(level) => SharedResourceText.Get("OtherExams.Messages.LevelRequired"),
            OtherExamMetricKind.Level when Normalize(level)!.Length > 50 => SharedResourceText.Get("OtherExams.Messages.LevelLength"),
            OtherExamMetricKind.Level when !(b.LevelOptions ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Contains(Normalize(level)!, StringComparer.Ordinal) => SharedResourceText.Get("OtherExams.Messages.UnknownLevel"),
            OtherExamMetricKind.PassFail when !pass.HasValue => SharedResourceText.Get("OtherExams.Messages.PassRequired"),
            _ => null
        };
    }
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
