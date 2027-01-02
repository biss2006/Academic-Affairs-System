using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Plugins;
using Jiaowu.Api.Infrastructure.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.TeachingMonitoring.Application;
using Jiaowu.Api.Modules.TeachingMonitoring.Application.Commands;
using Jiaowu.Api.Modules.TeachingMonitoring.Application.Queries;
using Jiaowu.Api.Modules.TeachingMonitoring.Contracts;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = Managers)]
[Route("api/teaching-monitoring")]
public sealed class TeachingMonitoringController : ControllerBase
{
    private readonly MonitoringQueries queries;
    private readonly MonitoringCommands commands;

    private readonly PluginRuntimeService? plugins;
    private readonly MonitoringAccess access;

    public TeachingMonitoringController(AppDbContext db, ICurrentUserDataScope currentUserDataScope, PluginRuntimeService? plugins = null)
    {
        this.plugins = plugins;
        access = new MonitoringAccess(db, currentUserDataScope);
        queries = new MonitoringQueries(db, access);
        commands = new MonitoringCommands(db, access);
    }

    private const string Managers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Leader;

    [HttpGet]
    public async Task<ActionResult> GetOverview(
        Guid? academicTermId = null,
        Guid? collegeId = null,
        string? keyword = null,
        bool attentionOnly = false,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Ok(await queries.GetOverview(academicTermId, collegeId, keyword, attentionOnly, page, pageSize, cancellationToken));

    private async Task<bool> ExamsEnabled(CancellationToken ct) =>
        access.SchoolManager && plugins is not null && await plugins.IsEnabledAsync("mingxu.examinations", ct);

    [HttpGet("issues")]
    public async Task<ActionResult> GetIssues(Guid academicTermId, Guid? collegeId = null, string? keyword = null,
        string? kind = null, int page = 1, bool history = false, CancellationToken ct = default)
    {
        if (academicTermId == Guid.Empty || page is < 1 or > 100000 || keyword?.Length > 100 ||
            kind is not (null or "Teacher" or "Schedule" or "Room" or "Grade" or "Queue" or "StudentStatus" or "Capacity" or "ExamRoom" or "Invigilator"))
            return ValidationProblem(detail: SharedResourceText.Get("TeachingMonitoring.Issues.Invalid"));
        var exams = await ExamsEnabled(ct);
        if (history) return Ok(await queries.History(academicTermId, collegeId, keyword, kind, page, exams, ct));
        return Ok(await queries.Issues(academicTermId, collegeId, keyword, kind, page, exams, ct));
    }

    [HttpPost("issues/{taskId:guid}/notes")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin)]
    public async Task<ActionResult> RecordIssue(Guid taskId, IssueNoteRequest request, CancellationToken ct) =>
        Respond(await commands.RecordIssue(taskId, request, await ExamsEnabled(ct), ct));

    [HttpGet("trends")]
    public async Task<ActionResult> GetTrends(
        int termCount = 6,
        CancellationToken cancellationToken = default) =>
        Ok(await queries.GetTrends(termCount, cancellationToken));

    [HttpPut("settings/{academicTermId:guid}")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
    public async Task<ActionResult> SaveSetting(
        Guid academicTermId,
        TeachingMonitoringSettingRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.SaveSetting(academicTermId, request, cancellationToken));

    [HttpPost("{teachingTaskId:guid}/remind")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Remind(
        Guid teachingTaskId,
        TeachingMonitoringReminderRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Remind(teachingTaskId, request, cancellationToken));

    private ActionResult Respond(MonitoringResult result) => result switch
    {
        MonitoringResult.Saved { Setting: null } => NoContent(),
        MonitoringResult.Saved saved => Ok(saved.Setting),
        MonitoringResult.Missing => NotFound(),
        MonitoringResult.Conflict conflict => ConflictProblem(conflict.Detail),
        MonitoringResult.Invalid invalid => ValidationProblem(invalid.Detail),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        "Term", "College", "CourseCode", "CourseName", "TeachingClassNumber", "Teachers", "CourseGradeStatus",
        "LabProjectCount", "PublishedLabGradeCount");
    [HttpGet("export-columns")]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    [HttpGet("export")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> Export(
        Guid? academicTermId = null,
        Guid? collegeId = null,
        string? keyword = null,
        CancellationToken cancellationToken = default, string? columns = null, string? format = null,
        bool attentionOnly = false)
    {
        var data = await queries.ExportRows(academicTermId, collegeId, keyword, attentionOnly, cancellationToken);
        if (columns is not null || format is not null)
            return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.TeachingMonitoring"), ExportHeaders, data, columns, format);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.Sheets.TeachingMonitoring"),
            ExportHeaders,
            data,
            [SharedResourceText.Get("Exports.Notes.FilteredByAccess"), SharedResourceText.Get("Exports.Notes.TeachingClassLimit")]);
        return File(bytes, ExcelWorkbookHelper.ContentType, $"{SharedResourceText.Get("Exports.Sheets.TeachingMonitoring")}-{DateTime.Now:yyyyMMddHHmmss}.xlsx");
    }

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get("TeachingMonitoring.Messages.OperationFailed"),
        Detail = detail,
        Status = StatusCodes.Status409Conflict
    });
}
