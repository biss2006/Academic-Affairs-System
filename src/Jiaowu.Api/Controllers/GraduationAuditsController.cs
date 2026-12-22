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
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/graduation-audits")]
public sealed class GraduationAuditsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string Managers =
        SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;
    private const string Reviewers =
        Managers + "," + SystemRoles.CollegeAdmin;

    private readonly GraduationAuditQueries queries = new(db, currentUserDataScope);
    private readonly GraduationAuditCommands commands = new(db, currentUserDataScope);

    [HttpGet("batches")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> GetBatches(CancellationToken token) =>
        Respond(await queries.GetBatches(token));

    [HttpGet("batches/{id:guid}")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> GetBatch(
        Guid id,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? keyword = null,
        [FromQuery] GraduationAuditConclusion? conclusion = null,
        [FromQuery] int? grade = null,
        [FromQuery] Guid? collegeId = null,
        [FromQuery] Guid? majorId = null,
        [FromQuery] Guid? administrativeClassId = null,
        CancellationToken token = default) =>
        Respond(await queries.GetBatch(id, page, pageSize, keyword, conclusion, grade, collegeId, majorId, administrativeClassId, token));

    [HttpPost("batches")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateBatch(
        GraduationAuditBatchRequest request,
        CancellationToken token) =>
        Respond(await commands.CreateBatch(request, token));

    [HttpPost("batches/{id:guid}/calculate")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> QueueCalculation(Guid id, CancellationToken token) =>
        Respond(await commands.QueueCalculation(id, token));

    [NonAction]
    public async Task<ActionResult> CalculateNow(Guid id, CancellationToken token) =>
        Respond(await new GraduationAuditCalculation(db).CalculateAsync(id, false, token));

    [HttpPut("results/{id:guid}")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> ReviewResult(
        Guid id,
        GraduationAuditDecisionRequest request,
        CancellationToken token) =>
        Respond(await commands.ReviewResult(id, request, token));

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
        [FromQuery] GraduationAuditConclusion? conclusion,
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
            return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.GraduationAudit"), ExportHeaders, exportRows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.GraduationAudit"),
            ExportHeaders,
            exportRows);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.GraduationAudit"), ".xlsx", data.GraduationYear.ToString(), data.EnrollmentYear.ToString()));
    }

    [HttpGet("my-result")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyResult(CancellationToken token) =>
        Respond(await queries.GetMyResult(token));

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "College", "Major", "Class", "RequiredCredits", "EarnedCredits",
        "RequiredCourseCompletion", "UnresolvedFailures", "MissingCourses", "Conclusion", "ManualReview",
        "ManualReviewComment");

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
        GraduationStatus.Invalid => base.ValidationProblem(detail: result.Detail),
        GraduationStatus.Conflict => ConflictProblem(result.Detail!),
        _ => throw new InvalidOperationException()
    };

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get(localizer, "GraduationAudits.Errors.Title"),
        Detail = detail,
        Status = StatusCodes.Status409Conflict
    });
}
