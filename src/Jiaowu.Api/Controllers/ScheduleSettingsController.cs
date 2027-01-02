using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Application;
using Jiaowu.Api.Modules.Scheduling.Application.Commands;
using Jiaowu.Api.Modules.Scheduling.Application.Queries;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
[Route("api/schedules")]
public sealed class ScheduleSettingsController(AppDbContext db, IAppCache cache) : ControllerBase
{
    private readonly ScheduleSettingsQueries queries = new(db);
    private readonly ScheduleSettingsCommands commands = new(db, cache);

    [HttpGet("optimization-settings")]
    public async Task<ActionResult> GetOptimizationSettings(
        Guid academicTermId,
        CancellationToken cancellationToken) =>
        Ok(await queries.GetOptimizationSettingsAsync(academicTermId, cancellationToken));

    [HttpPut("optimization-settings/{academicTermId:guid}")]
    public async Task<ActionResult> SaveOptimizationSettings(
        Guid academicTermId,
        ScheduleOptimizationSettingsRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.SaveOptimizationSettingsAsync(academicTermId, request, cancellationToken));

    [HttpGet("term-setup/{academicTermId:guid}")]
    public async Task<ActionResult> GetTermSetup(Guid academicTermId, CancellationToken cancellationToken) =>
        await queries.GetTermSetupAsync(academicTermId, cancellationToken) is { } setup
            ? Ok(setup) : NotFound();

    [HttpPost("term-setup/{academicTermId:guid}/copy-slots/{sourceId:guid}")]
    public async Task<ActionResult> CopySlots(
        Guid academicTermId, Guid sourceId, IReadOnlyList<ScheduleTimeSlotRequest> preview,
        CancellationToken cancellationToken) =>
        Respond(await commands.CopySlotsAsync(academicTermId, sourceId, preview, cancellationToken));

    [HttpGet("time-slots")]
    public async Task<ActionResult> GetTimeSlots(
        Guid academicTermId,
        CancellationToken cancellationToken) =>
        Ok(await queries.GetTimeSlotsAsync(academicTermId, cancellationToken));

    [HttpPut("time-slots/{academicTermId:guid}")]
    public async Task<ActionResult> ReplaceTimeSlots(
        Guid academicTermId,
        IReadOnlyList<ScheduleTimeSlotRequest> requests,
        CancellationToken cancellationToken) =>
        Respond(await commands.ReplaceTimeSlotsAsync(academicTermId, requests, cancellationToken));

    [HttpGet("constraints")]
    public async Task<ActionResult> GetConstraints(
        Guid academicTermId,
        CancellationToken cancellationToken) =>
        Ok(await queries.GetConstraintsAsync(academicTermId, cancellationToken));

    [HttpPut("constraints/{teachingTaskId:guid}")]
    public async Task<ActionResult> SaveConstraint(
        Guid teachingTaskId,
        TeachingTaskScheduleConstraintRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.SaveConstraintAsync(teachingTaskId, request, cancellationToken));

    [HttpPut("constraints/batch")]
    public async Task<ActionResult> SaveConstraintsBatch(
        TeachingTaskScheduleConstraintBatchRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.SaveConstraintsBatchAsync(request, cancellationToken));

    private ActionResult Respond(ScheduleResult result) => result.Status switch
    {
        ScheduleStatus.Updated when result.Value is null => NoContent(),
        ScheduleStatus.Updated => Ok(result.Value),
        ScheduleStatus.Invalid => ValidationProblem(statusCode: StatusCodes.Status400BadRequest, detail: result.Detail),
        ScheduleStatus.Missing => NotFound(),
        ScheduleStatus.Conflict => ConflictProblem(result.Detail!),
        _ => throw new InvalidOperationException()
    };

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("ScheduleSettings.Messages.OperationConflict"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}
