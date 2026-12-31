using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Modules.Scheduling.Application.Commands;
using Jiaowu.Api.Modules.Scheduling.Application;
using Jiaowu.Api.Modules.Scheduling.Application.Queries;
using Jiaowu.Api.Modules.Scheduling.Contracts;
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
[Route("api/classroom-reservations")]
public sealed class ClassroomReservationsController(
    AppDbContext db,
    ICurrentUserDataScope scope,
    ClassroomReservationAvailabilityService availabilityService,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private readonly ReservationCommands commands = new(db, scope, availabilityService,
        new ApprovalReviewWriter(db, scope.Current.UserId));
    private readonly ReservationRules rules = new(db, scope);
    private readonly ReservationQueries queries = new(db, scope, availabilityService);

    [HttpGet("options")]
    public async Task<ActionResult> GetOptions(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        Ok(await queries.GetOptions(academicTermId, cancellationToken));

    [HttpGet("availability")]
    public async Task<ActionResult> GetAvailability(
        Guid academicTermId,
        DateOnly reservationDate,
        [Range(1, 30)] int startPeriod,
        [Range(1, 6)] int periodCount,
        Guid? campusId,
        Guid? buildingId,
        [Range(1, 10000)] int? attendeeCount,
        CancellationToken cancellationToken)
    {
        var validation = await rules.ValidateSlotAsync(
            academicTermId,
            reservationDate,
            startPeriod,
            periodCount,
            cancellationToken);
        if (validation.Error is not null) return Respond(validation.Error);

        return Ok(await queries.GetAvailability(validation.Term!, reservationDate, startPeriod, periodCount,
            campusId, buildingId, attendeeCount, cancellationToken));
    }

    [HttpGet("mine")]
    public async Task<ActionResult<PagedResult<ClassroomReservationDto>>> GetMine(
        ClassroomReservationStatus? status,
        [Range(1, int.MaxValue)] int page = 1,
        [Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Ok(await queries.GetMine(status, page, pageSize, cancellationToken));

    [HttpGet("review")]
    [Authorize(Roles = SystemRoles.CollegeAdmin)]
    public async Task<ActionResult<PagedResult<ClassroomReservationDto>>> GetReviewQueue(
        ClassroomReservationStatus? status,
        [Range(1, int.MaxValue)] int page = 1,
        [Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var collegeError = rules.ReviewCollegeError();
        if (collegeError is not null) return Respond(collegeError);
        return Ok(await queries.GetReviewQueue(status, page, pageSize, cancellationToken));
    }

    [HttpPost]
    [ApprovalWindow("ClassroomReservation")]
    public async Task<ActionResult> Create(
        CreateClassroomReservationRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Create(request, cancellationToken));

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult> Cancel(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await commands.Cancel(id, cancellationToken));

    [HttpPost("{id:guid}/approve")]
    [Authorize(Roles = SystemRoles.CollegeAdmin)]
    public async Task<ActionResult> Approve(
        Guid id,
        ReviewClassroomReservationRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Approve(id, request, cancellationToken));

    [HttpPost("{id:guid}/reject")]
    [Authorize(Roles = SystemRoles.CollegeAdmin)]
    public async Task<ActionResult> Reject(
        Guid id,
        ReviewClassroomReservationRequest request,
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
            Title = SharedResourceText.Get(localizer, "ClassroomReservations.Errors.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: detail);
}
