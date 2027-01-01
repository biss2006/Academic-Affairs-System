using static Jiaowu.Api.Infrastructure.Excel.ExcelRowParser;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.BaseData.Application.Commands;

internal sealed partial class CatalogImportCommands
{
    private async Task<ExcelImportResult> ImportBuildingsAsync(
        IReadOnlyList<ExcelRow> rows,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existing = await db.Buildings.ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var campuses = await db.Campuses.AsNoTracking().ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var created = 0;
        var updated = 0;
        foreach (var row in rows)
        {
            var code = Required(row, "编码", errors);
            var name = Required(row, "名称", errors);
            var campusCode = Required(row, "所属校区编码", errors);
            if (code is null || name is null || campusCode is null) continue;
            if (!campuses.TryGetValue(campusCode, out var campus))
            {
                errors.Add(SharedResourceText.Get("BaseData.Import.CampusCodeNotFound", row.RowNumber, campusCode));
                continue;
            }
            var entity = existing.GetValueOrDefault(code);
            if (entity is null)
            {
                entity = new Building { Code = code, Name = name, CampusId = campus.Id };
                db.Buildings.Add(entity);
                existing[code] = entity;
                created++;
            }
            else updated++;
            ApplyCatalog(entity, row, name, errors);
            entity.CampusId = campus.Id;
        }
        return new(created, updated, rows.Count);
    }

    private async Task<ExcelImportResult> ImportClassroomsAsync(
        IReadOnlyList<ExcelRow> rows,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existing = await db.Classrooms.ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var buildings = await db.Buildings.AsNoTracking().ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var created = 0;
        var updated = 0;
        foreach (var row in rows)
        {
            var code = Required(row, "编码", errors);
            var name = Required(row, "名称", errors);
            var buildingCode = Required(row, "所属教学楼编码", errors);
            var capacity = ParseInt(row, "容量", 1, 1000, errors);
            var roomType = Required(row, "教室类型", errors);
            var venueNature = ParseVenueNature(row, roomType, errors);
            if (code is null || name is null || buildingCode is null ||
                capacity is null || roomType is null || venueNature is null) continue;
            if (!buildings.TryGetValue(buildingCode, out var building))
            {
                errors.Add(SharedResourceText.Get("BaseData.Import.BuildingCodeNotFound", row.RowNumber, buildingCode));
                continue;
            }
            var entity = existing.GetValueOrDefault(code);
            if (entity is null)
            {
                entity = new Classroom
                {
                    Code = code,
                    Name = name,
                    BuildingId = building.Id,
                    RoomType = roomType,
                    TeachingVenueNature = venueNature.Value
                };
                db.Classrooms.Add(entity);
                existing[code] = entity;
                created++;
            }
            else updated++;
            ApplyCatalog(entity, row, name, errors);
            entity.BuildingId = building.Id;
            entity.Capacity = capacity.Value;
            entity.RoomType = roomType;
            entity.TeachingVenueNature = venueNature.Value;
            entity.Equipment = Optional(row, "设备");
        }
        return new(created, updated, rows.Count);
    }

    private async Task<ExcelImportResult> ImportCourseCategoriesAsync(
        IReadOnlyList<ExcelRow> rows,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existing = await db.CourseCategories.ToDictionaryAsync(
            x => x.Code,
            StringComparer.OrdinalIgnoreCase,
            cancellationToken);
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
                entity = new CourseCategory { Code = code, Name = name };
                db.CourseCategories.Add(entity);
                existing[code] = entity;
                created++;
            }
            else updated++;
            ApplyCatalog(entity, row, name, errors);
        }
        return new(created, updated, rows.Count);
    }

    private static TeachingVenueNature? ParseVenueNature(
        ExcelRow row,
        string? roomType,
        List<string> errors)
    {
        var value = Optional(row, "教学场地性质");
        if (value is null) return InferVenueNature(roomType ?? string.Empty);
        var result = (TeachingVenueNature)0;
        foreach (var part in value.Split(['、', '，', ',', ';', '；'],
                     StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var flag = VenueNatureText.Parse(part);
            result |= flag;
            if (flag == 0)
                errors.Add(SharedResourceText.Get("BaseData.Import.UnsupportedVenueType", row.RowNumber, part));
        }
        return result == 0 ? null : result;
    }

    private static TeachingVenueNature InferVenueNature(string roomType) =>
        roomType.Contains("机房", StringComparison.OrdinalIgnoreCase)
            ? TeachingVenueNature.Laboratory | TeachingVenueNature.ComputerLab
            : roomType.Contains("语音", StringComparison.OrdinalIgnoreCase)
                ? TeachingVenueNature.Laboratory | TeachingVenueNature.LanguageLab
                : roomType.Contains("实训", StringComparison.OrdinalIgnoreCase)
                    ? TeachingVenueNature.TrainingRoom
                    : roomType.Contains("实验", StringComparison.OrdinalIgnoreCase)
                        ? TeachingVenueNature.Laboratory
                        : TeachingVenueNature.GeneralClassroom;
}
