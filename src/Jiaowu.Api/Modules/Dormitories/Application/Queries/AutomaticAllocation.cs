using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Domain.DormitoryRules;
using static Jiaowu.Api.Modules.Dormitories.Application.AllocationLimits;

namespace Jiaowu.Api.Modules.Dormitories.Application.Queries;

internal sealed class AutomaticAllocation(AppDbContext db)
{
    public async Task<AllocationPreviewResult> BuildAutomaticAssignments(Guid[] studentIds, IReadOnlyList<Guid> buildingIds, CancellationToken ct)
    {
        var students = new List<AllocationStudentData>(studentIds.Length);
        foreach (var idBatch in studentIds.Distinct().Chunk(ProviderSafeIdBatchSize))
        {
            var rows = await db.Students.AsNoTracking()
                .Where(x => x.Status == StudentStatus.Active &&
                    !db.DormitoryOccupancies.Any(o => o.StudentId == x.Id))
                .WhereIn(idBatch, x => x.Id)
                .Select(x => new AllocationStudentData(x.Id, x.StudentNumber, x.Name, x.Gender,
                    x.AdministrativeClassId, x.AdministrativeClass!.Name, x.AdministrativeClass.MajorId,
                    x.AdministrativeClass.Major!.Name))
                .ToListAsync(ct);
            students.AddRange(rows);
        }
        if (students.Count != studentIds.Length) return new([], [], "部分学生不存在、不是在籍状态或已经分配宿舍。");
        var bedSource = db.DormitoryBeds.AsNoTracking()
            .Where(x => x.IsEnabled && x.Occupancy == null && x.DormitoryRoom!.IsEnabled && x.DormitoryRoom.DormitoryBuilding!.IsEnabled);
        var beds = new List<AllocationBedData>();
        if (buildingIds.Count == 0)
        {
            beds.AddRange(await ProjectAllocationBeds(bedSource).ToListAsync(ct));
        }
        else
        {
            foreach (var idBatch in buildingIds.Distinct().Chunk(ProviderSafeIdBatchSize))
                beds.AddRange(await ProjectAllocationBeds(
                    bedSource.WhereIn(idBatch, x => x.DormitoryRoom!.DormitoryBuildingId)).ToListAsync(ct));
        }
        beds = beds.OrderBy(x => x.BuildingCode).ThenBy(x => x.RoomNumber).ThenBy(x => x.BedNumber).ToList();
        var roomIds = beds.Select(x => x.RoomId).Distinct().ToArray();
        var occupantRows = new List<AllocationOccupantData>();
        foreach (var idBatch in roomIds.Chunk(ProviderSafeIdBatchSize))
        {
            occupantRows.AddRange(await db.DormitoryOccupancies.AsNoTracking()
                .WhereIn(idBatch, x => x.DormitoryBed!.DormitoryRoomId)
                .Select(x => new AllocationOccupantData(x.DormitoryBed!.DormitoryRoomId, x.Student!.Gender,
                    x.Student.AdministrativeClass!.MajorId, x.Student.AdministrativeClassId))
                .ToListAsync(ct));
        }
        var currentOccupants = occupantRows.GroupBy(x => x.RoomId).ToDictionary(x => x.Key, x => x.ToList());
        // 同一房间内所有床位对同一学生的匹配分数相同，因此按“房间”而非“床位”聚合，
        // 每个房间只保留第一个可用床位，将单学生的候选扫描从 O(床位数) 降为 O(房间数)。
        var rooms = beds.GroupBy(x => x.RoomId)
            .Select(group => new AllocationRoom(group.Key,
                group.First().BuildingCode, group.First().BuildingName, group.First().RoomNumber,
                group.First().RoomGenderPolicy, group.First().BuildingGenderPolicy,
                group.OrderBy(x => x.BedNumber).ToList()))
            .OrderBy(x => x.BuildingCode).ThenBy(x => x.RoomNumber)
            .ToList();
        var currentMajorCounts = currentOccupants.ToDictionary(x => x.Key,
            x => x.Value.GroupBy(o => o.MajorId).ToDictionary(g => g.Key, g => g.Count()));
        var currentClassCounts = currentOccupants.ToDictionary(x => x.Key,
            x => x.Value.GroupBy(o => o.ClassId).ToDictionary(g => g.Key, g => g.Count()));
        var currentCounts = currentOccupants.ToDictionary(x => x.Key, x => x.Value.Count);
        var currentLockedGenders = currentOccupants.ToDictionary(x => x.Key,
            x => FirstKnownGender(x.Value.Select(o => o.Gender)));
        var virtualMajorCounts = new Dictionary<Guid, Dictionary<Guid, int>>();
        var virtualClassCounts = new Dictionary<Guid, Dictionary<Guid, int>>();
        var virtualCounts = new Dictionary<Guid, int>();
        var virtualLockedGenders = new Dictionary<Guid, Gender?>();
        var remainingByRoom = rooms.ToDictionary(x => x.RoomId, x => x.Beds.Count);
        var assignments = new List<DormitoryAllocationSuggestion>();
        var unassigned = new List<object>();
        var reservedBeds = new HashSet<Guid>();
        foreach (var student in students.OrderBy(x => x.Gender).ThenBy(x => x.MajorId).ThenBy(x => x.ClassId).ThenBy(x => x.StudentNumber))
        {
            AllocationRoom? bestRoom = null;
            var bestScore = int.MinValue;
            foreach (var room in rooms)
            {
                if (remainingByRoom.GetValueOrDefault(room.RoomId) == 0) continue;
                if (!GenderAllowed(student.Gender, room.RoomGenderPolicy, room.BuildingGenderPolicy)) continue;
                if (!GenderCompatible(student.Gender, currentLockedGenders.GetValueOrDefault(room.RoomId))) continue;
                if (!GenderCompatible(student.Gender, virtualLockedGenders.GetValueOrDefault(room.RoomId))) continue;
                var majorCount = (currentMajorCounts.GetValueOrDefault(room.RoomId)?.GetValueOrDefault(student.MajorId) ?? 0)
                    + (virtualMajorCounts.GetValueOrDefault(room.RoomId)?.GetValueOrDefault(student.MajorId) ?? 0);
                var classCount = (currentClassCounts.GetValueOrDefault(room.RoomId)?.GetValueOrDefault(student.ClassId) ?? 0)
                    + (virtualClassCounts.GetValueOrDefault(room.RoomId)?.GetValueOrDefault(student.ClassId) ?? 0);
                var occupantCount = currentCounts.GetValueOrDefault(room.RoomId) + virtualCounts.GetValueOrDefault(room.RoomId);
                var score = majorCount * 1000 + classCount * 100 + occupantCount * 10;
                if (score <= bestScore) continue;
                bestScore = score;
                bestRoom = room;
            }
            if (bestRoom is null)
            {
                unassigned.Add(new { student.Id, student.StudentNumber, student.Name, Reason = "没有符合性别约束的空床位" });
                continue;
            }
            var bed = bestRoom.Beds.First(x => !reservedBeds.Contains(x.BedId));
            assignments.Add(new DormitoryAllocationSuggestion(student.Id, student.StudentNumber, student.Name,
                student.MajorName, student.ClassName, bed.BedId,
                bestRoom.BuildingName, bestRoom.RoomNumber, bed.BedNumber, bestScore));
            reservedBeds.Add(bed.BedId);
            remainingByRoom[bestRoom.RoomId]--;
            virtualCounts[bestRoom.RoomId] = virtualCounts.GetValueOrDefault(bestRoom.RoomId) + 1;
            if (!virtualMajorCounts.TryGetValue(bestRoom.RoomId, out var majorCounts)) virtualMajorCounts[bestRoom.RoomId] = majorCounts = [];
            majorCounts[student.MajorId] = majorCounts.GetValueOrDefault(student.MajorId) + 1;
            if (!virtualClassCounts.TryGetValue(bestRoom.RoomId, out var classCounts)) virtualClassCounts[bestRoom.RoomId] = classCounts = [];
            classCounts[student.ClassId] = classCounts.GetValueOrDefault(student.ClassId) + 1;
            if (student.Gender != Gender.Unknown && !virtualLockedGenders.ContainsKey(bestRoom.RoomId))
                virtualLockedGenders[bestRoom.RoomId] = student.Gender;
        }
        return new(assignments, unassigned, null);
    }

