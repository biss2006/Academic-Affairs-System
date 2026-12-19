using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Modules.Grades.Application;
using Jiaowu.Api.Modules.Grades.Application.Commands;
using Jiaowu.Api.Modules.Grades.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/grades")]
public sealed class GradesController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IAppCache? cache = null,
    StudentAcademicStatisticsService? studentAcademicStatistics = null,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string SheetUsers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Counselor + "," +
        SystemRoles.Teacher;

    private const string Reviewers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private const string ExportUsers = Reviewers + "," + SystemRoles.Teacher;

    private const string Publishers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin;

    private const string StatisticsUsers =
        SheetUsers + "," + SystemRoles.Leader + "," + SystemRoles.Student;

    [HttpGet("sheets")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> GetSheets(
        Guid? academicTermId,
        GradeSheetStatus? status,
        string? keyword = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default,
        Guid? collegeId = null,
        string? teacherKeyword = null,
        string? classKeyword = null,
        Guid? sheetId = null,
        bool? isArchived = null,
        Guid? taskId = null)
    {
        return Ok(await SheetQueries.ListAsync(academicTermId, status, keyword, page, pageSize, cancellationToken,
            collegeId, teacherKeyword, classKeyword, sheetId, isArchived, taskId));
    }

    [HttpPost("sheets")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> CreateSheet(
        GradeSheetRequest request,
        CancellationToken cancellationToken) =>
        EntryResponse(await EntryCommands.CreateSheetAsync(request, cancellationToken));

    [HttpGet("sheets/{id:guid}")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> GetSheet(
        Guid id,
        int recordPage = 1,
        int recordPageSize = 50,
        string? studentKeyword = null,
        CancellationToken cancellationToken = default,
        bool missingRequiredOnly = false)
    {
        var detail = await SheetQueries.DetailAsync(
            id, recordPage, recordPageSize, studentKeyword, cancellationToken, missingRequiredOnly);
        return detail is null ? NotFound() : Ok(detail);
    }

    [HttpPut("sheets/{id:guid}/weights")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> UpdateWeights(
        Guid id,
        GradeWeightsRequest request,
        CancellationToken cancellationToken) =>
        EntryResponse(await EntryCommands.UpdateWeightsAsync(id, request, cancellationToken));

    [HttpPut("sheets/{id:guid}/records")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> UpdateRecords(
        Guid id,
        GradeRecordsRequest request,
        CancellationToken cancellationToken) =>
        EntryResponse(await EntryCommands.UpdateRecordsAsync(id, request, cancellationToken));

    [HttpPost("sheets/{id:guid}/partial-submit")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> PartialSubmit(
        Guid id,
        GradePartialSubmitRequest request,
        CancellationToken cancellationToken) =>
        CommandResponse(await SubmissionCommands.PartialSubmitAsync(id, request, cancellationToken));

    [HttpPost("sheets/{id:guid}/submit-records")]
    [Authorize(Roles = SheetUsers)]
    [ApprovalWindow("GradeSubmissionBatch")]
    public async Task<ActionResult> SubmitRecords(
        Guid id,
        GradeRecordBatchRequest request,
        CancellationToken cancellationToken) =>
        CommandResponse(await SubmissionCommands.SubmitRecordsAsync(id, request, cancellationToken));

    [HttpPost("submission-batches/{batchId:guid}/approve")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> ApproveSubmissionBatch(
        Guid batchId,
        CancellationToken cancellationToken) =>
        CommandResponse(await ReviewCommands.ReviewBatchAsync(batchId, true, null, cancellationToken));

    [HttpPost("submission-batches/{batchId:guid}/return")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> ReturnSubmissionBatch(
        Guid batchId,
        GradeReviewRequest request,
        CancellationToken cancellationToken) =>
        CommandResponse(await ReviewCommands.ReviewBatchAsync(batchId, false, request.Comment, cancellationToken));

    [HttpPost("submission-batches/{batchId:guid}/publish")]
    [Authorize(Roles = Publishers)]
    public async Task<ActionResult> PublishSubmissionBatch(
        Guid batchId,
        CancellationToken cancellationToken) =>
        CommandResponse(await ReviewCommands.PublishBatchAsync(batchId, cancellationToken));

    [HttpPost("sheets/{id:guid}/import-experiment-scores")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> ImportExperimentScores(
        Guid id,
        ImportExperimentScoresRequest request,
        CancellationToken cancellationToken) =>
        CommandResponse(await ScoringCommands.ImportExperimentScoresAsync(id, request, cancellationToken));

    [HttpPost("sheets/{id:guid}/submit")]
    [Authorize(Roles = SheetUsers)]
    [ApprovalWindow("GradeSheet")]
    public async Task<ActionResult> Submit(Guid id, CancellationToken cancellationToken) =>
        CommandResponse(await SubmissionCommands.SubmitAsync(id, cancellationToken));

    [HttpPost("sheets/{id:guid}/apply-evaluation-tool")]
    [Authorize(Roles = SheetUsers)]
    public async Task<ActionResult> ApplyEvaluationTool(
        Guid id,
        GradeEvaluationToolRequest request,
        CancellationToken cancellationToken) =>
        CommandResponse(await ScoringCommands.ApplyEvaluationToolAsync(id, request, cancellationToken));

    [HttpPost("sheets/{id:guid}/approve")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> Approve(Guid id, CancellationToken cancellationToken) =>
        CommandResponse(await ReviewCommands.ReviewSheetAsync(id, true, null, cancellationToken));

    [HttpPost("sheets/{id:guid}/return")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> Return(
        Guid id,
        GradeReviewRequest request,
        CancellationToken cancellationToken) =>
        CommandResponse(await ReviewCommands.ReviewSheetAsync(id, false, request.Comment, cancellationToken));

    [HttpPost("sheets/{id:guid}/publish")]
    [Authorize(Roles = Publishers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken cancellationToken) =>
        CommandResponse(await ReviewCommands.PublishSheetAsync(id, cancellationToken));

    [HttpGet("sheets/{id:guid}/export.xlsx")]
    [Authorize(Roles = ExportUsers)]
    public async Task<IActionResult> ExportSheet(
        Guid id,
        CancellationToken cancellationToken,
        bool columnsOnly = false,
        string? columns = null,
        string? format = null)
    {
        var export = await new GradeWorkbookQuery(db, access).ExportAsync(id, columnsOnly, cancellationToken);
        if (export is null) return NotFound();
        if (columnsOnly) return Ok(export.Headers);
        return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.CourseGrades"),
            export.Headers.ToArray(), export.Rows, columns, format);
    }

    [HttpGet("sheets/{id:guid}/template")]
    [Authorize(Roles = SheetUsers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> DownloadTemplate(
        Guid id,
        CancellationToken cancellationToken)
    {
        var (forbidden, file) = await new GradeWorkbookQuery(db, access).TemplateAsync(id, cancellationToken);
        if (forbidden) return Forbid();
        return file is null ? NotFound() : File(file.Content, ExcelWorkbookHelper.ContentType, file.Name);
    }

    [HttpPost("sheets/{id:guid}/import")]
    [Authorize(Roles = SheetUsers)]
    [TrackExcelImport("grades", "sheet", "id")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult> ImportGrades(
        Guid id,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        var result = await new GradeImportCommand(db, access).ExecuteAsync(id, file, cancellationToken);
        if (result.Failure is not null) return EntryResponse(result.Failure);
        if (result.Errors is not null) return ImportValidationProblem(result.Errors);
        return Ok(new { updated = result.Updated, total = result.Total });
    }

    [HttpGet("student/transcript")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetStudentTranscript(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var transcript = await new StudentTranscriptQuery(db, currentUserDataScope)
            .ExecuteAsync(academicTermId, cancellationToken);
        return transcript is null
            ? ConflictProblem(SharedResourceText.Get("Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord"))
            : Ok(transcript);
    }

    /// <summary>
    /// Returns the student's all-term academic metrics and the corresponding
    /// rankings within their current administrative class, major and college.
    /// Only formally published course grades participate in this calculation.
    /// </summary>
    [HttpGet("student/academic-overview")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetStudentAcademicOverview(
        CancellationToken cancellationToken)
    {
        var query = new StudentAcademicOverviewQuery(db, currentUserDataScope, cache ?? NoOpAppCache.Instance);
        var overview = await query.ExecuteAsync(cancellationToken);
        return overview is null
            ? ConflictProblem(SharedResourceText.Get("Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord"))
            : Ok(overview);
    }

    [HttpGet("sheets/{id:guid}/statistics")]
    [Authorize(Roles = StatisticsUsers)]
    public async Task<ActionResult> GetCourseStatistics(
        Guid id,
        CancellationToken cancellationToken)
    {
        var query = new CourseStatisticsQuery(db, access, currentUserDataScope, cache ?? NoOpAppCache.Instance);
        var (forbidden, data) = await query.ExecuteAsync(id, cancellationToken);
        if (forbidden) return Forbid();
        return data is null ? NotFound() : Ok(data);
    }

    private readonly GradeSheetAccess access = new(db, currentUserDataScope);
    private GradeSheetQueries SheetQueries => new(db, access, currentUserDataScope);
    private GradeReviewCommands ReviewCommands => new(db, access, currentUserDataScope, studentAcademicStatistics);
    private GradeEntryCommands EntryCommands => new(db, access, localizer);

    private GradeSubmissionCommands SubmissionCommands => new(db, access, currentUserDataScope);
    private GradeScoringCommands ScoringCommands => new(db, access);

    private ActionResult CommandResponse(GradeCommandResult result) =>
        result is GradeEntryResult entry ? EntryResponse(entry) : Ok(result);

    private ActionResult EntryResponse(GradeEntryResult result) => result.Status switch
    {
        GradeEntryStatus.Created => Created(string.Empty, new { id = result.Id }),
        GradeEntryStatus.Updated => NoContent(),
        GradeEntryStatus.NotFound => NotFound(),
        GradeEntryStatus.Forbidden => Forbid(),
        GradeEntryStatus.Invalid when result.Detail is { } detail => ValidationProblem(detail),
        GradeEntryStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail, result.Code),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private ActionResult ValidationProblem(string detail) => base.ValidationProblem(detail: detail);

    private ActionResult ConflictProblem(string detail, string? code = null)
    {
        var problem = new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "Grades.Errors.OperationFailedTitle"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        };
        if (code is not null) problem.Extensions["code"] = code;
        return Conflict(problem);
    }

    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors)
    {
        foreach (var error in errors.Take(50))
            ModelState.AddModelError("file", error);
        if (errors.Count > 50)
            ModelState.AddModelError("file", SharedResourceText.Get("Grades.Messages.Import.MoreErrors", errors.Count - 50));
        return base.ValidationProblem(ModelState);
    }
}
