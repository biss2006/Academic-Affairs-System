using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.PhysicalFitness.Contracts;
using Jiaowu.Api.Modules.PhysicalFitness.Application;
using Jiaowu.Api.Modules.PhysicalFitness.Application.Commands;
using Jiaowu.Api.Modules.PhysicalFitness.Application.Queries;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/physical-fitness")]
public sealed class PhysicalFitnessController(AppDbContext db, ICurrentUserDataScope scope) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.PhysicalEducationAdmin;
    private const string Viewers = Managers + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Counselor;

    private readonly FitnessQueries queries = new(db, scope);
    private readonly BatchCommands batches = new(db);
    private readonly RecordCommands records = new(db, scope);

    [HttpGet("batches")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetBatches(
        string? keyword = null,
        PhysicalTestBatchStatus? status = null,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken ct = default) =>
        Map(await queries.GetBatches(keyword, status, cursor, pageSize, ct));

    [HttpPost("batches")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateBatch(CreatePhysicalTestBatchRequest request, CancellationToken ct) =>
        Map(await batches.CreateBatch(request, ct));

    [HttpGet("batches/{id:guid}/records")]
    [Authorize(Roles = Viewers)]
    public async Task<ActionResult> GetRecords(
        Guid id,
        string? keyword = null,
        PhysicalTestRecordStatus? status = null,
        PhysicalTestGrade? grade = null,
        int? studentGrade = null,
        Guid? collegeId = null,
        Guid? majorId = null,
        Guid? administrativeClassId = null,
        bool attentionOnly = false,
        string? cursor = null,
        int pageSize = 30,
        CancellationToken ct = default) =>
        Map(await queries.GetRecords(id, keyword, status, grade, studentGrade, collegeId, majorId, administrativeClassId, attentionOnly, cursor, pageSize, ct));

    [HttpGet("batches/{id:guid}/record-filter-options")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetRecordFilterOptions(Guid id, CancellationToken ct) =>
        Map(await queries.GetRecordFilterOptions(id, ct));

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "Cohort", "College", "Major", "AdministrativeClass", "UniversityYear", "FitnessStatus",
        "StandardScore", "BonusScore", "CompositeScore", "ResultGrade", "SpecialReason", "Notes");

    [HttpGet("export-columns")]
    [Authorize(Roles = Managers)]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    [HttpGet("batches/{id:guid}/export.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportRecords(
        Guid id, string? keyword = null, PhysicalTestRecordStatus? status = null,
        PhysicalTestGrade? grade = null, int? studentGrade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null, bool attentionOnly = false,
        CancellationToken ct = default, string? columns = null, string? format = null)
    {
        var batch = await queries.FindBatch(id, ct);
        if (batch is null) return NotFound();
        var rows = await queries.ExportRows(id, keyword, status, grade, studentGrade, collegeId, majorId, administrativeClassId, attentionOnly, ct);
        if (columns is not null || format is not null)
            return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.FitnessResults"), ExportHeaders, rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.FitnessResults"),
            ExportHeaders,
            rows, [SharedResourceText.Get("Exports.Notes.PermittedAcrossPages")]);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.FitnessResults"), ".xlsx", batch.AcademicYear, batch.Name));
    }

    [HttpGet("students/lookup")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> LookupStudent([Required] string studentNumber, CancellationToken ct) =>
        Map(await queries.LookupStudent(studentNumber, ct));

    [HttpPut("batches/{id:guid}/records")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpsertRecords(Guid id, UpsertPhysicalTestRecordsRequest request, CancellationToken ct) =>
        Map(await records.UpsertRecords(id, request, ct));

    [HttpDelete("records/{recordId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> DeleteRecord(Guid recordId, CancellationToken ct) =>
        Map(await records.DeleteRecord(recordId, ct));

    [HttpGet("batches/{id:guid}/template")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> Template(Guid id, CancellationToken ct)
    {
        var batch = await queries.FindBatch(id, ct);
        if (batch is null) return NotFound();
        var bytes = FitnessWorkbook.Template(batch);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Template("体测数据", ".xlsx", batch.AcademicYear));
    }

    [HttpPost("batches/{id:guid}/import")]
    [Authorize(Roles = Managers)]
    [TrackExcelImport("physical-fitness", "batch", "id")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> Import(Guid id, IFormFile file, CancellationToken ct) =>
        Map(await records.Import(id, file, ct));

    [HttpPost("batches/{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken ct) =>
        Map(await batches.Publish(id, ct));

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken ct) =>
        Map(await queries.Mine(ct));

    private ActionResult Map(FitnessResult result) => result switch
    {
        FitnessResult.Data data => Ok(data.Value),
        FitnessResult.Created created => CreatedAtAction(nameof(GetRecords), new { id = created.Id }, new { created.Id }),
        FitnessResult.Invalid invalid => ValidationProblem(invalid.Detail),
        FitnessResult.InvalidFile file => ImportValidationProblem(file.Errors),
        FitnessResult.InvalidCursor cursor => BadRequest(cursor.Detail),
        FitnessResult.Blocked blocked => ConflictProblem(blocked.Detail),
        FitnessResult.Missing => NotFound(),
        FitnessResult.Deleted => NoContent(),
        _ => throw new InvalidOperationException()
    };

    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors)
    {
        foreach (var error in errors.Take(50)) ModelState.AddModelError("file", error);
        return ValidationProblem(ModelState);
    }

    private static ConflictObjectResult ConflictProblem(string message) => new(new ProblemDetails { Status = 409, Detail = message });
}
