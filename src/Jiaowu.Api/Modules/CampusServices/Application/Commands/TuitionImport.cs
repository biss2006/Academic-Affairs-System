using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CampusServices.Application.Commands;

internal sealed class TuitionImport(AppDbContext db)
{
    public static IReadOnlyList<string> Columns { get; } = ["StudentNumber", "BaseTuition", "AccommodationFee"];
    public static IReadOnlyList<string> Headers { get; } = Columns.Select(key => SharedResourceText.GetDefault("Exports.Columns." + key)).ToArray();

    public static byte[] Template() => ExcelWorkbookHelper.Create(
        SharedResourceText.Get("ExcelImport.Tuition.Sheet"),
        Columns.Select(key => SharedResourceText.Get("Exports.Columns." + key)).ToArray(), [],
        [SharedResourceText.Get("ExcelImport.Tuition.Match"), SharedResourceText.Get("ExcelImport.Tuition.Adjustment")],
        validateTemplate: true);

    public async Task<CampusResult> Import(Guid termId, IReadOnlyList<ExcelRow> rows, CancellationToken ct)
    {
        if (!await db.AcademicTerms.AnyAsync(x => x.Id == termId, ct)) return CampusResult.Missing();
        if (rows.Count == 0) return CampusResult.Invalid(new { message = SharedResourceText.Get("Tuition.Messages.NoImportRows") });
        var errors = new List<string>();
        var inputs = new List<(int RowNumber, string Number, decimal Base, decimal Accommodation)>();
        foreach (var row in rows)
        {
            var number = row[Headers[0]];
            if (string.IsNullOrWhiteSpace(number)) { errors.Add(SharedResourceText.Get("ExcelImport.Row.StudentNumberRequired", row.RowNumber)); continue; }
            if (!decimal.TryParse(row[Headers[1]], out var baseTuition) || baseTuition < 0)
                errors.Add(SharedResourceText.Get("Tuition.Import.InvalidBaseTuition", row.RowNumber));
            if (!decimal.TryParse(row[Headers[2]], out var accommodation) || accommodation < 0)
                errors.Add(SharedResourceText.Get("Tuition.Import.InvalidHousingFee", row.RowNumber));
            if (baseTuition >= 0 && accommodation >= 0) inputs.Add((row.RowNumber, number, baseTuition, accommodation));
        }
        if (errors.Count > 0) return CampusResult.Invalid(new { message = string.Join("；", errors.Take(20)) });
        if (inputs.GroupBy(x => x.Number).Any(x => x.Count() > 1)) return CampusResult.Invalid(new { message = SharedResourceText.Get("Tuition.Messages.DuplicateImportStudentNumbers") });
        var numbers = inputs.Select(x => x.Number).ToArray();
        var students = await db.Students.AsNoTracking().Where(x => numbers.Contains(x.StudentNumber))
            .ToDictionaryAsync(x => x.StudentNumber, x => x.Id, ct);
        var missingNumbers = inputs.Where(x => !students.ContainsKey(x.Number)).Select(x => SharedResourceText.Get("ExcelImport.Tuition.MissingStudent", x.RowNumber, x.Number)).Take(20).ToArray();
        if (missingNumbers.Length > 0) return CampusResult.Invalid(new { message = SharedResourceText.Get("Tuition.Messages.UnmatchedStudentNumbers", string.Join(", ", missingNumbers)) });
        var studentIds = students.Values.ToArray();
        var bills = await db.TuitionBills.Where(x => x.AcademicTermId == termId && studentIds.Contains(x.StudentId))
            .ToDictionaryAsync(x => x.StudentId, ct);
        foreach (var input in inputs)
        {
            var studentId = students[input.Number];
            if (!bills.TryGetValue(studentId, out var bill))
            {
                bill = new TuitionBill { AcademicTermId = termId, StudentId = studentId };
                db.TuitionBills.Add(bill);
            }

            if (bill.BasePaid == 0) bill.BaseTuition = input.Base;
            else bill.ReconciliationAdjustment += input.Base - bill.BaseTuition;
            if (bill.AccommodationPaid == 0) bill.AccommodationFee = input.Accommodation;
            else bill.ReconciliationAdjustment += input.Accommodation - bill.AccommodationFee;
        }

        await db.SaveChangesAsync(ct);
        return CampusResult.Found(new { imported = inputs.Count });
    }
}
