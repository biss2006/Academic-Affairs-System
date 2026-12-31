using Jiaowu.Api.Modules.Scheduling.Contracts;
using Jiaowu.Api.Modules.Scheduling.Application.Commands;
using Jiaowu.Api.Modules.Scheduling.Application;
using Jiaowu.Api.Modules.Scheduling.Application.Queries;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/course-adjustments")]
public sealed class CourseAdjustmentsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string Applicants =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Teacher;

    private const string Reviewers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private readonly AdjustmentCommands commands = new(db, currentUserDataScope,
        new ApprovalReviewWriter(db, currentUserDataScope.Current.UserId), localizer);
    private readonly AdjustmentQueries queries = new(db, currentUserDataScope);

    [HttpGet("substitute-teacher-options")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetSubstituteTeacherOptions(CancellationToken cancellationToken) =>
        Ok(await queries.GetSubstituteTeacherOptions(cancellationToken));

    [HttpGet("task-options")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetTaskOptions(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        Ok(await queries.GetTaskOptions(academicTermId, cancellationToken));

    [HttpGet("tasks/{teachingTaskId:guid}/session-options")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetSessionOptions(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var result = await queries.GetSessionOptions(teachingTaskId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    // ═══════════════ My adjustments ═══════════════

    [HttpGet("mine")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetMine(
        Guid? academicTermId,
        CourseAdjustmentStatus? status,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("CourseAdjustments.PageSize.Range"));
        if (!CursorToken.TryDecode<AdjustmentQueries.CreatedCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get(localizer, "CourseAdjustments.Cursor.Invalid"));

        return Ok(await queries.GetMine(academicTermId, status, after, pageSize, cancellationToken));
    }

    // ═══════════════ Pending reviews ═══════════════

    [HttpGet("pending-reviews")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> GetPendingReviews(
        Guid? academicTermId,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken cancellationToken = default,
        Guid? adjustmentId = null)
    {
        if (pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("CourseAdjustments.PageSize.Range"));
        if (!CursorToken.TryDecode<AdjustmentQueries.SubmittedCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get(localizer, "CourseAdjustments.PendingCursor.Invalid"));

        return Ok(await queries.GetPendingReviews(academicTermId, after, pageSize, cancellationToken, adjustmentId));
    }

    // ═══════════════ Detail ═══════════════

    [HttpGet("{id:guid}")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetDetail(Guid id, CancellationToken cancellationToken)
    {
        var result = await queries.GetDetail(id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    // ═══════════════ Create ═══════════════

    [HttpPost]
    [Authorize(Roles = Applicants)]
    [ApprovalWindow("CourseAdjustment")]
    public async Task<ActionResult> Create(
        CourseAdjustmentRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Create(request, cancellationToken));

    [HttpPost("{id:guid}/submit")]
    [Authorize(Roles = Applicants)]
    [ApprovalWindow("CourseAdjustment")]
    public async Task<ActionResult> Submit(Guid id, CancellationToken cancellationToken) =>
        Respond(await commands.Submit(id, cancellationToken));

    [HttpPost("{id:guid}/approve")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> Approve(Guid id, CancellationToken cancellationToken) =>
        Respond(await commands.Approve(id, cancellationToken));

    [HttpPost("{id:guid}/reject")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> Reject(
        Guid id,
        RejectionRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Reject(id, request, cancellationToken));

    private ActionResult Respond(ScheduleResult result) => result.Status switch
    {
        ScheduleStatus.Created => Created(string.Empty, result.Value),
        ScheduleStatus.Updated => NoContent(),
        ScheduleStatus.Missing => NotFound(),
        ScheduleStatus.Denied => Forbid(),
        ScheduleStatus.Invalid when result.Detail is { } detail => ValidationProblem(detail),
        ScheduleStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "CourseAdjustments.Errors.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: detail);
}
