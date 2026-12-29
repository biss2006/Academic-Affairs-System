using Microsoft.Extensions.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;
using static Jiaowu.Api.Modules.Dormitories.Domain.DormitoryRules;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryWorkbook;

namespace Jiaowu.Api.Modules.Dormitories.Application.Commands;

internal sealed class HousingImport(AppDbContext db, ICurrentUserDataScope scope, IStringLocalizer<SharedResource>? localizer)
{
    public async Task<DormitoryResult> ImportExcel(IFormFile file, CancellationToken ct)
    {
        IReadOnlyList<ExcelRow> rows;
        try { rows = await ExcelWorkbookHelper.ReadAsync(file, TabularExport.DefaultHeaders(ExcelHeaderKeys), ct, localizedHeaderKeys: ExcelHeaderKeys); }
        catch (InvalidDataException exception) { return new Invalid(exception.Message); }
        if (rows.Count == 0) return new Invalid(SharedResourceText.Get("DormitoryServices.Import.NoData"));

        return await db.ExecuteInRetriableTransactionAsync<DormitoryResult>(async transaction =>
        {
            var errors = new List<string>();
            var campuses = await db.Campuses.AsNoTracking().ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, ct);
            var students = await db.Students.Include(x => x.AdministrativeClass).ToDictionaryAsync(x => x.StudentNumber, StringComparer.OrdinalIgnoreCase, ct);
            var buildings = await db.DormitoryBuildings.ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, ct);
            var rooms = await db.DormitoryRooms.Include(x => x.DormitoryBuilding).ToListAsync(ct);
            var beds = await db.DormitoryBeds.Include(x => x.Occupancy).ToListAsync(ct);
            var occupancies = await db.DormitoryOccupancies.ToDictionaryAsync(x => x.StudentId, ct);
            var seenBeds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenStudents = new HashSet<Guid>();
            var createdBuildings = 0; var createdRooms = 0; var createdBeds = 0; var assigned = 0; var updated = 0;

            foreach (var row in rows)
            {
                var buildingCode = row["楼栋编码"].Trim().ToUpperInvariant();
                var buildingName = row["楼栋名称"].Trim();
                var roomNumber = row["房间号"].Trim();
                var bedNumber = row["床位号"].Trim();
                if (buildingCode.Length is 0 or > 30 || buildingName.Length is 0 or > 100 || roomNumber.Length is 0 or > 30 || bedNumber.Length is 0 or > 20)
                { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.RequiredIdentifiers"))); continue; }
                var key = $"{buildingCode}\u001f{roomNumber}\u001f{bedNumber}";
                if (!seenBeds.Add(key)) { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.DuplicateBed"))); continue; }
                if (!TryPositiveInt(row["楼层数"], 100, out var floorCount) || !TryPositiveInt(row["所在楼层"], 100, out var floor))
                { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.FloorOutOfRange"))); continue; }
                if (!TryGenderPolicy(row["楼栋住宿性别"], out var buildingGender) || !TryGenderPolicy(row["房间住宿性别"], out var roomGender))
                { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.InvalidGenderPolicy"))); continue; }
                if (!TryEnabled(row["楼栋状态"], out var buildingEnabled) || !TryEnabled(row["房间状态"], out var roomEnabled) || !TryEnabled(row["床位状态"], out var bedEnabled))
                { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.InvalidState"))); continue; }
                Guid? campusId = null;
                var campusCode = row["校区编码"];
                if (campusCode.Length > 0)
                {
                    if (!campuses.TryGetValue(campusCode, out var campus)) { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.CampusNotFound", campusCode))); continue; }
                    campusId = campus.Id;
                }
                if (!buildings.TryGetValue(buildingCode, out var building))
                {
                    building = new DormitoryBuilding { Code = buildingCode, Name = buildingName, FloorCount = floorCount };
                    db.Add(building); buildings[buildingCode] = building; createdBuildings++;
                }
                else updated++;
                building.Name = buildingName; building.CampusId = campusId; building.FloorCount = floorCount;
                building.GenderPolicy = buildingGender; building.IsEnabled = buildingEnabled;
                var room = rooms.FirstOrDefault(x => x.DormitoryBuildingId == building.Id && string.Equals(x.RoomNumber, roomNumber, StringComparison.OrdinalIgnoreCase));
                if (room is null)
                {
                    room = new DormitoryRoom { DormitoryBuildingId = building.Id, RoomNumber = roomNumber, Floor = floor };
                    db.Add(room); rooms.Add(room); createdRooms++;
                }
                room.DormitoryBuilding = building;
                room.Floor = floor; room.GenderPolicy = roomGender; room.IsEnabled = roomEnabled; room.Notes = Normalize(row["备注"]);
                var bed = beds.FirstOrDefault(x => x.DormitoryRoomId == room.Id && string.Equals(x.BedNumber, bedNumber, StringComparison.OrdinalIgnoreCase));
                if (bed is null)
                {
                    bed = new DormitoryBed { DormitoryRoomId = room.Id, BedNumber = bedNumber };
                    db.Add(bed); beds.Add(bed); createdBeds++;
                }
                bed.IsEnabled = bedEnabled;
                var studentNumber = row["入住学生学号"];
                if (studentNumber.Length == 0) continue;
                if (!students.TryGetValue(studentNumber, out var student)) { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.StudentNotFound", studentNumber))); continue; }
                if (!seenStudents.Add(student.Id)) { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.DuplicateStudent", studentNumber))); continue; }
                if (!bedEnabled || !roomEnabled || !buildingEnabled) { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.DisabledAssignment"))); continue; }
                if (bed.Occupancy is not null && bed.Occupancy.StudentId != student.Id) { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.BedOccupied"))); continue; }
                if (!GenderAllowed(student.Gender, room)) { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.GenderPolicyMismatch"))); continue; }
                var checkInDate = DateOnly.FromDateTime(DateTime.Today);
                if (row["入住日期"].Length > 0 && !DateOnly.TryParse(row["入住日期"], out checkInDate)) { errors.Add(SharedResourceText.Get("ExcelImport.Row.Detail", row.RowNumber, SharedResourceText.Get("DormitoryServices.Import.InvalidCheckInDate"))); continue; }
                if (occupancies.TryGetValue(student.Id, out var occupancy))
                {
                    if (occupancy.DormitoryBedId != bed.Id)
                    {
                        db.Add(new DormitoryStayHistory
                        {
                            StudentId = student.Id,
                            FromBedId = occupancy.DormitoryBedId,
                            ToBedId = bed.Id,
                            Action = DormitoryStayAction.Transfer,
                            EffectiveDate = checkInDate,
                            Reason = "Excel 批量调宿",
                            OperatedByUserId = scope.Current.UserId
                        });
                        occupancy.DormitoryBedId = bed.Id; assigned++;
                    }
                    occupancy.CheckInDate = checkInDate;
                }
                else
                {
                    occupancy = new DormitoryOccupancy { StudentId = student.Id, DormitoryBedId = bed.Id, CheckInDate = checkInDate };
                    db.Add(occupancy); occupancies[student.Id] = occupancy; bed.Occupancy = occupancy; assigned++;
                    db.Add(new DormitoryStayHistory
                    {
                        StudentId = student.Id,
                        ToBedId = bed.Id,
                        Action = DormitoryStayAction.CheckIn,
                        EffectiveDate = checkInDate,
                        Reason = "Excel 批量分配",
                        OperatedByUserId = scope.Current.UserId
                    });
                }
            }
            var studentsById = students.Values.ToDictionary(x => x.Id);
            foreach (var roomGroup in occupancies.Values.GroupBy(x => beds.First(b => b.Id == x.DormitoryBedId).DormitoryRoomId))
            {
                var room = rooms.First(x => x.Id == roomGroup.Key);
                var residentStudents = roomGroup.Select(x => studentsById[x.StudentId]).ToList();
                if (residentStudents.Select(x => x.Gender).Distinct().Count() > 1)
                    errors.Add(SharedResourceText.Get("DormitoryServices.Import.MixedRoom", room.DormitoryBuilding!.Name, room.RoomNumber));
                if (residentStudents.Any(x => !GenderAllowed(x.Gender, room)))
                    errors.Add(SharedResourceText.Get("DormitoryServices.Import.IncompatibleRoom", room.DormitoryBuilding!.Name, room.RoomNumber));
            }
            if (errors.Count > 0)
            {
                await transaction.RollbackAsync(ct);
                return new Invalid(string.Join("\n", errors.Take(50)), SharedResourceText.Get(localizer, "DormitoryServices.Import.ValidationFailed"));
            }
            await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
            return new Data(new { CreatedBuildings = createdBuildings, CreatedRooms = createdRooms, CreatedBeds = createdBeds, Assigned = assigned, Updated = updated, Total = rows.Count });
        }, ct);
    }

    private static bool TryGenderPolicy(string value, out DormitoryGenderPolicy result)
    {
        result = value.Trim() switch { "" or "不限" => DormitoryGenderPolicy.Any, "男" or "男生" => DormitoryGenderPolicy.Male, "女" or "女生" => DormitoryGenderPolicy.Female, _ => (DormitoryGenderPolicy)(-1) };
        return Enum.IsDefined(result);
    }
    private static bool TryEnabled(string value, out bool result)
    {
        var normalized = value.Trim();
        result = normalized is "" or "启用" or "是" or "1" or "true" or "TRUE";
        return result || normalized is "停用" or "否" or "0" or "false" or "FALSE";
    }
    private static bool TryPositiveInt(string value, int maximum, out int result) =>
        int.TryParse(value, out result) && result >= 1 && result <= maximum;
}
