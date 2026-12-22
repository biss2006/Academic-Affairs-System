using Jiaowu.Api.Modules.Examinations.Application;
using Jiaowu.Api.Modules.Examinations.Application.Commands;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/exams")]
public sealed class ExamsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IAppCache cache,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string Managers =
        SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;

    // ═══════════════════════════════════════════
    //  Plans
    // ═══════════════════════════════════════════

    [HttpGet("plans")]
    public async Task<ActionResult> GetPlans(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        Respond(await PlanQueries.ListAsync(academicTermId, cancellationToken));

    [HttpPost("plans")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreatePlan(
        ExamPlanRequest request,
        CancellationToken cancellationToken) =>
        Respond(await PlanCommands.CreateAsync(request, cancellationToken));

    [HttpDelete("plans/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> DeletePlan(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await PlanCommands.DeleteAsync(id, cancellationToken));

    [HttpGet("plans/{id:guid}")]
    public async Task<ActionResult> GetPlan(
        Guid id,
        int page = 1,
        int pageSize = 20,
        string? keyword = null,
        string? allocation = null,
        CancellationToken cancellationToken = default) =>
        Respond(await PlanQueries.DetailAsync(
            id, page, pageSize, keyword, allocation, cancellationToken));

    // ═══════════════════════════════════════════
    //  Sessions
    // ═══════════════════════════════════════════

    [HttpPost("plans/{planId:guid}/sessions")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateSession(
        Guid planId,
        CreateExamSessionRequest request,
        CancellationToken cancellationToken) =>
        Respond(await SessionCommands.CreateSessionAsync(
            planId, request, cancellationToken));

    [HttpPost("plans/{planId:guid}/sessions/batch")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateSessionsBatch(
        Guid planId,
        CreateExamSessionsBatchRequest request,
        CancellationToken cancellationToken) =>
        Respond(await SessionCommands.CreateSessionsBatchAsync(
            planId, request, cancellationToken));

    [HttpPut("plans/{planId:guid}/sessions/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateSession(
        Guid planId,
        Guid id,
        CreateExamSessionRequest request,
        CancellationToken cancellationToken) =>
        Respond(await SessionCommands.UpdateSessionAsync(
            planId, id, request, cancellationToken));

    [HttpDelete("plans/{planId:guid}/sessions/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> DeleteSession(
        Guid planId,
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await SessionCommands.DeleteSessionAsync(
            planId, id, cancellationToken));

    [HttpPost("plans/{planId:guid}/sessions/batch-remove")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RemoveSessionsBatch(
        Guid planId,
        RemoveExamSessionsBatchRequest request,
        CancellationToken cancellationToken) =>
        Respond(await SessionCommands.RemoveSessionsBatchAsync(
            planId, request, cancellationToken));

    // ═══════════════════════════════════════════
    //  Auto-arrange
    // ═══════════════════════════════════════════

    [HttpPost("plans/{planId:guid}/auto-arrange")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> AutoArrange(
        Guid planId,
        ExamAutoArrangeRequest? request,
        CancellationToken cancellationToken) =>
        JobResponse(nameof(GetArrangementJob),
            await new ExamJobCommands(db, JobQueries).ArrangeAsync(planId, request, currentUserDataScope.Current.UserId, cancellationToken));

    [HttpGet("arrangement-jobs/{jobId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetArrangementJob(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var job = await JobQueries.ArrangementAsync(jobId, null, cancellationToken);
        return job is null ? NotFound() : Ok(job);
    }

    [HttpGet("plans/{planId:guid}/arrangement-job")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetLatestArrangementJob(
        Guid planId,
        CancellationToken cancellationToken)
    {
        var job = await JobQueries.ArrangementAsync(null, planId, cancellationToken);
        return job is null ? NoContent() : Ok(job);
    }

    // ═══════════════════════════════════════════
    //  Query helpers
    // ═══════════════════════════════════════════

    [HttpGet("available-classrooms")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetAvailableClassrooms(
        Guid academicTermId,
        DateOnly examDate,
        int startPeriod,
        int periodCount,
        Guid? requiredBuildingId,
        Guid? planId,
        Guid? excludeSessionId,
        CancellationToken cancellationToken) =>
        Respond(await SessionQueries.GetAvailableClassroomsAsync(
            academicTermId, examDate, startPeriod, periodCount,
            requiredBuildingId, planId, excludeSessionId, cancellationToken));

    [HttpGet("available-teachers")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetAvailableTeachers(
        Guid academicTermId,
        DateOnly examDate,
        int startPeriod,
        int periodCount,
        Guid? planId,
        Guid? excludeSessionId,
        CancellationToken cancellationToken) =>
        Respond(await SessionQueries.GetAvailableTeachersAsync(
            academicTermId, examDate, startPeriod, periodCount,
            planId, excludeSessionId, cancellationToken));

    [HttpGet("time-slots-for-term")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetTimeSlotsForTerm(
        Guid academicTermId,
        CancellationToken cancellationToken) =>
        Respond(await SessionQueries.GetTimeSlotsForTermAsync(
            academicTermId, cancellationToken));

    // ═══════════════════════════════════════════
    //  Publish
    // ═══════════════════════════════════════════

    [HttpPost("plans/{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Publish(Guid id, CancellationToken cancellationToken) =>
        JobResponse(nameof(GetPublishJob),
            await new ExamJobCommands(db, JobQueries).PublishAsync(id, currentUserDataScope.Current.UserId, cancellationToken));

    [HttpGet("publish-jobs/{jobId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetPublishJob(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var job = await JobQueries.PublishAsync(jobId, null, cancellationToken);
        return job is null ? NotFound() : Ok(job);
    }

    [HttpGet("plans/{planId:guid}/publish-job")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetLatestPublishJob(
        Guid planId,
        CancellationToken cancellationToken)
    {
        var job = await JobQueries.PublishAsync(null, planId, cancellationToken);
        return job is null ? NoContent() : Ok(job);
    }

    // ═══════════════════════════════════════════
    //  Roster
    // ═══════════════════════════════════════════

    [HttpGet("sessions/{id:guid}/roster")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetRoster(Guid id, CancellationToken cancellationToken) =>
        Respond(await StudentQueries.GetRosterAsync(id, cancellationToken));

    [HttpGet("plans/{id:guid}/sign-in-sheets.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportSignInSheets(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await SignInQueries.ExportAsync(id, new(), cancellationToken));

    // ═══════════════════════════════════════════
    //  Sign-in sheet export (background job)
    // ═══════════════════════════════════════════

    [HttpPost("plans/{id:guid}/sign-in-export")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> StartSignInExport(
        Guid id,
        ExamSignInExportRequest? request,
        CancellationToken cancellationToken) =>
        JobResponse(nameof(GetSignInExportJob), await new SignInExportCommands(db).EnqueueAsync(
            id, request ?? new(), currentUserDataScope.Current.UserId, cancellationToken));

    [HttpGet("sign-in-exports/{jobId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetSignInExportJob(
        Guid jobId,
        CancellationToken cancellationToken) =>
        Respond(await SignInQueries.StatusAsync(jobId, cancellationToken));

    [HttpGet("sign-in-exports/{jobId:guid}/download")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> DownloadSignInExport(
        Guid jobId,
        CancellationToken cancellationToken) =>
        Respond(await SignInQueries.DownloadAsync(jobId, cancellationToken));

    // ═══════════════════════════════════════════
    //  My schedule
    // ═══════════════════════════════════════════

    [HttpGet("my-schedule")]
    public async Task<ActionResult> GetMySchedule(CancellationToken cancellationToken) =>
        Respond(await StudentQueries.GetMyScheduleAsync(cancellationToken));

    // ═══════════════════════════════════════════
    //  Private helpers
    // ═══════════════════════════════════════════

    private ExamStudentQueries StudentQueries => new(db, currentUserDataScope);
    private SignInQueries SignInQueries => new(db);
    private ExamSessionQueries SessionQueries => new(db, localizer);
    private ExamSessionCommands SessionCommands => new(db, cache, PlanQueries, SessionQueries, localizer);
    private ExamPlanQueries PlanQueries => new(db, currentUserDataScope);
    private ExamPlanCommands PlanCommands => new(db, cache, PlanQueries);

    private ActionResult Respond(ExamResult result) => result.Status switch
    {
        ExamStatus.Found when result.Value is SignInFile file =>
            File(file.Bytes, ExcelWorkbookHelper.ContentType, file.Name),
        ExamStatus.Found => Ok(result.Value),
        ExamStatus.Created => Created(string.Empty, result.Value),
        ExamStatus.Updated => result.Value is null ? NoContent() : Ok(result.Value),
        ExamStatus.Missing => NotFound(),
        ExamStatus.Invalid => ValidationProblem(result.Detail),
        ExamStatus.Conflict => ConflictProblem(result.Detail),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private ExamJobQueries JobQueries => new(db, false);

    private ActionResult JobResponse(string action, ExamResult result) => result.Value is ExamJobReceipt receipt
        ? AcceptedAtAction(action, new { jobId = receipt.Id },
            new { jobId = receipt.Id, status = receipt.Status, message = receipt.Message })
        : result.Status switch
        {
            ExamStatus.Invalid => ValidationProblem(result.Detail),
            ExamStatus.Conflict => ConflictProblem(result.Detail),
            ExamStatus.Missing => NotFound(),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get(localizer, "Exams.Errors.Title"),
        Detail = detail,
        Status = StatusCodes.Status409Conflict
    });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: detail);
}
