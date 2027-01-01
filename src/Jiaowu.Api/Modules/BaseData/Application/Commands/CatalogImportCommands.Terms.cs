using static Jiaowu.Api.Infrastructure.Excel.ExcelRowParser;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.BaseData.Application.Commands;

internal sealed partial class CatalogImportCommands
{
    private async Task<ExcelImportResult> ImportTermsAsync(
        IReadOnlyList<ExcelRow> rows,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existing = await db.AcademicTerms.ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var hadCurrent = existing.Values.Any(term => term.IsCurrent);
        var created = 0;
        var updated = 0;
        AcademicTerm? requestedCurrent = null;
        foreach (var row in rows)
        {
            var code = Required(row, "编码", errors);
            var name = Required(row, "名称", errors);
            var academicYear = Required(row, "学年", errors);
            var season = ParseSeason(row, errors);
            var startDate = ParseDate(row, "开始日期", true, errors);
            var endDate = ParseDate(row, "结束日期", true, errors);
            if (code is null || name is null || academicYear is null || season is null ||
                startDate is null || endDate is null) continue;
            if (endDate <= startDate)
            {
                errors.Add(SharedResourceText.Get("BaseData.Import.InvalidTermDates", row.RowNumber));
                continue;
            }
            var entity = existing.GetValueOrDefault(code);
            if (entity?.IsArchived == true)
            {
                errors.Add(SharedResourceText.Get("BaseData.Import.RestoreTermBeforeUpdate", row.RowNumber));
                continue;
            }
            if (entity is null)
            {
                entity = new AcademicTerm
                {
                    Code = code,
                    Name = name,
                    AcademicYear = academicYear,
                    Season = season.Value,
                    StartDate = startDate.Value,
                    EndDate = endDate.Value
                };
                db.AcademicTerms.Add(entity);
                existing[code] = entity;
                created++;
            }
            else updated++;
            entity.Name = name;
            entity.AcademicYear = academicYear;
            entity.Season = season.Value;
            entity.StartDate = startDate.Value;
            entity.EndDate = endDate.Value;
            entity.IsEnabled = ParseEnabled(row, errors);
            entity.IsCurrent = ParseBoolean(row, "当前学期", false, errors);
            if (entity.IsCurrent)
            {
                if (!entity.IsEnabled)
                    errors.Add(SharedResourceText.Get("BaseData.Term.CurrentMustBeEnabled"));
                if (requestedCurrent is not null)
                    errors.Add(SharedResourceText.Get("BaseData.Import.MultipleCurrentTerms", row.RowNumber));
                requestedCurrent = entity;
            }
        }
        if (requestedCurrent is { IsCurrent: true })
        {
            foreach (var term in existing.Values.Where(term => term.Id != requestedCurrent.Id))
                term.IsCurrent = false;
        }
        else if (hadCurrent && !existing.Values.Any(term => term.IsCurrent))
        {
            errors.Add(SharedResourceText.Get("BaseData.Term.CurrentCannotDisable"));
        }
        return new(created, updated, rows.Count);
    }
}
