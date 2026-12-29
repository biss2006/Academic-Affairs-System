using System.Globalization;
using Jiaowu.Api.Infrastructure.Excel;
using static Jiaowu.Api.Modules.PhysicalFitness.Domain.FitnessRules;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.PhysicalFitness.Contracts;
using static Jiaowu.Api.Modules.PhysicalFitness.Application.FitnessResult;

namespace Jiaowu.Api.Modules.PhysicalFitness.Application.Commands;

internal sealed class RecordCommands(AppDbContext db, ICurrentUserDataScope scope)
{
    public async Task<FitnessResult> UpsertRecords(Guid id, UpsertPhysicalTestRecordsRequest request, CancellationToken ct)
    {
        var batch = await db.PhysicalTestBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        if (request.Records.Count == 0) return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.RecordRequired"));
        if (request.Records.Count > 2000) return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.RecordBatchTooLarge"));
        var error = await UpsertRecordsAsync(batch, request.Records, ct);
        return error ?? new Data(new { updated = request.Records.Count });
    }

    public async Task<FitnessResult> DeleteRecord(Guid recordId, CancellationToken ct)
    {
        var record = await db.PhysicalTestRecords.FirstOrDefaultAsync(x => x.Id == recordId, ct);
        if (record is null) return new Missing();
        var batch = await db.PhysicalTestBatches.FindAsync([record.PhysicalTestBatchId], ct);
        if (batch is null) return new Missing();
        db.PhysicalTestRecords.Remove(record);
        batch.Status = PhysicalTestBatchStatus.Draft;
        await db.SaveChangesAsync(ct);
        return new Deleted();
    }

    public async Task<FitnessResult> Import(Guid id, IFormFile file, CancellationToken ct)
    {
        var batch = await db.PhysicalTestBatches.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        IReadOnlyList<ExcelRow> rows;
        try { rows = await ExcelWorkbookHelper.ReadAsync(file, FitnessWorkbook.ImportHeaders, ct); }
        catch (InvalidDataException exception) { return new Invalid(exception.Message); }
        if (rows.Count == 0) return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.NoImportData"));
        var errors = new List<string>();
        var records = new List<PhysicalTestRecordRequest>();
        foreach (var row in rows)
        {
            var status = ParseStatus(row["状态"], row.RowNumber, errors);
            var gradeLevel = ParseOptionalInt(row["年级"], "年级", row.RowNumber, errors);
            records.Add(new PhysicalTestRecordRequest(
                row["学号"], status, gradeLevel,
                ParseOptionalDecimal(row["身高(cm)"], "身高", row.RowNumber, errors),
                ParseOptionalDecimal(row["体重(kg)"], "体重", row.RowNumber, errors),
                ParseOptionalDecimal(row["肺活量(ml)"], "肺活量", row.RowNumber, errors),
                ParseOptionalDecimal(row["50米跑(秒)"], "50 米跑", row.RowNumber, errors),
                ParseOptionalDecimal(row["坐位体前屈(cm)"], "坐位体前屈", row.RowNumber, errors),
                ParseOptionalDecimal(row["立定跳远(cm)"], "立定跳远", row.RowNumber, errors),
                ParseOptionalDecimal(row["引体向上/仰卧起坐(次)"], "力量项目", row.RowNumber, errors),
                ParseOptionalDecimal(row["1000米/800米跑(秒)"], "耐力跑", row.RowNumber, errors),
                Normalize(row["特殊情况原因"]), Normalize(row["备注"])));
        }
        if (errors.Count > 0) return new InvalidFile(errors);
        var error = await UpsertRecordsAsync(batch, records, ct);
        return error ?? new Data(new { updated = records.Count });
    }

