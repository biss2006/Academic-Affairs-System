using static Jiaowu.Api.Infrastructure.Excel.ExcelRowParser;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.BaseData.Application.Queries;

internal sealed class CatalogExportQueries(AppDbContext db)
{
    internal async Task<IReadOnlyList<IReadOnlyList<object?>>> GetExportRowsAsync(
        string kind,
        CancellationToken cancellationToken,
        bool? isArchived,
        string? keyword,
        Guid? collegeId,
        Guid? majorId,
        int? grade,
        Guid? campusId,
        Guid? buildingId,
        int? minimumCapacity,
        TeachingVenueNature? teachingVenueNature,
        bool? isEnabled) =>
        kind.ToLowerInvariant() switch
        {
            "campuses" => (await db.Campuses.AsNoTracking()
                .Where(x => keyword == null || keyword == "" || x.Code.Contains(keyword) || x.Name.Contains(keyword))
                .OrderBy(x => x.Code)
                .ToListAsync(cancellationToken))
                .Select(x => Row(x.Code, x.Name, x.Address, x.SortOrder, Status(x.IsEnabled))).ToList(),
            "colleges" => (await db.Colleges.AsNoTracking().Include(x => x.Campus)
                .Where(x => keyword == null || keyword == "" || x.Code.Contains(keyword) || x.Name.Contains(keyword) || x.Campus!.Name.Contains(keyword))
                .OrderBy(x => x.Code).ToListAsync(cancellationToken))
                .Select(x => Row(x.Code, x.Name, x.ShortName, x.Campus?.Code, x.SortOrder,
                    Status(x.IsEnabled))).ToList(),
            "majors" => (await db.Majors.AsNoTracking().Include(x => x.College)
                .Where(x => keyword == null || keyword == "" || x.Code.Contains(keyword) || x.Name.Contains(keyword) || x.College!.Name.Contains(keyword))
                .OrderBy(x => x.Code).ToListAsync(cancellationToken))
                .Select(x => Row(x.Code, x.Name, x.College!.Code, x.DegreeType,
                    x.SchoolingYears, x.SortOrder, Status(x.IsEnabled))).ToList(),
            "classes" => (await db.FilterClasses(keyword, collegeId, majorId, grade, isEnabled)
                .Include(x => x.Major).Include(x => x.CounselorUser)
                .OrderBy(x => x.Code).ToListAsync(cancellationToken))
                .Select(x => Row(x.Code, x.Name, x.Major!.Code, x.Grade,
                    x.CounselorUser?.StaffNumber, x.SortOrder, Status(x.IsEnabled))).ToList(),
            "terms" => (await db.AcademicTerms.AsNoTracking()
                .Where(x => !isArchived.HasValue || x.IsArchived == isArchived.Value)
                .Where(x => keyword == null || keyword == "" || x.Code.Contains(keyword) || x.Name.Contains(keyword))
                .OrderByDescending(x => x.StartDate)
                .ToListAsync(cancellationToken))
                .Select(x => Row(x.Code, x.Name, x.AcademicYear, SeasonName(x.Season),
                    x.StartDate, x.EndDate, YesNo(x.IsCurrent), Status(x.IsEnabled))).ToList(),
            "buildings" => (await db.Buildings.AsNoTracking().Include(x => x.Campus)
                .Where(x => keyword == null || keyword == "" || x.Code.Contains(keyword) || x.Name.Contains(keyword) || x.Campus!.Name.Contains(keyword))
                .OrderBy(x => x.Code).ToListAsync(cancellationToken))
                .Select(x => Row(x.Code, x.Name, x.Campus!.Code, x.SortOrder,
                    Status(x.IsEnabled))).ToList(),
            "classrooms" => (await db.FilterClassrooms(keyword, campusId, buildingId, minimumCapacity, teachingVenueNature, isEnabled)
                .Include(x => x.Building)
                .OrderBy(x => x.Code).ToListAsync(cancellationToken))
                .Select(x => Row(x.Code, x.Name, x.Building!.Code, x.Capacity, x.RoomType,
                    VenueNatureText.Format(x.TeachingVenueNature),
                    x.Equipment, x.SortOrder, Status(x.IsEnabled))).ToList(),
            "course-categories" => (await db.CourseCategories.AsNoTracking()
                .Where(x => keyword == null || keyword == "" || x.Code.Contains(keyword) || x.Name.Contains(keyword))
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Code)
                .ToListAsync(cancellationToken))
                .Select(x => Row(x.Code, x.Name, x.SortOrder, Status(x.IsEnabled))).ToList(),
            _ => []
        };

    private static IReadOnlyList<object?> Row(params object?[] values) => values;
    private static string Status(bool enabled) => enabled ? SharedResourceText.Get("Exports.Values.Enabled") : SharedResourceText.Get("Exports.Values.Disabled");
    private static string YesNo(bool value) => value ? SharedResourceText.Get("Exports.Values.Yes") : SharedResourceText.Get("Exports.Values.No");
    private static string SeasonName(TermSeason season) => season switch
    {
        TermSeason.Autumn => SharedResourceText.Get("Exports.Values.TermSeason.Autumn"),
        TermSeason.Spring => SharedResourceText.Get("Exports.Values.TermSeason.Spring"),
        _ => SharedResourceText.Get("Exports.Values.TermSeason.Summer")
    };
}
