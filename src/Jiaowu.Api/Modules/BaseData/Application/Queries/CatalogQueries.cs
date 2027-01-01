using Jiaowu.Api.Modules.BaseData.Contracts;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.BaseData.Application.Queries;

internal sealed class CatalogQueries(AppDbContext db, IAppCache cache)
{
    internal async Task<IReadOnlyCollection<Campus>> GetCampuses(
        CancellationToken cancellationToken) =>
        await cache.GetOrCreateAsync(
            AppCacheKeys.BaseData("campuses"),
            token => db.Campuses.AsNoTracking()
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Code)
                .ToListAsync(token),
            AppCacheProfile.ReferenceData,
            [AppCacheTags.BaseData],
            cancellationToken);

    internal async Task<CatalogResult> GetColleges(CancellationToken cancellationToken)
    {
        var result = await cache.GetOrCreateAsync(
            AppCacheKeys.BaseData("colleges"),
            token => db.Colleges.AsNoTracking()
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Code)
                .Select(x => new CollegeListItem(
                    x.Id,
                    x.Code,
                    x.Name,
                    x.ShortName,
                    x.CampusId,
                    x.Campus != null ? x.Campus.Name : null,
                    x.IsEnabled,
                    x.SortOrder))
                .ToListAsync(token),
            AppCacheProfile.ReferenceData,
            [AppCacheTags.BaseData],
            cancellationToken);
        return CatalogResult.Found(result);
    }

    internal async Task<CatalogResult> GetMajors(CancellationToken cancellationToken)
    {
        var result = await cache.GetOrCreateAsync(
            AppCacheKeys.BaseData("majors"),
            token => db.Majors.AsNoTracking()
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Code)
                .Select(x => new MajorListItem(
                    x.Id,
                    x.Code,
                    x.Name,
                    x.CollegeId,
                    x.College!.Name,
                    x.DegreeType,
                    x.SchoolingYears,
                    x.IsEnabled,
                    x.SortOrder))
                .ToListAsync(token),
            AppCacheProfile.ReferenceData,
            [AppCacheTags.BaseData],
            cancellationToken);
        return CatalogResult.Found(result);
    }

    internal async Task<IReadOnlyCollection<CourseCategory>> GetCourseCategories(
        CancellationToken cancellationToken) =>
        await cache.GetOrCreateAsync(
            AppCacheKeys.BaseData("course-categories"),
            token => db.CourseCategories.AsNoTracking()
                .OrderBy(x => x.SortOrder)
                .ThenBy(x => x.Code)
                .ToListAsync(token),
            AppCacheProfile.ReferenceData,
            [AppCacheTags.BaseData],
            cancellationToken);

    internal async Task<CatalogResult> GetClasses(
        int? page,
        int? pageSize,
        string? keyword,
        Guid? collegeId,
        Guid? majorId,
        int? grade,
        bool? isEnabled,
        CancellationToken cancellationToken)
    {
        if (page.HasValue || pageSize.HasValue)
        {
            if (page is null or < 1 || pageSize is null or < 1 or > 100 || (long)(page.Value - 1) * pageSize.Value > int.MaxValue)
                return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Pagination.Invalid"));

            var source = db.FilterClasses(keyword, collegeId, majorId, grade, isEnabled);
            var total = await source.CountAsync(cancellationToken);
            var items = await source
                .OrderByDescending(x => x.Grade).ThenBy(x => x.Code)
                .Skip((page.Value - 1) * pageSize.Value)
                .Take(pageSize.Value)
                .Select(x => new AdministrativeClassListItem(
                    x.Id, x.Code, x.Name, x.MajorId, x.Major!.Name,
                    x.Major.CollegeId, x.Major.College!.Name, x.Grade, x.CounselorUserId,
                    x.CounselorName, x.IsEnabled, x.SortOrder))
                .ToListAsync(cancellationToken);
            return CatalogResult.Found(new PagedResult<AdministrativeClassListItem>(
                items, total, page.Value, pageSize.Value));
        }

        var result = await cache.GetOrCreateAsync(
            AppCacheKeys.BaseData("classes"),
            token => db.AdministrativeClasses.AsNoTracking()
                .OrderByDescending(x => x.Grade).ThenBy(x => x.Code)
                .Select(x => new AdministrativeClassListItem(
                    x.Id,
                    x.Code,
                    x.Name,
                    x.MajorId,
                    x.Major!.Name,
                    x.Major.CollegeId,
                    x.Major.College!.Name,
                    x.Grade,
                    x.CounselorUserId,
                    x.CounselorName,
                    x.IsEnabled,
                    x.SortOrder))
                .ToListAsync(token),
            AppCacheProfile.ReferenceData,
            [AppCacheTags.BaseData],
            cancellationToken);
        return CatalogResult.Found(result);
    }

    internal async Task<CatalogResult> GetCounselors(CancellationToken cancellationToken) =>
        CatalogResult.Found(await db.EnabledCounselors()
            .OrderBy(x => x.DisplayName)
            .Select(x => new
            {
                x.Id,
                x.DisplayName,
                x.StaffNumber,
                x.CollegeId
            })
            .ToListAsync(cancellationToken));

    internal async Task<IReadOnlyCollection<AcademicTerm>> GetTerms(
        CancellationToken cancellationToken) =>
        await cache.GetOrCreateAsync(
            AppCacheKeys.BaseData("terms"),
            token => db.AcademicTerms.AsNoTracking()
                .OrderByDescending(x => x.IsCurrent)
                .ThenBy(x => x.IsArchived)
                .ThenByDescending(x => x.StartDate)
                .ToListAsync(token),
            AppCacheProfile.ReferenceData,
            [AppCacheTags.BaseData],
            cancellationToken);

    internal async Task<CatalogResult> GetClassrooms(
        int? page,
        int? pageSize,
        string? keyword,
        Guid? campusId,
        Guid? buildingId,
        int? minimumCapacity,
        TeachingVenueNature? teachingVenueNature,
        bool? isEnabled,
        CancellationToken cancellationToken)
    {
        if (page.HasValue || pageSize.HasValue)
        {
            if (page is null or < 1 || pageSize is null or < 1 or > 100 || (long)(page.Value - 1) * pageSize.Value > int.MaxValue)
                return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Pagination.Invalid"));

            var source = db.FilterClassrooms(keyword, campusId, buildingId, minimumCapacity, teachingVenueNature, isEnabled);
            var total = await source.CountAsync(cancellationToken);
            var items = await source
                .OrderBy(x => x.Building!.Campus!.SortOrder).ThenBy(x => x.Code)
                .Skip((page.Value - 1) * pageSize.Value)
                .Take(pageSize.Value)
                .Select(x => new ClassroomListItem(
                    x.Id, x.Code, x.Name, x.BuildingId, x.Building!.CampusId,
                    x.Building.Name, x.Building.Campus!.Name, x.Capacity,
                    x.Floor, x.RoomType, x.TeachingVenueNature, x.Equipment, x.AvailabilityStatus,
                    x.IsEnabled, x.SortOrder))
                .ToListAsync(cancellationToken);
            return CatalogResult.Found(new PagedResult<ClassroomListItem>(
                items, total, page.Value, pageSize.Value));
        }

        var result = await cache.GetOrCreateAsync(
            AppCacheKeys.BaseData("classrooms"),
            token => db.Classrooms.AsNoTracking()
                .OrderBy(x => x.Building!.Campus!.SortOrder)
                .ThenBy(x => x.Code)
                .Select(x => new ClassroomListItem(
                    x.Id,
                    x.Code,
                    x.Name,
                    x.BuildingId,
                    x.Building!.CampusId,
                    x.Building.Name,
                    x.Building.Campus!.Name,
                    x.Capacity,
                    x.Floor,
                    x.RoomType,
                    x.TeachingVenueNature,
                    x.Equipment,
                    x.AvailabilityStatus,
                    x.IsEnabled,
                    x.SortOrder))
                .ToListAsync(token),
            AppCacheProfile.ReferenceData,
            [AppCacheTags.BaseData],
            cancellationToken);
        return CatalogResult.Found(result);
    }

    internal async Task<CatalogResult> GetBuildings(CancellationToken cancellationToken)
    {
        var result = await cache.GetOrCreateAsync(
            AppCacheKeys.BaseData("buildings"),
            token => db.Buildings.AsNoTracking()
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Code)
                .Select(x => new BuildingListItem(
                    x.Id,
                    x.Code,
                    x.Name,
                    x.CampusId,
                    x.Campus!.Name,
                    x.IsEnabled,
                    x.SortOrder))
                .ToListAsync(token),
            AppCacheProfile.ReferenceData,
            [AppCacheTags.BaseData],
            cancellationToken);
        return CatalogResult.Found(result);
    }
}