    private async Task<FitnessResult?> UpsertRecordsAsync(
        PhysicalTestBatch batch,
        IReadOnlyList<PhysicalTestRecordRequest> inputs,
        CancellationToken ct)
    {
        var numbers = inputs.Select(x => x.StudentNumber.Trim()).ToList();
        if (numbers.Any(string.IsNullOrWhiteSpace)) return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.StudentNumberRequired"));
        if (numbers.Count != numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.DuplicateStudentNumber"));
        var students = await db.Students.AccessibleTo(scope)
            .Where(x => numbers.Contains(x.StudentNumber))
            .ToDictionaryAsync(x => x.StudentNumber, StringComparer.OrdinalIgnoreCase, ct);
        if (students.Count != numbers.Count) return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.StudentNumberUnavailable"));
        if (!TryParseAcademicYear(batch.AcademicYear, out var academicYearStart))
            return new Blocked(SharedResourceText.Get("PhysicalFitness.Messages.GradeYearUnavailable"));

        var existing = await db.PhysicalTestRecords
            .Where(x => x.PhysicalTestBatchId == batch.Id && students.Values.Select(s => s.Id).Contains(x.StudentId))
            .ToDictionaryAsync(x => x.StudentId, ct);
        var prepared = new List<(PhysicalTestRecordRequest Input, Student Student, int GradeLevel, PhysicalFitnessScoreResult? Score)>();
        foreach (var input in inputs)
        {
            var student = students[input.StudentNumber.Trim()];
            var gradeLevel = input.GradeLevel ?? academicYearStart - student.EnrollmentYear + 1;
            if (gradeLevel is < 1 or > 4) return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.GradeOutOfRange", student.StudentNumber));
            if (!Enum.IsDefined(input.Status)) return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.InvalidStudentStatus", student.StudentNumber));
            if (Normalize(input.Notes)?.Length > 500 || Normalize(input.SpecialReason)?.Length > 500)
                return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.ReasonOrNotesTooLong", student.StudentNumber));
            PhysicalFitnessScoreResult? score = null;
            if (input.Status == PhysicalTestRecordStatus.Normal)
            {
                if (input.HeightCm is null || input.WeightKg is null || input.VitalCapacityMl is null ||
                    input.Sprint50MSeconds is null || input.SitAndReachCm is null || input.StandingLongJumpCm is null ||
                    input.StrengthCount is null || input.EnduranceRunSeconds is null)
                    return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.AllFitnessResultsRequired", student.StudentNumber));
                try
                {
                    score = PhysicalFitnessScoringService.Calculate(student.Gender, gradeLevel,
                        new PhysicalFitnessMeasurements(input.HeightCm.Value, input.WeightKg.Value,
                            input.VitalCapacityMl.Value, input.Sprint50MSeconds.Value,
                            input.SitAndReachCm.Value, input.StandingLongJumpCm.Value,
                            input.StrengthCount.Value, input.EnduranceRunSeconds.Value));
                }
                catch (ArgumentException exception)
                {
                    return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.StudentValidationDetail", student.StudentNumber, exception.Message));
                }
            }
            else if (input.Status is PhysicalTestRecordStatus.Deferred or PhysicalTestRecordStatus.Exempt &&
                     string.IsNullOrWhiteSpace(input.SpecialReason))
            {
                return new Invalid(SharedResourceText.Get("PhysicalFitness.Messages.DeferredOrExemptReasonRequired", student.StudentNumber));
            }
            prepared.Add((input, student, gradeLevel, score));
        }

        return await db.ExecuteInRetriableTransactionAsync<FitnessResult?>(async transaction =>
        {
            var existingRecordIds = existing.Values.Select(x => x.Id).ToList();
            if (existingRecordIds.Count > 0)
            {
                await db.PhysicalTestItemResults
                    .Where(x => existingRecordIds.Contains(x.PhysicalTestRecordId))
                    .ExecuteDeleteAsync(ct);
                var trackedOldItems = db.ChangeTracker.Entries<PhysicalTestItemResult>()
                    .Where(x => existingRecordIds.Contains(x.Entity.PhysicalTestRecordId))
                    .ToList();
                foreach (var record in existing.Values) record.Items.Clear();
                foreach (var entry in trackedOldItems) entry.State = EntityState.Detached;
            }
            foreach (var item in prepared)
            {
                if (!existing.TryGetValue(item.Student.Id, out var record))
                {
                    record = new PhysicalTestRecord { PhysicalTestBatchId = batch.Id, StudentId = item.Student.Id };
                    db.PhysicalTestRecords.Add(record);
                }
                record.GradeLevel = item.GradeLevel;
                record.Status = item.Input.Status;
                record.SpecialReason = Normalize(item.Input.SpecialReason);
                record.Notes = Normalize(item.Input.Notes);
                record.StandardScore = item.Score?.StandardScore;
                record.BonusScore = item.Score?.BonusScore;
                record.TotalScore = item.Score?.TotalScore;
                record.Grade = item.Score?.Grade;
                record.CalculatedAt = item.Score is null ? null : DateTime.UtcNow;
                if (item.Score is not null)
                {
                    foreach (var scoreItem in item.Score.Items)
                    {
                        db.PhysicalTestItemResults.Add(new PhysicalTestItemResult
                        {
                            PhysicalTestRecordId = record.Id,
                            ItemCode = scoreItem.ItemCode,
                            Value = scoreItem.Value,
                            Unit = scoreItem.Unit,
                            Score = scoreItem.Score,
                            BonusScore = scoreItem.BonusScore,
                            Weight = scoreItem.Weight,
                            WeightedScore = scoreItem.WeightedScore
                        });
                    }
                }
            }
            batch.Status = PhysicalTestBatchStatus.Draft;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return null;
        }, ct);
    }

    private static PhysicalTestRecordStatus ParseStatus(string value, int row, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim() == "正常") return PhysicalTestRecordStatus.Normal;
        if (value.Trim() == "缺测") return PhysicalTestRecordStatus.Missing;
        if (value.Trim() == "缓测") return PhysicalTestRecordStatus.Deferred;
        if (value.Trim() == "免测") return PhysicalTestRecordStatus.Exempt;
        errors.Add(SharedResourceText.Get("PhysicalFitness.Import.InvalidStatus", row));
        return PhysicalTestRecordStatus.Normal;
    }

    private static decimal? ParseOptionalDecimal(string value, string field, int row, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var result)) return result;
        errors.Add(SharedResourceText.Get("PhysicalFitness.Import.NumberRequired", row, field));
        return null;
    }

    private static int? ParseOptionalInt(string value, string field, int row, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result)) return result;
        errors.Add(SharedResourceText.Get("PhysicalFitness.Import.IntegerRequired", row, field));
        return null;
    }
}
