using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;

namespace Jiaowu.Api.Modules.Dormitories.Application.Queries;

internal sealed class HousingQueries(AppDbContext db, ICurrentUserDataScope scope)
{
    private readonly DormitoryAccess access = new(db, scope);

    public async Task<DormitoryResult> GetOverview(CancellationToken ct)
    {
        var rooms = access.ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
        var allRooms = access.DormitoryScope.Scope == DataScope.All;
        var buildingStats = await db.DormitoryBuildings.AsNoTracking()
            .Where(building => rooms.Any(room => room.DormitoryBuildingId == building.Id) || allRooms)
            .OrderBy(building => building.Code)
            .Select(building => new
            {
                building.Id,
                building.Code,
                building.Name,
                RoomCount = building.Rooms.Count(room => room.IsEnabled && (allRooms || rooms.Any(r => r.Id == room.Id))),
                BedCount = building.Rooms.Where(room => room.IsEnabled && (allRooms || rooms.Any(r => r.Id == room.Id)))
                    .SelectMany(room => room.Beds).Count(bed => bed.IsEnabled),
                OccupiedCount = building.Rooms.Where(room => room.IsEnabled && (allRooms || rooms.Any(r => r.Id == room.Id)))
                    .SelectMany(room => room.Beds).Count(bed => bed.IsEnabled && bed.Occupancy != null),
                MaleCount = building.Rooms.Where(room => allRooms || rooms.Any(r => r.Id == room.Id)).SelectMany(room => room.Beds).Count(bed => bed.Occupancy != null && bed.Occupancy.Student!.Gender == Gender.Male),
                FemaleCount = building.Rooms.Where(room => allRooms || rooms.Any(r => r.Id == room.Id)).SelectMany(room => room.Beds).Count(bed => bed.Occupancy != null && bed.Occupancy.Student!.Gender == Gender.Female)
            }).ToListAsync(ct);
        var beds = buildingStats.Sum(x => x.BedCount);
        var occupied = buildingStats.Sum(x => x.OccupiedCount);
        var pendingApplications = await access.ApplyApplicationScope(db.DormitoryApplications.AsNoTracking())
            .CountAsync(x => x.Status == DormitoryApplicationStatus.Submitted || x.Status == DormitoryApplicationStatus.CounselorApproved, ct);
        var unassignedStudents = allRooms
            ? await db.Students.AsNoTracking().CountAsync(student => student.Status == StudentStatus.Active &&
                !db.DormitoryOccupancies.Any(occupancy => occupancy.StudentId == student.Id), ct)
            : 0;
        return new Data(new
        {
            BuildingCount = buildingStats.Count,
            RoomCount = buildingStats.Sum(x => x.RoomCount),
            BedCount = beds,
            OccupiedCount = occupied,
            VacantCount = beds - occupied,
            OccupancyRate = beds == 0 ? 0 : Math.Round(occupied * 100m / beds, 1),
            VacancyRate = beds == 0 ? 0 : Math.Round((beds - occupied) * 100m / beds, 1),
            UnassignedStudentCount = unassignedStudents,
            PendingApplicationCount = pendingApplications,
            Buildings = buildingStats
        });
    }

    public async Task<DormitoryResult> GetBuildings(CancellationToken ct)
    {
        var scopedRooms = access.ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
        var allRooms = access.DormitoryScope.Scope == DataScope.All;
        var buildings = await db.DormitoryBuildings.AsNoTracking()
            .Where(x => allRooms || scopedRooms.Any(room => room.DormitoryBuildingId == x.Id))
            .OrderBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.CampusId,
                CampusName = x.Campus != null ? x.Campus.Name : null,
                x.FloorCount,
                x.GenderPolicy,
                x.IsEnabled,
                x.Notes,
                Rooms = x.Rooms.Where(room => allRooms || scopedRooms.Any(r => r.Id == room.Id))
                    .OrderBy(room => room.Floor).ThenBy(room => room.RoomNumber).Select(room => new
                    {
                        room.Id,
                        room.RoomNumber,
                        room.Floor,
                        room.GenderPolicy,
                        room.IsEnabled,
                        room.Notes,
                        Capacity = room.Beds.Count(bed => bed.IsEnabled),
                        OccupiedCount = room.Beds.Count(bed => bed.IsEnabled && bed.Occupancy != null),
                        Beds = room.Beds.OrderBy(bed => bed.BedNumber).Select(bed => new
                        {
                            bed.Id,
                            bed.BedNumber,
                            bed.IsEnabled,
                            Occupant = bed.Occupancy == null ? null : new
                            {
                                bed.Occupancy.StudentId,
                                bed.Occupancy.Student!.StudentNumber,
                                bed.Occupancy.Student.Name,
                                bed.Occupancy.CheckInDate,
                                MajorName = bed.Occupancy.Student.AdministrativeClass!.Major!.Name,
                                ClassName = bed.Occupancy.Student.AdministrativeClass.Name
                            }
                        }).ToList()
                    }).ToList()
            }).ToListAsync(ct);
        return new Data(buildings);
    }

    public async Task<DormitoryResult> GetVacantBeds(Guid? buildingId = null, int? floor = null, Guid? roomId = null,
        string? keyword = null, int page = 1, int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 10, 200);
        var scopedRooms = access.ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
        var allRooms = access.DormitoryScope.Scope == DataScope.All;
        var source = db.DormitoryBeds.AsNoTracking()
            .Where(x => x.IsEnabled && x.Occupancy == null && x.DormitoryRoom!.IsEnabled && x.DormitoryRoom.DormitoryBuilding!.IsEnabled)
            .Where(x => allRooms || scopedRooms.Any(room => room.Id == x.DormitoryRoomId));
        if (buildingId.HasValue) source = source.Where(x => x.DormitoryRoom!.DormitoryBuildingId == buildingId);
        if (floor.HasValue) source = source.Where(x => x.DormitoryRoom!.Floor == floor);
        if (roomId.HasValue) source = source.Where(x => x.DormitoryRoomId == roomId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x => x.DormitoryRoom!.DormitoryBuilding!.Name.Contains(keyword) ||
                x.DormitoryRoom.RoomNumber.Contains(keyword) || x.BedNumber.Contains(keyword));
        }
        var total = await source.CountAsync(ct);
        var items = await source
            .OrderBy(x => x.DormitoryRoom!.DormitoryBuilding!.Code)
            .ThenBy(x => x.DormitoryRoom!.Floor)
            .ThenBy(x => x.DormitoryRoom!.RoomNumber)
            .ThenBy(x => x.BedNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id,
                BuildingId = x.DormitoryRoom!.DormitoryBuildingId,
                BuildingName = x.DormitoryRoom.DormitoryBuilding!.Name,
                RoomId = x.DormitoryRoomId,
                x.DormitoryRoom!.RoomNumber,
                Floor = x.DormitoryRoom.Floor,
                x.BedNumber,
                Label = x.DormitoryRoom.DormitoryBuilding!.Name + " " + x.DormitoryRoom.RoomNumber + "-" + x.BedNumber
            }).ToListAsync(ct);
        return new Data(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }
}
