using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Application;
using Jiaowu.Api.Modules.Scheduling.Application.Commands;
using Jiaowu.Api.Modules.Scheduling.Application.Queries;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = ManagementRoles)]
[Route("api/schedules")]
public sealed class SchedulesController(
    AppDbContext db,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string ManagementRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin;

    private SchedulePlanQueries Queries => new(db, new ScheduleJobResponses(localizer));
    private SchedulePlanCommands Plans => new(db);
    private ScheduleEntryCommands Entries => new(db, localizer);
    private ScheduleJobCommands Jobs => new(db, new ScheduleJobResponses(localizer), localizer);

    private ActionResult Respond(ScheduleResult result) => result.Status switch
    {
        ScheduleStatus.Found => Ok(result.Value),
        ScheduleStatus.Missing => NotFound(),
        ScheduleStatus.Created => Created(string.Empty, result.Value),
        ScheduleStatus.Updated => NoContent(),
        ScheduleStatus.Queued when result.Value is AutomaticScheduleJobResponse automatic =>
            AcceptedAtAction(nameof(GetAutomaticScheduleJob), new { jobId = automatic.Id }, automatic),
        ScheduleStatus.Queued when result.Value is SchedulePublishJobResponse publish =>
            AcceptedAtAction(nameof(GetSchedulePublishJob), new { jobId = publish.Id }, publish),
        ScheduleStatus.Invalid when result.Detail is { } detail => base.ValidationProblem(detail: detail),
        ScheduleStatus.Conflict when result.Detail is { } detail => Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "Schedules.Errors.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        }),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    [HttpGet("plans")]
    public async Task<ActionResult> GetPlans(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        Respond(await Queries.GetPlans(academicTermId, cancellationToken));

    [HttpGet("plans/{id:guid}")]
    public async Task<ActionResult> GetPlan(Guid id, CancellationToken cancellationToken) =>
        Respond(await Queries.GetPlan(id, cancellationToken));

    [HttpPost("plans")]
    public async Task<ActionResult> CreatePlan(
        SchedulePlanRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Plans.CreatePlan(request, cancellationToken));

    [HttpPut("plans/{id:guid}")]
    public async Task<ActionResult> UpdatePlan(
        Guid id,
        SchedulePlanRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Plans.UpdatePlan(id, request, cancellationToken));

    [HttpPost("plans/{id:guid}/clone")]
    public async Task<ActionResult> ClonePlan(
        Guid id,
        CloneSchedulePlanRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Plans.ClonePlan(id, request, cancellationToken));

    [HttpDelete("plans/{id:guid}")]
    public async Task<ActionResult> DeletePlan(Guid id, CancellationToken cancellationToken) =>
        Respond(await Plans.DeletePlan(id, cancellationToken));

    [HttpPost("plans/{id:guid}/publish")]
    public async Task<ActionResult<SchedulePublishJobResponse>> PublishPlan(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await Jobs.PublishPlan(id, CurrentUserId(), cancellationToken));

    [HttpPost("plans/{planId:guid}/entries")]
    public async Task<ActionResult> CreateEntry(
        Guid planId,
        ScheduleEntryRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Entries.CreateEntry(planId, request, cancellationToken));

    [HttpPost("plans/{planId:guid}/auto-schedule")]
    public async Task<ActionResult<AutomaticScheduleJobResponse>> AutoSchedule(
        Guid planId,
        CancellationToken cancellationToken) =>
        Respond(await Jobs.AutoSchedule(planId, CurrentUserId(), cancellationToken));

    [HttpGet("plans/{planId:guid}/preflight")]
    public async Task<ActionResult> Preflight(Guid planId, CancellationToken cancellationToken) =>
        Respond(await Queries.Preflight(planId, cancellationToken));

    [HttpGet("auto-schedule-jobs/{jobId:guid}")]
    public async Task<ActionResult<AutomaticScheduleJobResponse>>
        GetAutomaticScheduleJob(
            Guid jobId,
            CancellationToken cancellationToken) =>
        Respond(await Queries.GetAutomaticScheduleJob(jobId, cancellationToken));

    [HttpGet("plans/{planId:guid}/auto-schedule-job")]
    public async Task<ActionResult<AutomaticScheduleJobResponse?>>
        GetLatestAutomaticScheduleJob(
            Guid planId,
        CancellationToken cancellationToken) =>
        Respond(await Queries.GetLatestAutomaticScheduleJob(planId, cancellationToken));

    [HttpGet("publish-jobs/{jobId:guid}")]
    public async Task<ActionResult<SchedulePublishJobResponse>>
        GetSchedulePublishJob(
            Guid jobId,
            CancellationToken cancellationToken) =>
        Respond(await Queries.GetSchedulePublishJob(jobId, cancellationToken));

    [HttpGet("plans/{planId:guid}/publish-job")]
    public async Task<ActionResult<SchedulePublishJobResponse?>>
        GetLatestSchedulePublishJob(
            Guid planId,
            CancellationToken cancellationToken) =>
        Respond(await Queries.GetLatestSchedulePublishJob(planId, cancellationToken));

    [HttpPut("plans/{planId:guid}/entries/{entryId:guid}")]
    public async Task<ActionResult> UpdateEntry(
        Guid planId,
        Guid entryId,
        ScheduleEntryRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Entries.UpdateEntry(planId, entryId, request, cancellationToken));

    [HttpDelete("plans/{planId:guid}/entries/{entryId:guid}")]
    public async Task<ActionResult> DeleteEntry(
        Guid planId,
        Guid entryId,
        CancellationToken cancellationToken) =>
        Respond(await Entries.DeleteEntry(planId, entryId, cancellationToken));

    private Guid? CurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : null;
}
