using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Graduation.Application;
using Jiaowu.Api.Modules.Graduation.Application.Commands;
using Jiaowu.Api.Modules.Graduation.Application.Queries;
using Jiaowu.Api.Modules.Graduation.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/degree-awards")]
public sealed class DegreeAwardsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private const string Managers =
        SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;
    private const string Reviewers = Managers + "," + SystemRoles.CollegeAdmin;

    private readonly DegreeAwardQueries queries = new(db, currentUserDataScope);
    private readonly DegreeAwardCommands commands = new(db, currentUserDataScope);

    [HttpGet("batches")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> GetBatches(CancellationToken token) =>
        Respond(await queries.GetBatches(token));

    [HttpGet("batches/{id:guid}")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> GetBatch(
        Guid id,
        [FromQuery] string? cursor = null,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? keyword = null,
        [FromQuery] DegreeAwardConclusion? conclusion = null,
        [FromQuery] int? grade = null,
        [FromQuery] Guid? collegeId = null,
        [FromQuery] Guid? majorId = null,
        [FromQuery] Guid? administrativeClassId = null,
        CancellationToken token = default) =>
        Respond(await queries.GetBatch(id, cursor, pageSize, keyword, conclusion, grade, collegeId, majorId, administrativeClassId, token));

    [HttpPost("batches")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Create(
        DegreeAwardBatchRequest request,
        CancellationToken token) =>
        Respond(await commands.Create(request, token));

    [HttpPost("batches/{id:guid}/calculate")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> QueueCalculation(Guid id, CancellationToken token) =>
        Respond(await commands.QueueCalculation(id, token));

    [NonAction]
    public async Task<ActionResult> CalculateNow(Guid id, CancellationToken token) =>
        Respond(await new DegreeAwardCalculation(db).CalculateAsync(id, false, token));

    [HttpPut("results/{id:guid}")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> Review(
        Guid id,
        DegreeAwardDecisionRequest request,
        CancellationToken token) =>
        Respond(await commands.Review(id, request, token));

    [HttpPost("batches/{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken token) =>
        Respond(await commands.Publish(id, token));

    [HttpDelete("batches/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken token) =>
        Respond(await commands.Delete(id, token));

    [HttpGet("batches/{id:guid}/export.xlsx")]
    [Authorize(Roles = Reviewers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> Export(
        Guid id,
        [FromQuery] string? keyword,
        [FromQuery] DegreeAwardConclusion? conclusion,
        [FromQuery] int? grade,
        [FromQuery] Guid? collegeId,
        [FromQuery] Guid? majorId,
        [FromQuery] Guid? administrativeClassId,
        CancellationToken token, string? columns = null, string? format = null)
    {
        var data = await queries.Export(id, keyword, conclusion, grade, collegeId, majorId, administrativeClassId, token);
        if (data is null) return NotFound();
        var exportRows = data.Rows;
        if (columns is not null || format is not null)
            return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.DegreeAwards"), ExportHeaders, exportRows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.DegreeAwards"),
            ExportHeaders,
            exportRows);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.DegreeAwards"), ".xlsx", data.GraduationYear.ToString(), data.EnrollmentYear.ToString()));
    }

    [HttpGet("my-result")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyResult(CancellationToken token) =>
        Respond(await queries.GetMyResult(token));

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "College", "Major", "Class", "AverageGradePoint", "Conclusion", "RuleNotes",
        "ManualReview", "ManualReviewComment", "DegreeThesisStatus", "DegreeThesisTitle", "DegreeThesisScore");

    [HttpGet("export-columns")]
    [Authorize(Roles = Reviewers)]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    private ActionResult Respond(GraduationResult result) => result.Status switch
    {
        GraduationStatus.Found => Ok(result.Value),
        GraduationStatus.Created => Created(string.Empty, result.Value),
        GraduationStatus.Queued => Accepted(result.Value),
        GraduationStatus.Saved => NoContent(),
        GraduationStatus.Missing => NotFound(),
        GraduationStatus.Forbidden => Forbid(),
        GraduationStatus.Invalid => BadRequest(result.Detail),
        GraduationStatus.Conflict => ConflictProblem(result.Detail!),
        _ => throw new InvalidOperationException()
    };

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get("DegreeAwards.Messages.OperationFailed"),
        Detail = detail,
        Status = StatusCodes.Status409Conflict
    });
}