    private static IQueryable<AllocationBedData> ProjectAllocationBeds(IQueryable<DormitoryBed> source) =>
        source.Select(x => new AllocationBedData(x.Id, x.DormitoryRoomId, x.BedNumber,
            x.DormitoryRoom!.RoomNumber, x.DormitoryRoom.GenderPolicy,
            x.DormitoryRoom.DormitoryBuilding!.Code, x.DormitoryRoom.DormitoryBuilding.Name,
            x.DormitoryRoom.DormitoryBuilding.GenderPolicy));

    private sealed record AllocationStudentData(Guid Id, string StudentNumber, string Name, Gender Gender,
        Guid ClassId, string ClassName, Guid MajorId, string MajorName);
    private sealed record AllocationBedData(Guid BedId, Guid RoomId, string BedNumber, string RoomNumber,
        DormitoryGenderPolicy RoomGenderPolicy, string BuildingCode, string BuildingName,
        DormitoryGenderPolicy BuildingGenderPolicy);
    private sealed record AllocationOccupantData(Guid RoomId, Gender Gender, Guid MajorId, Guid ClassId);
    private sealed record AllocationRoom(Guid RoomId, string BuildingCode, string BuildingName, string RoomNumber,
        DormitoryGenderPolicy RoomGenderPolicy, DormitoryGenderPolicy BuildingGenderPolicy,
        IReadOnlyList<AllocationBedData> Beds);
}
