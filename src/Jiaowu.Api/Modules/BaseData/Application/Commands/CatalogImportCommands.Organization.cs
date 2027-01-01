using static Jiaowu.Api.Infrastructure.Excel.ExcelRowParser;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Excel;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.BaseData.Application.Commands;

internal sealed partial class CatalogImportCommands
{
    private async Task<ExcelImportResult> ImportCampusesAsync(
        IReadOnlyList<ExcelRow> rows,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existing = await db.Campuses.ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var created = 0;
        var updated = 0;
        foreach (var row in rows)
        {
            var code = Required(row, "编码", errors);
            var name = Required(row, "名称", errors);
            if (code is null || name is null) continue;
            var entity = existing.GetValueOrDefault(code);
            if (entity is null)
            {
                entity = new Campus { Code = code, Name = name };
                db.Campuses.Add(entity);
                existing[code] = entity;
                created++;
            }
            else updated++;
            ApplyCatalog(entity, row, name, errors);
            entity.Address = Optional(row, "地址");
        }
        return new(created, updated, rows.Count);
    }

    private async Task<ExcelImportResult> ImportCollegesAsync(
        IReadOnlyList<ExcelRow> rows,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existing = await db.Colleges.ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var campuses = await db.Campuses.AsNoTracking().ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var created = 0;
        var updated = 0;
        foreach (var row in rows)
        {
            var code = Required(row, "编码", errors);
            var name = Required(row, "名称", errors);
            if (code is null || name is null) continue;
            Guid? campusId = null;
            var campusCode = Optional(row, "所属校区编码");
            if (campusCode is not null)
            {
                if (!campuses.TryGetValue(campusCode, out var campus))
                    errors.Add(SharedResourceText.Get("BaseData.Import.CampusCodeNotFound", row.RowNumber, campusCode));
                else campusId = campus.Id;
            }
            var entity = existing.GetValueOrDefault(code);
            if (entity is null)
            {
                entity = new College { Code = code, Name = name };
                db.Colleges.Add(entity);
                existing[code] = entity;
                created++;
            }
            else updated++;
            ApplyCatalog(entity, row, name, errors);
            entity.ShortName = Optional(row, "简称");
            entity.CampusId = campusId;
        }
        return new(created, updated, rows.Count);
    }

    private async Task<ExcelImportResult> ImportMajorsAsync(
        IReadOnlyList<ExcelRow> rows,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existing = await db.Majors.ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var colleges = await db.Colleges.AsNoTracking().ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var created = 0;
        var updated = 0;
        foreach (var row in rows)
        {
            var code = Required(row, "编码", errors);
            var name = Required(row, "名称", errors);
            var collegeCode = Required(row, "所属学院编码", errors);
            var degreeType = Required(row, "学位类型", errors);
            var years = ParseInt(row, "学制", 1, 8, errors);
            if (code is null || name is null || collegeCode is null ||
                degreeType is null || years is null) continue;
            if (!colleges.TryGetValue(collegeCode, out var college))
            {
                errors.Add(SharedResourceText.Get("BaseData.Import.CollegeCodeNotFound", row.RowNumber, collegeCode));
                continue;
            }
            var entity = existing.GetValueOrDefault(code);
            if (entity is null)
            {
                entity = new Major
                {
                    Code = code,
                    Name = name,
                    CollegeId = college.Id,
                    DegreeType = degreeType
                };
                db.Majors.Add(entity);
                existing[code] = entity;
                created++;
            }
            else updated++;
            ApplyCatalog(entity, row, name, errors);
            entity.CollegeId = college.Id;
            entity.DegreeType = degreeType;
            entity.SchoolingYears = years.Value;
        }
        return new(created, updated, rows.Count);
    }

    private async Task<ExcelImportResult> ImportClassesAsync(
        IReadOnlyList<ExcelRow> rows,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existing = await db.AdministrativeClasses.ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var majors = await db.Majors.AsNoTracking().ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var counselors = await db.EnabledCounselors()
            .Where(user => user.StaffNumber != null)
            .ToDictionaryAsync(x => x.StaffNumber!, StringComparer.OrdinalIgnoreCase,
                cancellationToken);
        var created = 0;
        var updated = 0;
        foreach (var row in rows)
        {
            var code = Required(row, "编码", errors);
            var name = Required(row, "名称", errors);
            var majorCode = Required(row, "所属专业编码", errors);
            var grade = ParseInt(row, "年级", 2000, 2200, errors);
            if (code is null || name is null || majorCode is null || grade is null) continue;
            if (!majors.TryGetValue(majorCode, out var major))
            {
                errors.Add(SharedResourceText.Get("BaseData.Import.MajorCodeNotFound", row.RowNumber, majorCode));
                continue;
            }
            ApplicationUser? counselor = null;
            var counselorNumber = Optional(row, "辅导员工号");
            if (counselorNumber is not null &&
                !counselors.TryGetValue(counselorNumber, out counselor))
                errors.Add(SharedResourceText.Get("BaseData.Import.CounselorUnavailable", row.RowNumber, counselorNumber));
            if (counselor?.CollegeId is { } counselorCollegeId &&
                counselorCollegeId != major.CollegeId)
            {
                errors.Add(SharedResourceText.Get("BaseData.Import.CounselorCollegeMismatch", row.RowNumber));
                continue;
            }
            var entity = existing.GetValueOrDefault(code);
            if (entity is null)
            {
                entity = new AdministrativeClass
                {
                    Code = code,
                    Name = name,
                    MajorId = major.Id,
                    Grade = grade.Value
                };
                db.AdministrativeClasses.Add(entity);
                existing[code] = entity;
                created++;
            }
            else updated++;
            ApplyCatalog(entity, row, name, errors);
            entity.MajorId = major.Id;
            entity.Grade = grade.Value;
            entity.CounselorUserId = counselor?.Id;
            entity.CounselorName = counselor?.DisplayName;
        }
        return new(created, updated, rows.Count);
    }
}
