using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.Examinations.Application;
using Jiaowu.Api.Modules.Examinations.Application.Commands;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Modules.Examinations.Contracts;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/other-exams")]
public sealed class OtherExamsController(AppDbContext db, ICurrentUserDataScope scope) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;

    private readonly OtherExamQueries queries = new(db, scope);
    private readonly OtherExamCommands commands = new(db);

    [HttpGet("batches")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetBatches(
        string? keyword = null,
        OtherExamBatchStatus? status = null,
        OtherExamMetricKind? metricKind = null,
        DateOnly? examDateFrom = null,
        DateOnly? examDateTo = null,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken ct = default) =>
        Respond(await queries.GetBatchesAsync(keyword, status, metricKind, examDateFrom, examDateTo, cursor, pageSize, ct));

    [HttpPost("batches")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateBatch(CreateOtherExamRequest request, CancellationToken ct) =>
        Respond(await commands.CreateBatchAsync(request, ct));

    [HttpGet("students/lookup")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> LookupStudent(string studentNumber, CancellationToken ct) =>
        Respond(await queries.LookupStudentAsync(studentNumber, ct));

    [HttpGet("batches/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetBatch(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null,
        string? cursor = null, int pageSize = 30, CancellationToken ct = default) =>
        Respond(await queries.GetBatchAsync(id, keyword, grade, collegeId, majorId, administrativeClassId, cursor, pageSize, ct));

    [HttpGet("batches/{id:guid}/result-filter-options")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetResultFilterOptions(Guid id, CancellationToken ct) =>
        Respond(await queries.GetResultFilterOptionsAsync(id, ct));

    [HttpGet("batches/{id:guid}/export.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportResults(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? administrativeClassId = null,
        CancellationToken ct = default, string? columns = null, string? format = null)
    {
        var data = await queries.ExportResultsAsync(id, keyword, grade, collegeId, majorId, administrativeClassId, ct);
        if (data is null) return NotFound();
        var rows = data.Rows;
        if (columns is not null || format is not null)
            return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.OtherExamResults"), ExportHeaders, rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.OtherExamResults"),
            ExportHeaders,
            rows, [SharedResourceText.Get("Exports.Notes.FilteredAcrossPages")]);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.OtherExamResults"), ".xlsx", data.Name, data.Date.ToString("yyyyMMdd")));
    }

    [HttpPut("batches/{id:guid}/results")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ReplaceResults(Guid id, ReplaceOtherExamResultsRequest request, CancellationToken ct) =>
        Respond(await commands.ReplaceResultsAsync(id, request, ct));

    [HttpGet("batches/{id:guid}/template")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> DownloadTemplate(Guid id, CancellationToken ct)
    {
        var batch = await queries.TemplateAsync(id, ct);
        if (batch is null) return NotFound();
        return File(OtherExamWorkbook.Create(batch), ExcelWorkbookHelper.ContentType,
            DownloadFileName.Template(SharedResourceText.Get("Exports.FileNames.OtherExamResults"), ".xlsx", batch.ExamCode ?? batch.Name));
    }

    [HttpPost("batches/{id:guid}/import")]
    [Authorize(Roles = Managers)]
    [TrackExcelImport("other-exams", "batch", "id")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> Import(Guid id, IFormFile file, CancellationToken ct) =>
        Respond(await commands.ImportAsync(id, file, ct));

    [HttpPost("batches/{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken ct) =>
        Respond(await commands.PublishAsync(id, ct));

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken ct) =>
        Respond(await queries.MineAsync(ct));

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "Cohort", "College", "Major", "AdministrativeClass", "Attempts", "Score", "Level",
        "PassResult", "Notes");

    [HttpGet("export-columns")]
    [Authorize(Roles = Managers)]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    private ActionResult Respond(ExamResult result) => result.Status switch
    {
        ExamStatus.Found or ExamStatus.Updated => Ok(result.Value),
        ExamStatus.Missing when result.Detail.Length > 0 => NotFound(new ProblemDetails { Detail = result.Detail, Status = 404 }),
        ExamStatus.Missing => NotFound(),
        ExamStatus.Invalid when result.Value is IReadOnlyList<string> errors => ImportValidationProblem(errors),
        ExamStatus.Invalid when result.Value is string cursorError => BadRequest(cursorError),
        ExamStatus.Invalid => ValidationProblem(result.Detail),
        ExamStatus.Conflict => new ConflictObjectResult(new ProblemDetails { Status = 409, Detail = result.Detail }),
        _ => throw new InvalidOperationException()
    };

    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors)
    {
        foreach (var error in errors.Take(50)) ModelState.AddModelError("file", error);
        return ValidationProblem(ModelState);
    }
}
