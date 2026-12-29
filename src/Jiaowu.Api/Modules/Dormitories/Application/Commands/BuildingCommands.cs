using Microsoft.Extensions.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;
using static Jiaowu.Api.Modules.Dormitories.Domain.DormitoryRules;

namespace Jiaowu.Api.Modules.Dormitories.Application.Commands;

internal sealed class BuildingCommands(AppDbContext db, IStringLocalizer<SharedResource>? localizer)
{
    public async Task<DormitoryResult> CreateBuilding(DormitoryBuildingRequest request, CancellationToken ct)
    {
        var error = ValidateBuilding(request);
        if (error is not null) return new Invalid(error);
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.DormitoryBuildings.AnyAsync(x => x.Code == code, ct)) return new Blocked(SharedResourceText.Get("DormitoryServices.Building.CodeExists"));
        if (request.CampusId.HasValue && !await db.Campuses.AnyAsync(x => x.Id == request.CampusId, ct)) return new Invalid(SharedResourceText.Get("DormitoryServices.Campus.NotFound"));
        var building = new DormitoryBuilding
        {
            Code = code,
            Name = request.Name.Trim(),
            CampusId = request.CampusId,
            FloorCount = request.FloorCount,
            GenderPolicy = request.GenderPolicy,
            IsEnabled = request.IsEnabled,
            Notes = Normalize(request.Notes)
        };
        db.Add(building);
        await db.SaveChangesAsync(ct);
        return new Data(new { building.Id });
    }

    public async Task<DormitoryResult> UpdateBuilding(Guid id, DormitoryBuildingRequest request, CancellationToken ct)
    {
        var building = await db.DormitoryBuildings.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (building is null) return new Missing();
        var error = ValidateBuilding(request);
        if (error is not null) return new Invalid(error);
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.DormitoryBuildings.AnyAsync(x => x.Id != id && x.Code == code, ct)) return new Blocked(SharedResourceText.Get("DormitoryServices.Building.CodeExists"));
        building.Code = code; building.Name = request.Name.Trim(); building.CampusId = request.CampusId;
        building.FloorCount = request.FloorCount; building.GenderPolicy = request.GenderPolicy;
        building.IsEnabled = request.IsEnabled; building.Notes = Normalize(request.Notes);
        await db.SaveChangesAsync(ct);
        return new Saved();
    }

    public async Task<DormitoryResult> CreateRoom(DormitoryRoomRequest request, CancellationToken ct)
    {
        var error = ValidateRoom(request);
        if (error is not null) return new Invalid(error);
        var building = await db.DormitoryBuildings.FirstOrDefaultAsync(x => x.Id == request.BuildingId, ct);
        if (building is null) return new Invalid(SharedResourceText.Get("DormitoryServices.Building.NotFound"));
        var roomNumber = request.RoomNumber.Trim();
        if (await db.DormitoryRooms.AnyAsync(x => x.DormitoryBuildingId == request.BuildingId && x.RoomNumber == roomNumber, ct))
            return new Blocked(SharedResourceText.Get("DormitoryServices.Room.NumberExists"));
        var room = new DormitoryRoom
        {
            DormitoryBuildingId = request.BuildingId,
            RoomNumber = roomNumber,
            Floor = request.Floor,
            GenderPolicy = request.GenderPolicy,
            IsEnabled = request.IsEnabled,
            Notes = Normalize(request.Notes)
        };
        for (var i = 1; i <= request.BedCount; i++) room.Beds.Add(new DormitoryBed { BedNumber = i.ToString() });
        db.Add(room);
        await db.SaveChangesAsync(ct);
        return new Data(new { room.Id });
    }

    public async Task<DormitoryResult> UpdateRoom(Guid id, DormitoryRoomRequest request, CancellationToken ct)
    {
        var room = await db.DormitoryRooms.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (room is null) return new Missing();
        var error = ValidateRoom(request, requireBedCount: false);
        if (error is not null) return new Invalid(error);
        if (await db.DormitoryRooms.AnyAsync(x => x.Id != id && x.DormitoryBuildingId == request.BuildingId && x.RoomNumber == request.RoomNumber.Trim(), ct))
            return new Blocked(SharedResourceText.Get("DormitoryServices.Room.NumberExists"));
        room.DormitoryBuildingId = request.BuildingId; room.RoomNumber = request.RoomNumber.Trim(); room.Floor = request.Floor;
        room.GenderPolicy = request.GenderPolicy; room.IsEnabled = request.IsEnabled; room.Notes = Normalize(request.Notes);
        await db.SaveChangesAsync(ct);
        return new Saved();
    }

    public async Task<DormitoryResult> ReplaceBeds(Guid id, ReplaceDormitoryBedsRequest request, CancellationToken ct)
    {
        var room = await db.DormitoryRooms.Include(x => x.Beds).ThenInclude(x => x.Occupancy).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (room is null) return new Missing();
        var numbers = request.BedNumbers.Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        if (numbers.Count is < 1 or > 20 || numbers.Any(x => x.Length > 20) || numbers.Count != numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            return new Invalid(SharedResourceText.Get("DormitoryServices.Bed.NumberCountRange"));
        var removingOccupied = room.Beds.Any(bed => bed.Occupancy != null && !numbers.Contains(bed.BedNumber, StringComparer.OrdinalIgnoreCase));
        if (removingOccupied) return new Blocked(SharedResourceText.Get("DormitoryServices.Bed.OccupiedCannotDelete"));
        foreach (var bed in room.Beds.Where(b => !numbers.Contains(b.BedNumber, StringComparer.OrdinalIgnoreCase))) db.Remove(bed);
        foreach (var number in numbers.Where(number => room.Beds.All(b => !string.Equals(b.BedNumber, number, StringComparison.OrdinalIgnoreCase))))
            db.Add(new DormitoryBed { DormitoryRoomId = room.Id, BedNumber = number });
        await db.SaveChangesAsync(ct);
        return new Data(new { count = numbers.Count });
    }

    private string? ValidateBuilding(DormitoryBuildingRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Trim().Length > 30 || string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100) return SharedResourceText.Get(localizer, "DormitoryServices.Building.CodeNameLength");
        if (request.FloorCount is < 1 or > 100) return SharedResourceText.Get(localizer, "DormitoryServices.Building.FloorCountRange");
        if (!Enum.IsDefined(request.GenderPolicy)) return SharedResourceText.Get(localizer, "DormitoryServices.GenderPolicy.Invalid");
        return Normalize(request.Notes)?.Length > 500 ? "备注不能超过 500 个字符。" : null;
    }
    private string? ValidateRoom(DormitoryRoomRequest request, bool requireBedCount = true)
    {
        if (string.IsNullOrWhiteSpace(request.RoomNumber) || request.RoomNumber.Trim().Length > 30) return SharedResourceText.Get(localizer, "DormitoryServices.Room.NumberLength");
        if (request.Floor is < 1 or > 100) return SharedResourceText.Get(localizer, "DormitoryServices.Room.FloorRange");
        if (requireBedCount && request.BedCount is < 1 or > 20) return SharedResourceText.Get(localizer, "DormitoryServices.Room.BedCountRange");
        if (!Enum.IsDefined(request.GenderPolicy)) return SharedResourceText.Get(localizer, "DormitoryServices.GenderPolicy.Invalid");
        return Normalize(request.Notes)?.Length > 500 ? "备注不能超过 500 个字符。" : null;
    }
}
