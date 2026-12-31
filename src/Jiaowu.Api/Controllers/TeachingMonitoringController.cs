using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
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

    public TeachingMonitoringController(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
    {
        var access = new MonitoringAccess(db, currentUserDataScope);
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
