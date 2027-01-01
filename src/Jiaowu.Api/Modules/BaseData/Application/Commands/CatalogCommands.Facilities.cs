using Jiaowu.Api.Modules.BaseData.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.BaseData.Application.Commands;

internal sealed partial class CatalogCommands
{
    internal async Task<CatalogResult> CreateBuilding(
        BuildingRequest request,
        CancellationToken cancellationToken)
    {
        if (!await db.Campuses.AnyAsync(x => x.Id == request.CampusId, cancellationToken))
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Campus.NotFound"));
        var entity = new Building
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            CampusId = request.CampusId,
            SortOrder = request.SortOrder,
            IsEnabled = request.IsEnabled
        };
        return await CreateAsync(entity, cancellationToken);
    }

    internal async Task<CatalogResult> CreateClassroom(
        ClassroomRequest request,
        CancellationToken cancellationToken)
    {
        if (!await db.Buildings.AnyAsync(x => x.Id == request.BuildingId, cancellationToken))
            return CatalogResult.Invalid(SharedResourceText.Get("BaseData.Building.NotFound"));
        var entity = new Classroom
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            BuildingId = request.BuildingId,
            Capacity = request.Capacity,
            Floor = request.Floor,
            RoomType = request.RoomType.Trim(),
            TeachingVenueNature = request.TeachingVenueNature == 0
                ? TeachingVenueNature.GeneralClassroom
                : request.TeachingVenueNature,
            Equipment = request.Equipment?.Trim(),
            SortOrder = request.SortOrder,
            IsEnabled = request.IsEnabled
        };
        return await CreateAsync(entity, cancellationToken);
    }

    internal async Task<CatalogResult> UpdateClassroom(
        Guid id,
        ClassroomRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await db.Classrooms.FindAsync([id], cancellationToken);
        if (entity is null) return CatalogResult.Missing();
        ApplyCatalog(entity, request);
        entity.BuildingId = request.BuildingId;
        entity.Capacity = request.Capacity;
        entity.Floor = request.Floor;
        entity.RoomType = request.RoomType.Trim();
        entity.TeachingVenueNature = request.TeachingVenueNature == 0
            ? TeachingVenueNature.GeneralClassroom
            : request.TeachingVenueNature;
        entity.Equipment = request.Equipment?.Trim();
        await SaveAndInvalidateAsync(cancellationToken);
        return CatalogResult.Found(entity);
    }
}
