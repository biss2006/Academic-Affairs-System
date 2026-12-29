using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using Jiaowu.Api.Modules.Dormitories.Application.Commands;
using Jiaowu.Api.Modules.Dormitories.Application.Queries;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryWorkbook;
using static Jiaowu.Api.Controllers.DormitoryResponses;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/dormitory-hygiene")]
public sealed class DormitoryHygieneController(AppDbContext db, ICurrentUserDataScope scope) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.DormitoryAdmin;
    private const string Viewers = Managers + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Counselor;

    [HttpGet("rooms")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetRooms(string? keyword = null, int page = 1, int pageSize = 30,
        CancellationToken ct = default) =>
        Map(await new HygieneQueries(db, scope).GetRooms(keyword, page, pageSize, ct));

    [HttpGet("batches")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetBatches(string? keyword = null, DormitoryHygieneBatchStatus? status = null,
        int page = 1, int pageSize = 20, CancellationToken ct = default) =>
        Map(await new HygieneQueries(db, scope).GetBatches(keyword, status, page, pageSize, ct));

    [HttpPost("batches")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateBatch(CreateDormitoryHygieneBatchRequest request, CancellationToken ct) =>
        Map(await new HygieneBatchCommands(db).CreateBatch(request, ct));

    [HttpPut("batches/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateBatch(Guid id, CreateDormitoryHygieneBatchRequest request,
        CancellationToken ct) =>
        Map(await new HygieneBatchCommands(db).UpdateBatch(id, request, ct));

    [HttpDelete("batches/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> DeleteBatch(Guid id, CancellationToken ct) =>
        Map(await new HygieneBatchCommands(db).DeleteBatch(id, ct));

    [HttpGet("batches/{id:guid}/scores")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetScores(Guid id, string? keyword = null, Guid? buildingId = null, int? floor = null,
        DormitoryHygieneGrade? grade = null, bool attentionOnly = false, int page = 1, int pageSize = 30,
        CancellationToken ct = default) =>
        Map(await new HygieneQueries(db, scope).GetScores(id, keyword, buildingId, floor, grade, attentionOnly, page, pageSize, ct));

    [HttpPut("batches/{id:guid}/scores")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpsertScores(Guid id, UpsertDormitoryHygieneScoresRequest request, CancellationToken ct) =>
        Map(await new HygieneScoreCommands(db).UpsertScores(id, request, ct));

    [HttpGet("batches/{id:guid}/template")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> DownloadTemplate(Guid id, CancellationToken ct)
    {
        var batch = await new HygieneQueries(db, scope).FindBatch(id, ct);
        if (batch is null) return NotFound();
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.GetDefault("ExcelImport.Templates.DormitoryHygieneSheet"),
            TabularExport.DefaultHeaders(ImportHeaderKeys), [],
            ["每项满分 20 分，总分由系统自动计算。", "宿舍楼与房间号必须和宿舍档案完全一致。", "是否违纪填写“是”或“否”，留空按“否”处理。"], validateTemplate: true);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Template(SharedResourceText.Get("Exports.FileNames.DormitoryHygiene"), ".xlsx", batch.Name));
    }

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        [.. ImportHeaderKeys.Take(2), "Floor", .. ImportHeaderKeys.Skip(2), "TotalScore", "Level"]);
    [HttpGet("export-columns")]
    [Authorize(Roles = Viewers)]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    [HttpGet("batches/{id:guid}/export.xlsx")]
    [Authorize(Roles = Viewers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> Export(Guid id, CancellationToken ct,
        Guid? buildingId = null, int? floor = null, string? columns = null, string? format = null)
    {
        var queries = new HygieneQueries(db, scope);
        var batch = await queries.FindBatch(id, ct);
        if (batch is null) return NotFound();
        var rows = await queries.ExportRows(id, ct, buildingId, floor);
        var headers = ExportHeaders;
        if (columns is not null || format is not null)
            return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.DormitoryHygiene"), headers, rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.DormitoryHygiene"), headers, rows);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.DormitoryHygiene"), ".xlsx", batch.Name));
    }

    [HttpPost("batches/{id:guid}/import")]
    [Authorize(Roles = Managers)]
    [TrackExcelImport("dormitory-hygiene", "batch", "id")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> Import(Guid id, IFormFile file, CancellationToken ct) =>
        Map(await new HygieneScoreCommands(db).Import(id, file, ct));

    [HttpPost("batches/{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken ct) =>
        Map(await new HygieneBatchCommands(db).Publish(id, ct));

    [HttpGet("calculations/options/{academicTermId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetCalculationOptions(Guid academicTermId, CancellationToken ct) =>
        Map(await new CalculationQueries(db).GetCalculationOptions(academicTermId, ct));

    [HttpGet("calculations")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetCalculations(Guid? academicTermId = null, int page = 1, int pageSize = 20,
        CancellationToken ct = default) =>
        Map(await new CalculationQueries(db).GetCalculations(academicTermId, page, pageSize, ct));

    [HttpGet("calculations/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetCalculation(Guid id, string? keyword = null, int page = 1, int pageSize = 50,
        CancellationToken ct = default) =>
        Map(await new CalculationQueries(db).GetCalculation(id, keyword, page, pageSize, ct));

    [HttpPost("calculations")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateCalculation(CreateDormitoryHygieneCalculationRequest request,
        CancellationToken ct) =>
        Map(await new CalculationCommands(db, scope).CreateCalculation(request, ct));

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken ct) =>
        Map(await new StudentHygieneQuery(db, scope).Mine(ct));
}
