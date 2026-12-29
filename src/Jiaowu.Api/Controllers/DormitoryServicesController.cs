using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using Jiaowu.Api.Modules.Dormitories.Application.Commands;
using Jiaowu.Api.Modules.Dormitories.Application.Queries;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryWorkbook;
using static Jiaowu.Api.Controllers.DormitoryResponses;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/dormitory-services")]
public sealed class DormitoryServicesController(
    AppDbContext db,
    ICurrentUserDataScope scope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.DormitoryAdmin;
    private const string Viewers = Managers + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Counselor;
    private const string CounselorReviewers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Counselor;

    [HttpGet("overview")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetOverview(CancellationToken ct) =>
        Map(await new HousingQueries(db, scope).GetOverview(ct));

    [HttpGet("buildings")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetBuildings(CancellationToken ct) =>
        Map(await new HousingQueries(db, scope).GetBuildings(ct));

    [HttpGet("vacant-beds")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetVacantBeds(Guid? buildingId = null, int? floor = null, Guid? roomId = null,
        string? keyword = null, int page = 1, int pageSize = 50, CancellationToken ct = default) =>
        Map(await new HousingQueries(db, scope).GetVacantBeds(buildingId, floor, roomId, keyword, page, pageSize, ct));

    [HttpGet("excel/template.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public IActionResult DownloadExcelTemplate()
    {
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.GetDefault("ExcelImport.Templates.HousingSheet"),
            TabularExport.DefaultHeaders(ExcelHeaderKeys), [],
        [
            "一行代表一个床位；同一楼栋、房间的信息请保持一致。楼栋编码、房间号和床位号共同定位床位。",
            "住宿性别填写“不限”“男生”或“女生”，状态填写“启用”或“停用”。",
            "入住学生学号和入住日期可留空；填写学号时会新增入住或将该学生调至目标床位。",
            "导入采用合并更新：文件中已有编码会更新，不存在则新增；未出现在文件中的楼栋、房间、床位和入住记录不会删除。",
            "整批数据先校验，任一行有误时均不会写入；单次最多 2000 行。"
        ], validateTemplate: true);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Template(SharedResourceText.Get("Exports.FileNames.HousingDataAndAssignments"), ".xlsx"));
    }

    [HttpGet("excel/export-columns")]
    [Authorize(Roles = Managers)]
    public IActionResult ExportColumns() => Ok(TabularExport.LocalizeHeaders(ExcelHeaderKeys));

    [HttpGet("excel/export.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> ExportExcel(CancellationToken ct, string? columns = null, string? format = null)
    {
        var rows = await new HousingExport(db).Rows(ct);
        var title = SharedResourceText.Get("Exports.Sheets.DormitoryData");
        var headers = TabularExport.LocalizeHeaders(ExcelHeaderKeys);
        if (columns is not null || format is not null)
            return TabularExport.Create(this, title, headers, rows.Cast<IReadOnlyList<object?>>().ToList(), columns, format);
        var bytes = ExcelWorkbookHelper.Create(title, headers, rows);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.HousingDataAndAssignments"), ".xlsx"));
    }

    [HttpPost("excel/import.xlsx")]
    [Authorize(Roles = Managers)]
    [TrackExcelImport("dormitory", "allocation")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> ImportExcel(IFormFile file, CancellationToken ct) =>
        Map(await new HousingImport(db, scope, localizer).ImportExcel(file, ct));

    [HttpPost("buildings")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateBuilding(DormitoryBuildingRequest request, CancellationToken ct) =>
        Map(await new BuildingCommands(db, localizer).CreateBuilding(request, ct));

    [HttpPut("buildings/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateBuilding(Guid id, DormitoryBuildingRequest request, CancellationToken ct) =>
        Map(await new BuildingCommands(db, localizer).UpdateBuilding(id, request, ct));

    [HttpPost("rooms")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateRoom(DormitoryRoomRequest request, CancellationToken ct) =>
        Map(await new BuildingCommands(db, localizer).CreateRoom(request, ct));

    [HttpPut("rooms/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateRoom(Guid id, DormitoryRoomRequest request, CancellationToken ct) =>
        Map(await new BuildingCommands(db, localizer).UpdateRoom(id, request, ct));

    [HttpPut("rooms/{id:guid}/beds")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ReplaceBeds(Guid id, ReplaceDormitoryBedsRequest request, CancellationToken ct) =>
        Map(await new BuildingCommands(db, localizer).ReplaceBeds(id, request, ct));

    [HttpGet("unassigned-students")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetUnassignedStudents(Guid? collegeId = null, Guid? majorId = null,
        Guid? classId = null, [FromQuery] int[]? grades = null, [FromQuery] Guid[]? majorIds = null,
        [FromQuery] Guid[]? classIds = null, Gender? gender = null, string? keyword = null, int page = 1, int pageSize = 50,
        CancellationToken ct = default) =>
        Map(await new AllocationQueries(db, scope).GetUnassignedStudents(collegeId, majorId, classId, grades, majorIds, classIds, gender, keyword, page, pageSize, ct));

    [HttpGet("unassigned-students/filter-options")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetUnassignedStudentFilterOptions(CancellationToken ct) =>
        Map(await new AllocationQueries(db, scope).GetUnassignedStudentFilterOptions(ct));

    [HttpPost("allocations/preview")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> PreviewAllocation(DormitoryAllocationPreviewRequest request, CancellationToken ct) =>
        Map(await new AllocationCommands(db, scope).PreviewAllocation(request, ct));

    [HttpGet("allocations/jobs/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetAllocationJob(Guid id, CancellationToken ct) =>
        Map(await new AllocationQueries(db, scope).GetAllocationJob(id, ct));

    [HttpPost("allocations/commit")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CommitAllocation(CommitDormitoryAllocationRequest request, CancellationToken ct) =>
        Map(await new AllocationCommands(db, scope).CommitAllocation(request, ct));

    [HttpPost("occupancies/{studentId:guid}/transfer")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Transfer(Guid studentId, DormitoryTransferRequest request, CancellationToken ct) =>
        Map(await new OccupancyCommands(db, scope).Transfer(studentId, request, ct));

    [HttpPut("occupancies/{studentId:guid}/check-in-date")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateCheckInDate(Guid studentId,
        UpdateDormitoryCheckInDateRequest request, CancellationToken ct) =>
        Map(await new OccupancyCommands(db, scope).UpdateCheckInDate(studentId, request, ct));

    [HttpGet("applications")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetApplications(DormitoryApplicationStatus? status = null,
        DormitoryApplicationType? type = null, int? page = null, int? pageSize = null,
        CancellationToken ct = default, Guid? id = null) =>
        Map(await new ApplicationQueries(db, scope).GetApplications(status, type, page, pageSize, ct, id));

    [HttpGet("applications/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyApplications(CancellationToken ct) =>
        Map(await new ApplicationQueries(db, scope).GetMyApplications(ct));

    [HttpPost("applications")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("DormitoryApplication")]
    public async Task<ActionResult> CreateApplication(CreateDormitoryApplicationRequest request, CancellationToken ct) =>
        Map(await new ApplicationCommands(db, scope, actor => new ApprovalReviewWriter(db, actor)).CreateApplication(request, ct));

    [HttpPost("applications/{id:guid}/counselor-review")]
    [Authorize(Roles = CounselorReviewers)]
    public async Task<ActionResult> CounselorReview(Guid id, DormitoryReviewRequest request, CancellationToken ct) =>
        Map(await new ApplicationCommands(db, scope, actor => new ApprovalReviewWriter(db, actor)).CounselorReview(id, request, ct));

    [HttpPost("applications/{id:guid}/final-review")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> FinalReview(Guid id, DormitoryFinalReviewRequest request, CancellationToken ct) =>
        Map(await new ApplicationCommands(db, scope, actor => new ApprovalReviewWriter(db, actor)).FinalReview(id, request, ct));

    [HttpPost("applications/{id:guid}/cancel")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> CancelApplication(Guid id, CancellationToken ct) =>
        Map(await new ApplicationCommands(db, scope, actor => new ApprovalReviewWriter(db, actor)).CancelApplication(id, ct));
}
