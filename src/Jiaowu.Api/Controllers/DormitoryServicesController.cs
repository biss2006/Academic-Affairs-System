using System.Text.Json;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/dormitory-services")]
public sealed class DormitoryServicesController(
    AppDbContext db,
    ICurrentUserDataScope scope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private static readonly IReadOnlyDictionary<string, string> DormitoryServicesErrorKeys = new Dictionary<string, string>
    {
        ["Excel 中没有可导入的数据。"] = "DormitoryServices.Import.NoData",
        ["楼栋编码已经存在。"] = "DormitoryServices.Building.CodeExists",
        ["校区不存在。"] = "DormitoryServices.Campus.NotFound",
        ["宿舍楼不存在。"] = "DormitoryServices.Building.NotFound",
        ["该楼栋内已经存在此房间号。"] = "DormitoryServices.Room.NumberExists",
        ["床位应为 1 到 20 个不重复、长度不超过 20 的编号。"] = "DormitoryServices.Bed.NumberCountRange",
        ["不能删除已有学生入住的床位，请先办理调宿或退宿。"] = "DormitoryServices.Bed.OccupiedCannotDelete",
        ["年级、专业或班级筛选项过多。"] = "DormitoryServices.Filters.TooMany",
        ["请选择 1 到 2000 名待分配学生。"] = "DormitoryServices.Allocation.StudentCountRange",
        ["单次应提交 1 到 2000 条分配结果。"] = "DormitoryServices.Allocation.ResultCountRange",
        ["同一学生或床位不能在本次分配中重复。"] = "DormitoryServices.Allocation.DuplicateStudentOrBed",
        ["存在无效的学生或床位。"] = "DormitoryServices.Allocation.InvalidStudentOrBed",
        ["学生已经入住或床位已被占用，请刷新预览后重试。"] = "DormitoryServices.Allocation.OccupancyChanged",
        ["同一宿舍不能同时分配不同性别的学生。"] = "DormitoryServices.Allocation.MixedGenderRoom",
        ["分配结果包含性别不匹配的宿舍。"] = "DormitoryServices.Allocation.GenderMismatch",
        ["自动分配任务尚未完成或已经提交。"] = "DormitoryServices.Allocation.JobNotReady",
        ["该学生当前没有在住宿舍。"] = "DormitoryServices.Occupancy.NotHoused",
        ["目标床位不存在、已停用或已被占用。"] = "DormitoryServices.Bed.Unavailable",
        ["目标宿舍与学生性别不匹配。"] = "DormitoryServices.Room.GenderMismatch",
        ["当前账号未关联有效学生档案。"] = "DormitoryServices.StudentProfile.NotLinked",
        ["当前没有在住宿舍，不能提交调宿或退宿申请。"] = "DormitoryServices.Application.NoCurrentOccupancy",
        ["申请类型无效。"] = "DormitoryServices.Application.TypeInvalid",
        ["申请原因不能为空且不能超过 1000 个字符。"] = "DormitoryServices.Application.ReasonRequired",
        ["你已有一条正在办理的住宿申请。"] = "DormitoryServices.Application.AlreadyPending",
        ["申请当前状态不能进行辅导员审核。"] = "DormitoryServices.Application.NotAtCounselorReview",
        ["申请尚未通过辅导员审核。"] = "DormitoryServices.Application.CounselorApprovalRequired",
        ["学生住宿状态已变化，请核对后处理。"] = "DormitoryServices.Application.OccupancyChanged",
        ["批准调宿申请时必须选择目标床位。"] = "DormitoryServices.Application.TargetBedRequired",
        ["目标床位不可用。"] = "DormitoryServices.Application.TargetBedUnavailable",
        ["当前状态不能撤回申请。"] = "DormitoryServices.Application.CannotWithdraw",
        ["楼栋编码和名称不能为空且不能超过长度限制。"] = "DormitoryServices.Building.CodeNameLength",
        ["楼层数必须在 1 到 100 之间。"] = "DormitoryServices.Building.FloorCountRange",
        ["住宿性别规则无效。"] = "DormitoryServices.GenderPolicy.Invalid",
        ["房间号不能为空且不能超过 30 个字符。"] = "DormitoryServices.Room.NumberLength",
        ["楼层必须在 1 到 100 之间。"] = "DormitoryServices.Room.FloorRange",
        ["床位数必须在 1 到 20 之间。"] = "DormitoryServices.Room.BedCountRange",
    };

    private const int ProviderSafeIdBatchSize = 250;
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.DormitoryAdmin;
    private const string Viewers = Managers + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Counselor;
    private const string CounselorReviewers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Counselor;
    private CurrentUserScope DormitoryScope
    {
        get
        {
            var current = scope.Current;
            return current.IsInRole(SystemRoles.DormitoryAdmin) ? current with { Scope = DataScope.All } : current;
        }
    }
    private static readonly string[] ExcelHeaders = ["楼栋编码", "楼栋名称", "校区编码", "楼层数", "楼栋住宿性别", "楼栋状态",
        "房间号", "所在楼层", "房间住宿性别", "房间状态", "床位号", "床位状态", "入住学生学号", "入住日期", "备注"];

    [HttpGet("overview")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetOverview(CancellationToken ct)
    {
        var rooms = ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
        var allRooms = DormitoryScope.Scope == DataScope.All;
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
        var pendingApplications = await ApplyApplicationScope(db.DormitoryApplications.AsNoTracking())
            .CountAsync(x => x.Status == DormitoryApplicationStatus.Submitted || x.Status == DormitoryApplicationStatus.CounselorApproved, ct);
        var unassignedStudents = allRooms
            ? await db.Students.AsNoTracking().CountAsync(student => student.Status == StudentStatus.Active &&
                !db.DormitoryOccupancies.Any(occupancy => occupancy.StudentId == student.Id), ct)
            : 0;
        return Ok(new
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

    [HttpGet("buildings")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetBuildings(CancellationToken ct)
    {
        var scopedRooms = ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
        var allRooms = DormitoryScope.Scope == DataScope.All;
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
        return Ok(buildings);
    }

    [HttpGet("vacant-beds")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetVacantBeds(Guid? buildingId = null, int? floor = null, Guid? roomId = null,
        string? keyword = null, int page = 1, int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 10, 200);
        var scopedRooms = ApplyRoomScope(db.DormitoryRooms.AsNoTracking());
        var allRooms = DormitoryScope.Scope == DataScope.All;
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
        return Ok(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    [HttpGet("excel/template.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public IActionResult DownloadExcelTemplate()
    {
        var bytes = ExcelWorkbookHelper.Create("宿舍基础数据", ExcelHeaders, [],
        [
            "一行代表一个床位；同一楼栋、房间的信息请保持一致。楼栋编码、房间号和床位号共同定位床位。",
            "住宿性别填写“不限”“男生”或“女生”，状态填写“启用”或“停用”。",
            "入住学生学号和入住日期可留空；填写学号时会新增入住或将该学生调至目标床位。",
            "导入采用合并更新：文件中已有编码会更新，不存在则新增；未出现在文件中的楼栋、房间、床位和入住记录不会删除。",
            "整批数据先校验，任一行有误时均不会写入；单次最多 2000 行。"
        ], validateTemplate: true);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Template("宿舍基础数据与入住关系", ".xlsx"));
    }

    [HttpGet("excel/export-columns")]
    [Authorize(Roles = Managers)]
    public IActionResult ExportColumns() => Ok(ExcelHeaders);

    [HttpGet("excel/export.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> ExportExcel(CancellationToken ct, string? columns = null, string? format = null)
    {
        var rows = await db.DormitoryBeds.AsNoTracking().OrderBy(x => x.DormitoryRoom!.DormitoryBuilding!.Code)
            .ThenBy(x => x.DormitoryRoom!.RoomNumber).ThenBy(x => x.BedNumber)
            .Select(x => new object?[]
            {
                x.DormitoryRoom!.DormitoryBuilding!.Code, x.DormitoryRoom.DormitoryBuilding.Name,
                x.DormitoryRoom.DormitoryBuilding.Campus != null ? x.DormitoryRoom.DormitoryBuilding.Campus.Code : null,
                x.DormitoryRoom.DormitoryBuilding.FloorCount, GenderPolicyName(x.DormitoryRoom.DormitoryBuilding.GenderPolicy),
                x.DormitoryRoom.DormitoryBuilding.IsEnabled ? "启用" : "停用", x.DormitoryRoom.RoomNumber,
                x.DormitoryRoom.Floor, GenderPolicyName(x.DormitoryRoom.GenderPolicy), x.DormitoryRoom.IsEnabled ? "启用" : "停用",
                x.BedNumber, x.IsEnabled ? "启用" : "停用", x.Occupancy != null ? x.Occupancy.Student!.StudentNumber : null,
                x.Occupancy != null ? x.Occupancy.CheckInDate : null, x.DormitoryRoom.Notes
            }).ToListAsync(ct);
        if (columns is not null || format is not null)
            return TabularExport.Create(this, "宿舍基础数据", ExcelHeaders, rows.Cast<IReadOnlyList<object?>>().ToList(), columns, format);
        var bytes = ExcelWorkbookHelper.Create("宿舍基础数据", ExcelHeaders, rows);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.HousingDataAndAssignments"), ".xlsx"));
    }

    [HttpPost("excel/import.xlsx")]
    [Authorize(Roles = Managers)]
    [TrackExcelImport("dormitory", "allocation")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> ImportExcel(IFormFile file, CancellationToken ct)
    {
        IReadOnlyList<ExcelRow> rows;
        try { rows = await ExcelWorkbookHelper.ReadAsync(file, ExcelHeaders, ct); }
        catch (InvalidDataException exception) { return ValidationProblem(exception.Message); }
        if (rows.Count == 0) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Import.NoData"));

        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(async transaction =>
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
                return BadRequest(new ValidationProblemDetails { Title = SharedResourceText.Get(localizer, "DormitoryServices.Import.ValidationFailed"), Detail = string.Join("\n", errors.Take(50)) });
            }
            await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
            return Ok(new { CreatedBuildings = createdBuildings, CreatedRooms = createdRooms, CreatedBeds = createdBeds, Assigned = assigned, Updated = updated, Total = rows.Count });
        }, ct);
    }

    [HttpPost("buildings")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateBuilding(DormitoryBuildingRequest request, CancellationToken ct)
    {
        var error = ValidateBuilding(request);
        if (error is not null) return ValidationProblem(error);
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.DormitoryBuildings.AnyAsync(x => x.Code == code, ct)) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Building.CodeExists"));
        if (request.CampusId.HasValue && !await db.Campuses.AnyAsync(x => x.Id == request.CampusId, ct)) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Campus.NotFound"));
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
        return Ok(new { building.Id });
    }

    [HttpPut("buildings/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateBuilding(Guid id, DormitoryBuildingRequest request, CancellationToken ct)
    {
        var building = await db.DormitoryBuildings.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (building is null) return NotFound();
        var error = ValidateBuilding(request);
        if (error is not null) return ValidationProblem(error);
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.DormitoryBuildings.AnyAsync(x => x.Id != id && x.Code == code, ct)) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Building.CodeExists"));
        building.Code = code; building.Name = request.Name.Trim(); building.CampusId = request.CampusId;
        building.FloorCount = request.FloorCount; building.GenderPolicy = request.GenderPolicy;
        building.IsEnabled = request.IsEnabled; building.Notes = Normalize(request.Notes);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("rooms")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateRoom(DormitoryRoomRequest request, CancellationToken ct)
    {
        var error = ValidateRoom(request);
        if (error is not null) return ValidationProblem(error);
        var building = await db.DormitoryBuildings.FirstOrDefaultAsync(x => x.Id == request.BuildingId, ct);
        if (building is null) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Building.NotFound"));
        var roomNumber = request.RoomNumber.Trim();
        if (await db.DormitoryRooms.AnyAsync(x => x.DormitoryBuildingId == request.BuildingId && x.RoomNumber == roomNumber, ct))
            return ConflictProblem(SharedResourceText.Get("DormitoryServices.Room.NumberExists"));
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
        return Ok(new { room.Id });
    }

    [HttpPut("rooms/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateRoom(Guid id, DormitoryRoomRequest request, CancellationToken ct)
    {
        var room = await db.DormitoryRooms.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (room is null) return NotFound();
        var error = ValidateRoom(request, requireBedCount: false);
        if (error is not null) return ValidationProblem(error);
        if (await db.DormitoryRooms.AnyAsync(x => x.Id != id && x.DormitoryBuildingId == request.BuildingId && x.RoomNumber == request.RoomNumber.Trim(), ct))
            return ConflictProblem(SharedResourceText.Get("DormitoryServices.Room.NumberExists"));
        room.DormitoryBuildingId = request.BuildingId; room.RoomNumber = request.RoomNumber.Trim(); room.Floor = request.Floor;
        room.GenderPolicy = request.GenderPolicy; room.IsEnabled = request.IsEnabled; room.Notes = Normalize(request.Notes);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPut("rooms/{id:guid}/beds")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ReplaceBeds(Guid id, ReplaceDormitoryBedsRequest request, CancellationToken ct)
    {
        var room = await db.DormitoryRooms.Include(x => x.Beds).ThenInclude(x => x.Occupancy).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (room is null) return NotFound();
        var numbers = request.BedNumbers.Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        if (numbers.Count is < 1 or > 20 || numbers.Any(x => x.Length > 20) || numbers.Count != numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            return ValidationProblem(SharedResourceText.Get("DormitoryServices.Bed.NumberCountRange"));
        var removingOccupied = room.Beds.Any(bed => bed.Occupancy != null && !numbers.Contains(bed.BedNumber, StringComparer.OrdinalIgnoreCase));
        if (removingOccupied) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Bed.OccupiedCannotDelete"));
        foreach (var bed in room.Beds.Where(b => !numbers.Contains(b.BedNumber, StringComparer.OrdinalIgnoreCase))) db.Remove(bed);
        foreach (var number in numbers.Where(number => room.Beds.All(b => !string.Equals(b.BedNumber, number, StringComparison.OrdinalIgnoreCase))))
            db.Add(new DormitoryBed { DormitoryRoomId = room.Id, BedNumber = number });
        await db.SaveChangesAsync(ct);
        return Ok(new { count = numbers.Count });
    }

    [HttpGet("unassigned-students")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetUnassignedStudents(Guid? collegeId = null, Guid? majorId = null,
        Guid? classId = null, [FromQuery] int[]? grades = null, [FromQuery] Guid[]? majorIds = null,
        [FromQuery] Guid[]? classIds = null, Gender? gender = null, string? keyword = null, int page = 1, int pageSize = 50,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 10, 200);
        grades = grades?.Distinct().ToArray();
        majorIds = majorIds?.Distinct().ToArray();
        classIds = classIds?.Distinct().ToArray();
        if (grades?.Length > 100 || majorIds?.Length > 500 || classIds?.Length > 500)
            return ValidationProblem(SharedResourceText.Get("DormitoryServices.Filters.TooMany"));
        var source = db.Students.AsNoTracking().Where(x => x.Status == StudentStatus.Active &&
            !db.DormitoryOccupancies.Any(occupancy => occupancy.StudentId == x.Id));
        if (collegeId.HasValue) source = source.Where(x => x.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue) source = source.Where(x => x.AdministrativeClass!.MajorId == majorId);
        if (classId.HasValue) source = source.Where(x => x.AdministrativeClassId == classId);
        if (grades?.Length > 0) source = source.WhereIn(grades, x => x.AdministrativeClass!.Grade);
        if (majorIds?.Length > 0) source = source.WhereIn(majorIds, x => x.AdministrativeClass!.MajorId);
        if (classIds?.Length > 0) source = source.WhereIn(classIds, x => x.AdministrativeClassId);
        if (gender.HasValue) source = source.Where(x => x.Gender == gender);
        if (!string.IsNullOrWhiteSpace(keyword)) { keyword = keyword.Trim(); source = source.Where(x => x.StudentNumber.Contains(keyword) || x.Name.Contains(keyword)); }
        var total = await source.CountAsync(ct);
        var items = await source.OrderBy(x => x.AdministrativeClass!.MajorId).ThenBy(x => x.AdministrativeClassId).ThenBy(x => x.StudentNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentNumber,
                x.Name,
                x.Gender,
                x.AdministrativeClassId,
                ClassName = x.AdministrativeClass!.Name,
                MajorId = x.AdministrativeClass.MajorId,
                MajorName = x.AdministrativeClass.Major!.Name,
                CollegeId = x.AdministrativeClass.Major.CollegeId,
                CollegeName = x.AdministrativeClass.Major.College!.Name,
                Grade = x.AdministrativeClass.Grade
            }).ToListAsync(ct);
        return Ok(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    [HttpGet("unassigned-students/filter-options")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetUnassignedStudentFilterOptions(CancellationToken ct)
    {
        var classes = await db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.Students.Any(student => student.Status == StudentStatus.Active &&
                !db.DormitoryOccupancies.Any(occupancy => occupancy.StudentId == student.Id)))
            .OrderByDescending(x => x.Grade)
            .ThenBy(x => x.Major!.Name)
            .ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Code,
                x.Grade,
                x.MajorId,
                MajorName = x.Major!.Name
            })
            .ToListAsync(ct);
        var majors = classes
            .GroupBy(x => new { x.MajorId, x.MajorName })
            .Select(x => new { Id = x.Key.MajorId, Name = x.Key.MajorName })
            .OrderBy(x => x.Name)
            .ToList();
        return Ok(new
        {
            Grades = classes.Select(x => x.Grade).Distinct().OrderByDescending(x => x),
            Majors = majors,
            Classes = classes
        });
    }

    [HttpPost("allocations/preview")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> PreviewAllocation(DormitoryAllocationPreviewRequest request, CancellationToken ct)
    {
        var studentIds = request.StudentIds?.Distinct().ToArray() ?? [];
        var buildingIds = request.BuildingIds ?? [];
        if (studentIds.Length == 0 || studentIds.Length > 2000) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Allocation.StudentCountRange"));
        var batch = new DormitoryAllocationBatch
        {
            Name = $"宿舍自动分配预览 {DateTime.Now:yyyy-MM-dd HH:mm}",
            Mode = DormitoryAllocationMode.Automatic,
            Status = DormitoryAllocationBatchStatus.Queued,
            RequestedCount = studentIds.Length,
            CreatedByUserId = scope.Current.UserId,
            RequestPayload = JsonSerializer.Serialize(new DormitoryAllocationJobPayload(studentIds, buildingIds.ToArray()))
        };
        db.Add(batch);
        db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
            BackgroundJobKind.DormitoryAutomaticAllocation, batch.Id));
        await db.SaveChangesAsync(ct);
        return Accepted(new { JobId = batch.Id, batch.Status });
    }

    [HttpGet("allocations/jobs/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetAllocationJob(Guid id, CancellationToken ct)
    {
        var batch = await db.DormitoryAllocationBatches.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.Mode == DormitoryAllocationMode.Automatic &&
                x.CreatedByUserId == scope.Current.UserId, ct);
        if (batch is null) return NotFound();
        AllocationPreviewResult? result = null;
        if (batch.Status == DormitoryAllocationBatchStatus.PreviewReady && !string.IsNullOrWhiteSpace(batch.ResultPayload))
            result = JsonSerializer.Deserialize<AllocationPreviewResult>(batch.ResultPayload);
        return Ok(new
        {
            JobId = batch.Id,
            batch.Status,
            batch.RequestedCount,
            batch.ErrorMessage,
            Assignments = result?.Assignments ?? [],
            Unassigned = result?.Unassigned ?? []
        });
    }

    [HttpPost("allocations/commit")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CommitAllocation(CommitDormitoryAllocationRequest request, CancellationToken ct)
    {
        if (request.Assignments.Count == 0 || request.Assignments.Count > 2000) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Allocation.ResultCountRange"));
        if (request.Assignments.Select(x => x.StudentId).Distinct().Count() != request.Assignments.Count ||
            request.Assignments.Select(x => x.BedId).Distinct().Count() != request.Assignments.Count)
            return ValidationProblem(SharedResourceText.Get("DormitoryServices.Allocation.DuplicateStudentOrBed"));
        var studentIds = request.Assignments.Select(x => x.StudentId).ToArray();
        var bedIds = request.Assignments.Select(x => x.BedId).ToArray();
        var students = new Dictionary<Guid, Student>();
        foreach (var idBatch in studentIds.Distinct().Chunk(ProviderSafeIdBatchSize))
        {
            foreach (var student in await db.Students.AsNoTracking()
                         .WhereIn(idBatch, x => x.Id)
                         .ToListAsync(ct))
                students[student.Id] = student;
        }
        var beds = new Dictionary<Guid, DormitoryBed>();
        foreach (var idBatch in bedIds.Distinct().Chunk(ProviderSafeIdBatchSize))
        {
            foreach (var bed in await db.DormitoryBeds.AsNoTracking()
                         .Include(x => x.Occupancy)
                         .Include(x => x.DormitoryRoom)!.ThenInclude(x => x!.DormitoryBuilding)
                         .WhereIn(idBatch, x => x.Id)
                         .ToListAsync(ct))
                beds[bed.Id] = bed;
        }
        if (students.Count != studentIds.Length || beds.Count != bedIds.Length) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Allocation.InvalidStudentOrBed"));
        var alreadyOccupied = false;
        foreach (var idBatch in studentIds.Distinct().Chunk(ProviderSafeIdBatchSize))
        {
            if (!await db.DormitoryOccupancies.AsNoTracking().WhereIn(idBatch, x => x.StudentId).AnyAsync(ct))
                continue;
            alreadyOccupied = true;
            break;
        }
        if (alreadyOccupied || beds.Values.Any(x => x.Occupancy != null || !x.IsEnabled || !x.DormitoryRoom!.IsEnabled))
            return ConflictProblem(SharedResourceText.Get("DormitoryServices.Allocation.OccupancyChanged"));
        var roomGroups = request.Assignments.GroupBy(item => beds[item.BedId].DormitoryRoomId).ToList();
        var roomIds = roomGroups.Select(x => x.Key).ToArray();
        var existingGenderRows = new List<(Guid RoomId, Gender Gender)>();
        foreach (var idBatch in roomIds.Distinct().Chunk(ProviderSafeIdBatchSize))
        {
            var rows = await db.DormitoryOccupancies.AsNoTracking()
                .WhereIn(idBatch, x => x.DormitoryBed!.DormitoryRoomId)
                .Where(x => x.Student!.Gender != Gender.Unknown)
                .Select(x => new { RoomId = x.DormitoryBed!.DormitoryRoomId, x.Student!.Gender })
                .ToListAsync(ct);
            existingGenderRows.AddRange(rows.Select(x => (x.RoomId, x.Gender)));
        }
        var existingGendersByRoom = existingGenderRows.GroupBy(x => x.RoomId)
            .ToDictionary(x => x.Key, x => x.Select(v => v.Gender).Distinct().ToList());
        foreach (var roomGroup in roomGroups)
        {
            var incomingGenders = roomGroup.Select(item => students[item.StudentId].Gender)
                .Where(gender => gender != Gender.Unknown).Distinct().ToList();
            if (incomingGenders.Count > 1) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Allocation.MixedGenderRoom"));
            var existingGenders = existingGendersByRoom.GetValueOrDefault(roomGroup.Key) ?? [];
            foreach (var item in roomGroup)
            {
                var student = students[item.StudentId];
                var room = beds[item.BedId].DormitoryRoom!;
                if (!GenderAllowed(student.Gender, room) || !GenderCompatible(student.Gender, existingGenders.Concat(incomingGenders)))
                    return ValidationProblem(SharedResourceText.Get("DormitoryServices.Allocation.GenderMismatch"));
            }
        }
        DormitoryAllocationBatch batch;
        if (request.JobId.HasValue)
        {
            var existingBatch = await db.DormitoryAllocationBatches.FirstOrDefaultAsync(x => x.Id == request.JobId &&
                x.CreatedByUserId == scope.Current.UserId && x.Mode == DormitoryAllocationMode.Automatic, ct);
            if (existingBatch is null) return NotFound();
            batch = existingBatch;
            if (batch.Status != DormitoryAllocationBatchStatus.PreviewReady)
                return ConflictProblem(SharedResourceText.Get("DormitoryServices.Allocation.JobNotReady"));
            batch.Name = Normalize(request.Name) ?? batch.Name;
            batch.Status = DormitoryAllocationBatchStatus.Committed;
            batch.AssignedCount = request.Assignments.Count;
            batch.CompletedAt = DateTime.UtcNow;
        }
        else
        {
            batch = new DormitoryAllocationBatch
            {
                Name = Normalize(request.Name) ?? $"宿舍分配 {DateTime.Now:yyyy-MM-dd HH:mm}",
                Mode = request.Mode,
                Status = DormitoryAllocationBatchStatus.Committed,
                RequestedCount = request.Assignments.Count,
                AssignedCount = request.Assignments.Count,
                CreatedByUserId = scope.Current.UserId,
                CompletedAt = DateTime.UtcNow
            };
            db.Add(batch);
        }
        foreach (var item in request.Assignments)
        {
            db.Add(new DormitoryOccupancy { StudentId = item.StudentId, DormitoryBedId = item.BedId, CheckInDate = request.CheckInDate });
            db.Add(new DormitoryStayHistory
            {
                StudentId = item.StudentId,
                ToBedId = item.BedId,
                Action = DormitoryStayAction.CheckIn,
                EffectiveDate = request.CheckInDate,
                Reason = Normalize(request.Reason) ?? "批量宿舍分配",
                DormitoryAllocationBatchId = batch.Id,
                OperatedByUserId = scope.Current.UserId
            });
        }
        await db.SaveChangesAsync(ct);
        return Ok(new { batch.Id, batch.AssignedCount });
    }

    [HttpPost("occupancies/{studentId:guid}/transfer")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Transfer(Guid studentId, DormitoryTransferRequest request, CancellationToken ct)
    {
        var occupancy = await db.DormitoryOccupancies.FirstOrDefaultAsync(x => x.StudentId == studentId, ct);
        if (occupancy is null) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Occupancy.NotHoused"));
        var target = await db.DormitoryBeds.Include(x => x.Occupancy).Include(x => x.DormitoryRoom)!.ThenInclude(x => x!.DormitoryBuilding)
            .FirstOrDefaultAsync(x => x.Id == request.TargetBedId, ct);
        var student = await db.Students.FirstAsync(x => x.Id == studentId, ct);
        if (target is null || !target.IsEnabled || target.Occupancy != null) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Bed.Unavailable"));
        if (!GenderAllowed(student.Gender, target.DormitoryRoom!) ||
            !GenderCompatible(student.Gender, await CurrentRoomGenders(target.DormitoryRoomId, ct, studentId)))
            return ValidationProblem(SharedResourceText.Get("DormitoryServices.Room.GenderMismatch"));
        var fromBedId = occupancy.DormitoryBedId;
        occupancy.DormitoryBedId = target.Id;
        occupancy.CheckInDate = request.TransferDate;
        db.Add(new DormitoryStayHistory
        {
            StudentId = studentId,
            FromBedId = fromBedId,
            ToBedId = target.Id,
            Action = DormitoryStayAction.Transfer,
            EffectiveDate = request.TransferDate,
            Reason = Normalize(request.Reason),
            OperatedByUserId = scope.Current.UserId
        });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPut("occupancies/{studentId:guid}/check-in-date")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateCheckInDate(Guid studentId,
        UpdateDormitoryCheckInDateRequest request, CancellationToken ct)
    {
        var occupancy = await db.DormitoryOccupancies
            .FirstOrDefaultAsync(x => x.StudentId == studentId, ct);
        if (occupancy is null) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Occupancy.NotHoused"));
        var previousDate = occupancy.CheckInDate;
        occupancy.CheckInDate = request.CheckInDate;
        var history = await db.DormitoryStayHistories
            .Where(x => x.StudentId == studentId && x.ToBedId == occupancy.DormitoryBedId &&
                (x.Action == DormitoryStayAction.CheckIn || x.Action == DormitoryStayAction.Transfer))
            .OrderByDescending(x => x.OccurredAt)
            .FirstOrDefaultAsync(ct);
        if (history is not null) history.EffectiveDate = request.CheckInDate;
        await db.SaveChangesAsync(ct);
        return Ok(new
        {
            occupancy.StudentId,
            PreviousCheckInDate = previousDate,
            occupancy.CheckInDate,
            HistoryUpdated = history is not null
        });
    }

    [HttpGet("applications")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetApplications(DormitoryApplicationStatus? status = null,
        DormitoryApplicationType? type = null, int? page = null, int? pageSize = null,
        CancellationToken ct = default, Guid? id = null)
    {
        var source = ApplyApplicationScope(db.DormitoryApplications.AsNoTracking());
        if (id.HasValue) source = source.Where(x => x.Id == id.Value);
        if (status.HasValue) source = source.Where(x => x.Status == status.Value);
        if (type.HasValue) source = source.Where(x => x.Type == type.Value);
        var ordered = source.OrderByDescending(x => x.SubmittedAt).ThenByDescending(x => x.Id);
        var projection = ordered.Select(x => new
        {
            x.Id,
            x.Type,
            x.Status,
            x.Reason,
            x.SubmittedAt,
            x.StudentId,
            x.Student!.StudentNumber,
            StudentName = x.Student.Name,
            CollegeName = x.Student.AdministrativeClass!.Major!.College!.Name,
            ClassName = x.Student.AdministrativeClass.Name,
            Current = db.DormitoryBeds.Where(b => b.Id == x.CurrentBedId).Select(b => b.DormitoryRoom!.DormitoryBuilding!.Name + " " + b.DormitoryRoom.RoomNumber + "-" + b.BedNumber).FirstOrDefault(),
            PreferredBuildingName = x.PreferredBuilding != null ? x.PreferredBuilding.Name : null,
            PreferredRoomNumber = x.PreferredRoom != null ? x.PreferredRoom.RoomNumber : null,
            x.CounselorComment,
            x.CounselorReviewedAt,
            x.FinalComment,
            x.FinalReviewedAt,
            x.TargetBedId
        });
        if (!page.HasValue && !pageSize.HasValue) return Ok(await projection.ToListAsync(ct));
        var normalizedPage = Math.Max(1, page ?? 1);
        var normalizedPageSize = Math.Clamp(pageSize ?? 20, 1, 100);
        var total = await source.CountAsync(ct);
        var items = await projection.Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize).ToListAsync(ct);
        return Ok(new PagedResult<object>(items.Cast<object>().ToList(), total,
            normalizedPage, normalizedPageSize));
    }

    [HttpGet("applications/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyApplications(CancellationToken ct)
    {
        var studentId = await CurrentStudentId(ct);
        if (studentId is null) return ConflictProblem(SharedResourceText.Get("DormitoryServices.StudentProfile.NotLinked"));
        var items = await db.DormitoryApplications.AsNoTracking().Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.SubmittedAt).Select(x => new
            {
                x.Id,
                x.Type,
                x.Status,
                x.Reason,
                x.SubmittedAt,
                PreferredBuildingName = x.PreferredBuilding != null ? x.PreferredBuilding.Name : null,
                PreferredRoomNumber = x.PreferredRoom != null ? x.PreferredRoom.RoomNumber : null,
                x.CounselorComment,
                x.FinalComment,
                x.FinalReviewedAt
            }).ToListAsync(ct);
        return Ok(items);
    }

    [HttpPost("applications")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("DormitoryApplication")]
    public async Task<ActionResult> CreateApplication(CreateDormitoryApplicationRequest request, CancellationToken ct)
    {
        var studentId = await CurrentStudentId(ct);
        if (studentId is null) return ConflictProblem(SharedResourceText.Get("DormitoryServices.StudentProfile.NotLinked"));
        var occupancy = await db.DormitoryOccupancies.AsNoTracking().FirstOrDefaultAsync(x => x.StudentId == studentId, ct);
        if (occupancy is null) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Application.NoCurrentOccupancy"));
        if (!Enum.IsDefined(request.Type)) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Application.TypeInvalid"));
        var reason = Normalize(request.Reason);
        if (reason is null || reason.Length > 1000) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Application.ReasonRequired"));
        if (await db.DormitoryApplications.AnyAsync(x => x.StudentId == studentId &&
            (x.Status == DormitoryApplicationStatus.Submitted || x.Status == DormitoryApplicationStatus.CounselorApproved), ct))
            return ConflictProblem(SharedResourceText.Get("DormitoryServices.Application.AlreadyPending"));
        var application = new DormitoryApplication
        {
            StudentId = studentId.Value,
            Type = request.Type,
            CurrentBedId = occupancy.DormitoryBedId,
            PreferredBuildingId = request.Type == DormitoryApplicationType.Transfer ? request.PreferredBuildingId : null,
            PreferredRoomId = request.Type == DormitoryApplicationType.Transfer ? request.PreferredRoomId : null,
            Reason = reason
        };
        db.Add(application);
        await db.SaveChangesAsync(ct);
        return Ok(new { application.Id });
    }

    [HttpPost("applications/{id:guid}/counselor-review")]
    [Authorize(Roles = CounselorReviewers)]
    public async Task<ActionResult> CounselorReview(Guid id, DormitoryReviewRequest request, CancellationToken ct)
    {
        var application = await ApplyApplicationScope(db.DormitoryApplications).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (application is null) return NotFound();
        if (application.Status != DormitoryApplicationStatus.Submitted) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Application.NotAtCounselorReview"));
        application.Status = request.Approved ? DormitoryApplicationStatus.CounselorApproved : DormitoryApplicationStatus.Rejected;
        application.CounselorReviewedByUserId = scope.Current.UserId; application.CounselorReviewedAt = DateTime.UtcNow;
        application.CounselorComment = Normalize(request.Comment);
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "DormitoryApplication", ApprovalId = application.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = application.CounselorReviewedAt.Value, Approved = request.Approved, Comment = application.CounselorComment, Stage = "counselor" });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("applications/{id:guid}/final-review")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> FinalReview(Guid id, DormitoryFinalReviewRequest request, CancellationToken ct)
    {
        var application = await db.DormitoryApplications.Include(x => x.Student).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (application is null) return NotFound();
        if (application.Status != DormitoryApplicationStatus.CounselorApproved) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Application.CounselorApprovalRequired"));
        application.FinalReviewedByUserId = scope.Current.UserId; application.FinalReviewedAt = DateTime.UtcNow;
        application.FinalComment = Normalize(request.Comment);
        if (!request.Approved)
        {
            application.Status = DormitoryApplicationStatus.Rejected;
            db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "DormitoryApplication", ApprovalId = application.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = application.FinalReviewedAt.Value, Approved = false, Comment = application.FinalComment, Stage = "final" });
            await db.SaveChangesAsync(ct); return NoContent();
        }
        var occupancy = await db.DormitoryOccupancies.FirstOrDefaultAsync(x => x.StudentId == application.StudentId, ct);
        if (occupancy is null) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Application.OccupancyChanged"));
        var fromBedId = occupancy.DormitoryBedId;
        Guid? toBedId = null;
        if (application.Type == DormitoryApplicationType.Transfer)
        {
            if (!request.TargetBedId.HasValue) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Application.TargetBedRequired"));
            var target = await db.DormitoryBeds.Include(x => x.Occupancy).Include(x => x.DormitoryRoom)!.ThenInclude(x => x!.DormitoryBuilding)
                .FirstOrDefaultAsync(x => x.Id == request.TargetBedId, ct);
            if (target is null || target.Occupancy != null || !target.IsEnabled) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Application.TargetBedUnavailable"));
            if (!GenderAllowed(application.Student!.Gender, target.DormitoryRoom!) ||
                !GenderCompatible(application.Student.Gender, await CurrentRoomGenders(target.DormitoryRoomId, ct, application.StudentId)))
                return ValidationProblem(SharedResourceText.Get("DormitoryServices.Room.GenderMismatch"));
            occupancy.DormitoryBedId = target.Id; occupancy.CheckInDate = DateOnly.FromDateTime(DateTime.Today); toBedId = target.Id;
            application.TargetBedId = target.Id;
        }
        else db.Remove(occupancy);
        application.Status = DormitoryApplicationStatus.Approved;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "DormitoryApplication", ApprovalId = application.Id, ReviewerUserId = scope.Current.UserId, ReviewedAt = application.FinalReviewedAt.Value, Approved = true, Comment = application.FinalComment, Stage = "final" });
        db.Add(new DormitoryStayHistory
        {
            StudentId = application.StudentId,
            FromBedId = fromBedId,
            ToBedId = toBedId,
            Action = application.Type == DormitoryApplicationType.Transfer ? DormitoryStayAction.Transfer : DormitoryStayAction.Checkout,
            EffectiveDate = DateOnly.FromDateTime(DateTime.Today),
            Reason = application.Reason,
            DormitoryApplicationId = application.Id,
            OperatedByUserId = scope.Current.UserId
        });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("applications/{id:guid}/cancel")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> CancelApplication(Guid id, CancellationToken ct)
    {
        var studentId = await CurrentStudentId(ct);
        var application = await db.DormitoryApplications.FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, ct);
        if (application is null) return NotFound();
        if (application.Status != DormitoryApplicationStatus.Submitted) return ConflictProblem(SharedResourceText.Get("DormitoryServices.Application.CannotWithdraw"));
        application.Status = DormitoryApplicationStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [NonAction]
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

    private static bool GenderAllowed(Gender gender, DormitoryRoom room)
    {
        var policy = room.GenderPolicy != DormitoryGenderPolicy.Any ? room.GenderPolicy : room.DormitoryBuilding!.GenderPolicy;
        return policy == DormitoryGenderPolicy.Any ||
            policy == DormitoryGenderPolicy.Male && gender == Gender.Male ||
            policy == DormitoryGenderPolicy.Female && gender == Gender.Female;
    }

    private static bool GenderAllowed(Gender gender, DormitoryGenderPolicy roomPolicy, DormitoryGenderPolicy buildingPolicy)
    {
        var policy = roomPolicy != DormitoryGenderPolicy.Any ? roomPolicy : buildingPolicy;
        return policy == DormitoryGenderPolicy.Any ||
            policy == DormitoryGenderPolicy.Male && gender == Gender.Male ||
            policy == DormitoryGenderPolicy.Female && gender == Gender.Female;
    }

    private async Task<List<Gender>> CurrentRoomGenders(Guid roomId, CancellationToken ct, Guid? excludingStudentId = null) =>
        await db.DormitoryOccupancies.AsNoTracking()
            .Where(x => x.DormitoryBed!.DormitoryRoomId == roomId &&
                (!excludingStudentId.HasValue || x.StudentId != excludingStudentId.Value))
            .Select(x => x.Student!.Gender).Where(x => x != Gender.Unknown).Distinct().ToListAsync(ct);

    private static bool GenderCompatible(Gender gender, IEnumerable<Gender> roomGenders)
    {
        var genders = roomGenders.Where(x => x != Gender.Unknown).Distinct().ToList();
        return gender == Gender.Unknown ? genders.Count == 0 : genders.Count == 0 || genders.All(x => x == gender);
    }

    private static bool GenderCompatible(Gender gender, Gender? lockedGender) =>
        lockedGender is null || gender != Gender.Unknown && lockedGender == gender;

    private static Gender? FirstKnownGender(IEnumerable<Gender> genders)
    {
        foreach (var gender in genders)
            if (gender != Gender.Unknown)
                return gender;
        return null;
    }

    private sealed record AllocationStudentData(Guid Id, string StudentNumber, string Name, Gender Gender,
        Guid ClassId, string ClassName, Guid MajorId, string MajorName);
    private sealed record AllocationBedData(Guid BedId, Guid RoomId, string BedNumber, string RoomNumber,
        DormitoryGenderPolicy RoomGenderPolicy, string BuildingCode, string BuildingName,
        DormitoryGenderPolicy BuildingGenderPolicy);
    private sealed record AllocationOccupantData(Guid RoomId, Gender Gender, Guid MajorId, Guid ClassId);
    private sealed record AllocationRoom(Guid RoomId, string BuildingCode, string BuildingName, string RoomNumber,
        DormitoryGenderPolicy RoomGenderPolicy, DormitoryGenderPolicy BuildingGenderPolicy,
        IReadOnlyList<AllocationBedData> Beds);

    private IQueryable<DormitoryRoom> ApplyRoomScope(IQueryable<DormitoryRoom> source)
    {
        var current = DormitoryScope;
        if (current.Scope == DataScope.All) return source;
        if (current.Scope == DataScope.College)
            return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId));
        if (current.Scope == DataScope.Class)
            return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.AdministrativeClass!.CounselorUserId == current.UserId));
        return source.Where(x => x.Beds.Any(b => b.Occupancy != null && b.Occupancy.Student!.UserId == current.UserId));
    }

    private IQueryable<DormitoryApplication> ApplyApplicationScope(IQueryable<DormitoryApplication> source)
    {
        var current = DormitoryScope;
        if (current.Scope == DataScope.All) return source;
        if (current.Scope == DataScope.College) return source.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);
        if (current.Scope == DataScope.Class) return source.Where(x => x.Student!.AdministrativeClass!.CounselorUserId == current.UserId);
        return source.Where(x => x.Student!.UserId == current.UserId);
    }

    private async Task<Guid?> CurrentStudentId(CancellationToken ct) => await db.Students.Where(x => x.UserId == scope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
    private static string? ValidateBuilding(DormitoryBuildingRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Trim().Length > 30 || string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100) return "楼栋编码和名称不能为空且不能超过长度限制。";
        if (request.FloorCount is < 1 or > 100) return "楼层数必须在 1 到 100 之间。";
        if (!Enum.IsDefined(request.GenderPolicy)) return "住宿性别规则无效。";
        return Normalize(request.Notes)?.Length > 500 ? "备注不能超过 500 个字符。" : null;
    }
    private static string? ValidateRoom(DormitoryRoomRequest request, bool requireBedCount = true)
    {
        if (string.IsNullOrWhiteSpace(request.RoomNumber) || request.RoomNumber.Trim().Length > 30) return "房间号不能为空且不能超过 30 个字符。";
        if (request.Floor is < 1 or > 100) return "楼层必须在 1 到 100 之间。";
        if (requireBedCount && request.BedCount is < 1 or > 20) return "床位数必须在 1 到 20 之间。";
        if (!Enum.IsDefined(request.GenderPolicy)) return "住宿性别规则无效。";
        return Normalize(request.Notes)?.Length > 500 ? "备注不能超过 500 个字符。" : null;
    }
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string GenderPolicyName(DormitoryGenderPolicy value) => value switch
    {
        DormitoryGenderPolicy.Male => "男生",
        DormitoryGenderPolicy.Female => "女生",
        _ => "不限"
    };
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
    private string LocalizeDormitoryServicesMessage(string detail) =>
        DormitoryServicesErrorKeys.TryGetValue(detail, out var key) ? SharedResourceText.Get(localizer, key) : detail;

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails { Status = 409, Detail = LocalizeDormitoryServicesMessage(detail) });
    private ActionResult ValidationProblem(string detail) => BadRequest(new ValidationProblemDetails { Detail = LocalizeDormitoryServicesMessage(detail) });
}

public sealed record DormitoryBuildingRequest(string Code, string Name, Guid? CampusId, int FloorCount,
    DormitoryGenderPolicy GenderPolicy, bool IsEnabled, string? Notes);
public sealed record DormitoryRoomRequest(Guid BuildingId, string RoomNumber, int Floor, DormitoryGenderPolicy GenderPolicy,
    int BedCount, bool IsEnabled, string? Notes);
public sealed record ReplaceDormitoryBedsRequest(IReadOnlyList<string> BedNumbers);
public sealed record DormitoryAllocationPreviewRequest(IReadOnlyList<Guid> StudentIds, IReadOnlyList<Guid> BuildingIds);
public sealed record DormitoryAllocationJobPayload(Guid[] StudentIds, Guid[] BuildingIds);
public sealed record DormitoryAllocationSuggestion(Guid StudentId, string StudentNumber, string StudentName,
    string MajorName, string ClassName, Guid BedId, string BuildingName, string RoomNumber, string BedNumber, int MatchScore);
public sealed record AllocationPreviewResult(IReadOnlyList<DormitoryAllocationSuggestion> Assignments, IReadOnlyList<object> Unassigned, string? Error);
public sealed record DormitoryAllocationItem(Guid StudentId, Guid BedId);
public sealed record CommitDormitoryAllocationRequest(string? Name, DormitoryAllocationMode Mode, DateOnly CheckInDate,
    string? Reason, IReadOnlyList<DormitoryAllocationItem> Assignments, Guid? JobId = null);
public sealed record DormitoryTransferRequest(Guid TargetBedId, DateOnly TransferDate, string? Reason);
public sealed record UpdateDormitoryCheckInDateRequest(DateOnly CheckInDate);
public sealed record CreateDormitoryApplicationRequest(DormitoryApplicationType Type, Guid? PreferredBuildingId,
    Guid? PreferredRoomId, string Reason);
public sealed record DormitoryReviewRequest(bool Approved, string? Comment);
public sealed record DormitoryFinalReviewRequest(bool Approved, Guid? TargetBedId, string? Comment);
