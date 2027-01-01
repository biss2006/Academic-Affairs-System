using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.BaseData.Application.Queries;

internal static class CatalogFilters
{
    internal static IQueryable<AdministrativeClass> FilterClasses(
        this AppDbContext db, string? keyword, Guid? collegeId, Guid? majorId, int? grade, bool? isEnabled)
    {
        var source = db.AdministrativeClasses.AsNoTracking();
        if (collegeId.HasValue)
            source = source.Where(x => x.Major!.CollegeId == collegeId.Value);
        if (majorId.HasValue) source = source.Where(x => x.MajorId == majorId.Value);
        if (grade.HasValue) source = source.Where(x => x.Grade == grade.Value);
        if (isEnabled.HasValue) source = source.Where(x => x.IsEnabled == isEnabled.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x =>
                x.Code.Contains(keyword) || x.Name.Contains(keyword) ||
                x.Major!.Name.Contains(keyword) ||
                x.Major.College!.Name.Contains(keyword));
        }
        return source;
    }

    internal static IQueryable<Classroom> FilterClassrooms(
        this AppDbContext db, string? keyword, Guid? campusId, Guid? buildingId, int? minimumCapacity,
        TeachingVenueNature? teachingVenueNature, bool? isEnabled)
    {
        var source = db.Classrooms.AsNoTracking();
        if (campusId.HasValue)
            source = source.Where(x => x.Building!.CampusId == campusId.Value);
        if (buildingId.HasValue) source = source.Where(x => x.BuildingId == buildingId.Value);
        if (minimumCapacity.HasValue)
            source = source.Where(x => x.Capacity >= minimumCapacity.Value);
        if (teachingVenueNature.HasValue)
            source = source.Where(x => (x.TeachingVenueNature & teachingVenueNature.Value) != 0);
        if (isEnabled.HasValue) source = source.Where(x => x.IsEnabled == isEnabled.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x =>
                x.Code.Contains(keyword) || x.Name.Contains(keyword) ||
                x.Building!.Name.Contains(keyword) ||
                x.Building.Campus!.Name.Contains(keyword));
        }
        return source;
    }
}
