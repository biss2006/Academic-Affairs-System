using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Jiaowu.Api.Modules.Experiments.Application;
using Jiaowu.Api.Modules.Experiments.Application.Commands;
using Jiaowu.Api.Modules.Experiments.Application.Queries;
using Jiaowu.Api.Modules.Experiments.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/experiment-grades")]
public sealed class ExperimentGradesController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string Managers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Teacher;

    private const string Reviewers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private const string Publishers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private ExperimentScoreAccess Access => new(db, currentUserDataScope.Current);
    private ExperimentGradeReviewCommand ReviewCommand => new(db, currentUserDataScope.Current);
    private ExperimentScoreQueries Queries => new(db, Access);
    private ExperimentScoreCommands Commands => new(db, Access);
    private ExperimentScoreFiles Files => new(db, Access);

    private ActionResult Respond(ExperimentResult result) => result.Status switch
    {
        ExperimentStatus.Found when result.Value is ScoreFile file =>
            File(file.Bytes, ExcelWorkbookHelper.ContentType, file.Name),
        ExperimentStatus.Found when result.Value is ScoreTable table =>
            TabularExport.Create(this, table.Title, table.Headers, table.Rows, table.Columns, table.Format),
        ExperimentStatus.Found => Ok(result.Value),
        ExperimentStatus.Created => Created(string.Empty, result.Value),
        ExperimentStatus.Updated => NoContent(),
        ExperimentStatus.Forbidden => Forbid(),
        ExperimentStatus.Missing => NotFound(),
        ExperimentStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail),
        ExperimentStatus.Invalid when result.Value is IReadOnlyList<string> errors => ImportValidationProblem(errors),
        ExperimentStatus.Invalid when result.Detail is { } detail => base.ValidationProblem(detail: detail),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    [HttpGet("management")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetManagement(
        Guid? academicTermId,
        ExperimentGradeSheetStatus? status,
        Guid? collegeId = null,
        string? keyword = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default,
        Guid? sheetId = null) =>
        Respond(await Queries.GetManagement(academicTermId, status, collegeId, keyword, page, pageSize, cancellationToken, sheetId));

    [HttpGet("teaching-tasks/{teachingTaskId:guid}/export.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> ExportTeachingTaskScores(
        Guid teachingTaskId,
        CancellationToken cancellationToken, bool columnsOnly = false, string? columns = null, string? format = null) =>
        Respond(await Files.ExportTeachingTaskScores(teachingTaskId, cancellationToken, columnsOnly, columns, format));

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMine(CancellationToken cancellationToken) =>
        Respond(await Queries.GetMine(cancellationToken));

    [HttpPost("sheets")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateSheet(
        ExperimentGradeSheetRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Commands.CreateSheet(request, cancellationToken));

    [HttpGet("sheets/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetSheet(
        Guid id,
        int recordPage = 1,
        int recordPageSize = 50,
        string? studentKeyword = null,
        CancellationToken cancellationToken = default) =>
        Respond(await Queries.GetSheet(id, recordPage, recordPageSize, studentKeyword, cancellationToken));

    [HttpPut("sheets/{id:guid}/settings")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateSettings(
        Guid id,
        ExperimentGradeSettingsRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Commands.UpdateSettings(id, request, cancellationToken));

    [HttpPut("sheets/{id:guid}/records")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateRecords(
        Guid id,
        ExperimentGradeRecordsRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Commands.UpdateRecords(id, request, cancellationToken));

    [HttpGet("sheets/{id:guid}/template")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> DownloadTemplate(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await Files.DownloadTemplate(id, cancellationToken));

    [HttpPost("sheets/{id:guid}/import")]
    [Authorize(Roles = Managers)]
    [TrackExcelImport("experiment-grades", "sheet", "id")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> ImportRecords(
        Guid id,
        IFormFile file,
        CancellationToken cancellationToken) =>
        Respond(await new ExperimentScoreImport(db, Access).ImportRecords(id, file, cancellationToken));

    [HttpPost("sheets/{id:guid}/sync-participants")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> SyncParticipants(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await Commands.SyncParticipants(id, cancellationToken));

    [HttpPost("sheets/{id:guid}/submit")]
    [Authorize(Roles = Managers)]
    [ApprovalWindow("ExperimentGradeSheet")]
    public async Task<ActionResult> Submit(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await Commands.Submit(id, cancellationToken));

    [HttpPost("sheets/{id:guid}/approve")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> Approve(
        Guid id,
        CancellationToken cancellationToken) =>
        this.ApprovalResponse(await ReviewCommand.ReviewAsync(id, true, null, cancellationToken), ConflictProblem);

    [HttpPost("sheets/{id:guid}/return")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> Return(
        Guid id,
        ExperimentGradeReviewRequest request,
        CancellationToken cancellationToken) =>
        this.ApprovalResponse(await ReviewCommand.ReviewAsync(id, false, request.Comment, cancellationToken), ConflictProblem);

    [HttpPost("sheets/{id:guid}/publish")]
    [Authorize(Roles = Publishers)]
    public async Task<ActionResult> Publish(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await Commands.Publish(id, cancellationToken));

    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors)
    {
        foreach (var error in errors.Take(50)) ModelState.AddModelError("file", error);
        if (errors.Count > 50)
            ModelState.AddModelError("file", SharedResourceText.Get(localizer, "ExperimentGrades.Import.MoreErrors", errors.Count - 50));
        return ValidationProblem(ModelState);
    }

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "ExperimentGrades.Errors.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}
