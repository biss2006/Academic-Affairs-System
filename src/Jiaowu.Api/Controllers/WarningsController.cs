using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.Warnings.Application;
using Jiaowu.Api.Modules.Warnings.Application.Commands;
using Jiaowu.Api.Modules.Warnings.Application.Queries;
using Jiaowu.Api.Modules.Warnings.Contracts;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/warnings")]
public sealed class WarningsController : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;
    private readonly WarningQueries queries;
    private readonly RiskCaseQueries cases;
    private readonly WarningCommands commands;
    private readonly WarningDetection detection;

    public WarningsController(AppDbContext db, ICurrentUserDataScope scope)
    {
        var access = new WarningAccess(db, scope);
        queries = new WarningQueries(db, access);
        cases = new RiskCaseQueries(db, access);
        commands = new WarningCommands(db, access);
        detection = new WarningDetection(db);
    }

    // ═══════════ Rules (admin) ═══════════
    [HttpGet("rules")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetRules(Guid academicTermId, CancellationToken ct) =>
        Ok(await queries.GetRules(academicTermId, ct));

    [HttpPut("rules")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> SaveRules(Guid academicTermId, List<WarningRuleDto> rules, CancellationToken ct) =>
        Respond(await commands.SaveRules(academicTermId, rules, ct));

    // ═══════════ Detection + Records ═══════════
    [HttpPost("detect")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> DetectWarnings(Guid academicTermId, CancellationToken ct)
    {
        var summary = await detection.DetectAsync(academicTermId, ct);
        if (summary.RuleCount == 0)
            return Ok(new { Generated = 0, Message = SharedResourceText.Get("Warnings.Messages.NoActiveRules") });
        return Ok(new { summary.Generated, summary.FollowUpTasks, Unassigned = summary.Generated - summary.FollowUpTasks });
    }

    [HttpGet("records")]
    [Authorize(Roles = Managers + "," + SystemRoles.Counselor)]
    public async Task<ActionResult<CursorPagedResult<WarningRecordListItem>>> GetRecords(
        Guid? academicTermId,
        WarningType? type,
        string? keyword = null,
        int? grade = null,
        Guid? collegeId = null,
        Guid? majorId = null,
        Guid? administrativeClassId = null,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        if (pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("CourseAdjustments.PageSize.Range"));
        if (!CursorToken.TryDecode<WarningQueries.WarningCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get("Warnings.Messages.InvalidCursor"));
        return Ok(await queries.GetRecords(academicTermId, type, keyword, grade, collegeId, majorId,
            administrativeClassId, after, pageSize, ct));
    }

    [HttpGet("records/filter-options")]
    [Authorize(Roles = Managers + "," + SystemRoles.Counselor)]
    public async Task<ActionResult> GetRecordFilterOptions(Guid? academicTermId, CancellationToken ct) =>
        Ok(await queries.GetRecordFilterOptions(academicTermId, ct));

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "Cohort", "College", "Major", "AdministrativeClass", "WarningType", "Status",
        "TriggerValue", "Details", "AcknowledgedAt", "AcknowledgmentNotes", "CreatedAt");

    [HttpGet("records/export-columns")]
    [Authorize(Roles = Managers + "," + SystemRoles.Counselor)]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    [HttpGet("records/export.xlsx")]
    [Authorize(Roles = Managers + "," + SystemRoles.Counselor)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportRecords(
        Guid? academicTermId, WarningType? type, string? keyword = null, int? grade = null,
        Guid? collegeId = null, Guid? majorId = null, Guid? administrativeClassId = null,
        CancellationToken ct = default, string? columns = null, string? format = null)
    {
        var rows = await queries.ExportRows(academicTermId, type, keyword, grade, collegeId, majorId,
            administrativeClassId, ct);
        if (columns is not null || format is not null)
            return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.AcademicWarnings"), ExportHeaders, rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.AcademicWarnings"),
            ExportHeaders,
            rows, [SharedResourceText.Get("Exports.Notes.PermittedAcrossPages")]);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.AcademicWarnings"), ".xlsx"));
    }

    // ═══════════ Student ═══════════
    [HttpGet("my-warnings")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyWarnings(CancellationToken ct) =>
        Respond(await cases.GetMyWarnings(ct));

    [HttpGet("my-risk-cases")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyRiskCases(CancellationToken ct) =>
        Respond(await cases.GetMyRiskCases(ct));

    [HttpPost("{id:guid}/acknowledge")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Acknowledge(Guid id, [FromBody] AckBody body, CancellationToken ct) =>
        Respond(await commands.Acknowledge(id, body, ct));

    // ═══════════ Confidential risk disposition ═══════════
    [HttpGet("risk-cases")]
    [Authorize(Roles = Managers + "," + SystemRoles.Counselor)]
    public async Task<ActionResult> GetRiskCases(
        bool mineOnly = false, int? page = null, int? pageSize = null,
        CancellationToken ct = default) =>
        Respond(await cases.GetRiskCases(mineOnly, page, pageSize, ct));

    [HttpGet("risk-cases/{id:guid}")]
    [Authorize(Roles = Managers + "," + SystemRoles.Counselor)]
    public async Task<ActionResult> GetRiskCase(Guid id, CancellationToken ct) =>
        Respond(await cases.GetRiskCase(id, ct));

    [HttpPut("risk-cases/{id:guid}")]
    [Authorize(Roles = Managers + "," + SystemRoles.Counselor)]
    public async Task<ActionResult> UpdateRiskCase(Guid id, [FromBody] UpdateAcademicRiskCaseBody body, CancellationToken ct) =>
        Respond(await commands.UpdateRiskCase(id, body, ct));

    [HttpPost("risk-cases/{id:guid}/entries")]
    [Authorize(Roles = Managers + "," + SystemRoles.Counselor)]
    public async Task<ActionResult> AddRiskCaseEntry(Guid id, [FromBody] CreateAcademicRiskCaseEntryBody body, CancellationToken ct) =>
        Respond(await commands.AddRiskCaseEntry(id, body, ct));

    private ActionResult Respond(WarningResult result) => result switch
    {
        WarningResult.Data data => Ok(data.Value),
        WarningResult.Saved => NoContent(),
        WarningResult.Missing => NotFound(),
        WarningResult.Denied => Forbid(),
        WarningResult.Unlinked => StudentNotFound(),
        WarningResult.Invalid error => ValidationProblem(error.Detail),
        WarningResult.Conflict error => ConflictProblem(error.Detail),
        WarningResult.BadRule error => BadRequest(new ProblemDetails
        {
            Title = error.Title, Status = StatusCodes.Status400BadRequest
        }),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private ActionResult StudentNotFound() => Conflict(new ProblemDetails { Title = SharedResourceText.Get("Warnings.Messages.StudentRecordNotLinked"), Status = 409 });
    private ActionResult ConflictProblem(string d) => Conflict(new ProblemDetails { Title = SharedResourceText.Get("Warnings.Messages.OperationFailed"), Detail = d, Status = 409 });
}
