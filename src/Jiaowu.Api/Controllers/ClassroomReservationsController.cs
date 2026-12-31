using Jiaowu.Api.Modules.Scheduling.Application;
using Jiaowu.Api.Modules.Scheduling.Application.Queries;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Jiaowu.Api.Infrastructure.Notifications;
using System.ComponentModel.DataAnnotations;
using System.Data;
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
using Microsoft.EntityFrameworkCore;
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
        if (validation.Error is not null) return SlotError(validation.Error);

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
        var collegeError = ReviewCollegeError();
        if (collegeError is not null) return collegeError;
        return Ok(await queries.GetReviewQueue(status, page, pageSize, cancellationToken));
    }

    [HttpPost]
    [ApprovalWindow("ClassroomReservation")]
    public async Task<ActionResult> Create(
        CreateClassroomReservationRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Purpose))
            return ValidationProblem(SharedResourceText.Get("ClassroomReservations.Application.PurposeRequired"));
        if (string.IsNullOrWhiteSpace(request.ContactPhone))
            return ValidationProblem(SharedResourceText.Get("ClassroomReservations.Application.PhoneRequired"));
        var applicant = await rules.ResolveApplicantAsync(cancellationToken);
        if (applicant.Context is null)
            return ConflictProblem(
                applicant.Error ?? SharedResourceText.Get("ClassroomReservations.Applicant.CollegeRequired"));

        var validation = await rules.ValidateSlotAsync(
            request.AcademicTermId,
            request.ReservationDate,
            request.StartPeriod,
            request.PeriodCount,
            cancellationToken);
        if (validation.Error is not null) return SlotError(validation.Error);

        var classroom = await db.Classrooms.AsNoTracking()
            .Where(room =>
                room.Id == request.ClassroomId &&
                room.IsEnabled &&
                room.Building!.IsEnabled &&
                room.Building.Campus!.IsEnabled)
            .Select(room => new
            {
                room.Id,
                room.Name,
                room.Code,
                room.Capacity,
                BuildingName = room.Building!.Name
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (classroom is null) return NotFound();
        if (request.AttendeeCount > classroom.Capacity)
            return ValidationProblem(
                SharedResourceText.Get("ClassroomReservations.Application.CapacityExceeded", classroom.Capacity));

        var occupiedIds = await availabilityService.GetOccupiedClassroomIdsAsync(
            validation.Term!,
            request.ReservationDate,
            request.StartPeriod,
            request.PeriodCount,
            null,
            cancellationToken);
        if (occupiedIds.Contains(classroom.Id))
            return ConflictProblem(SharedResourceText.Get("ClassroomReservations.Room.UnavailableAtTime"));

        var duplicate = await db.ClassroomReservations.AsNoTracking()
            .AnyAsync(reservation =>
                reservation.ApplicantUserId == applicant.Context.User.Id &&
                reservation.ClassroomId == classroom.Id &&
                reservation.ReservationDate == request.ReservationDate &&
                reservation.Status == ClassroomReservationStatus.Submitted &&
                reservation.StartPeriod <
                    request.StartPeriod + request.PeriodCount &&
                request.StartPeriod <
                    reservation.StartPeriod + reservation.PeriodCount,
                cancellationToken);
        if (duplicate)
            return ConflictProblem(SharedResourceText.Get("ClassroomReservations.Application.OverlappingDuplicate"));

        var reservation = new ClassroomReservation
        {
            ApplicantUserId = applicant.Context.User.Id,
            ApplicantName = applicant.Context.User.DisplayName,
            ApplicantCollegeId = applicant.Context.CollegeId,
            AcademicTermId = request.AcademicTermId,
            ClassroomId = request.ClassroomId,
            ReservationDate = request.ReservationDate,
            StartPeriod = request.StartPeriod,
            PeriodCount = request.PeriodCount,
            AttendeeCount = request.AttendeeCount,
            Purpose = request.Purpose.Trim(),
            ContactPhone = request.ContactPhone.Trim(),
            Notes = Normalize(request.Notes)
        };
        db.ClassroomReservations.Add(reservation);
        await db.SaveChangesAsync(cancellationToken);
        await NotificationService.SendToRoleAsync(
            db,
            SystemRoles.CollegeAdmin,
            NotificationText.Resource("Notifications.Templates.ClassroomReservations.Pending"),
            NotificationText.Resource("Notifications.Templates.ClassroomReservations.PendingDetail", reservation.ApplicantName, reservation.ReservationDate, classroom.BuildingName, classroom.Name),
            reservation.ApplicantCollegeId,
            $"/approvals?tab=pending&type=ClassroomReservation&id={reservation.Id}",
            cancellationToken,
            NotificationCategory.Approval);
        return Created("", new { reservation.Id });
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult> Cancel(
        Guid id,
        CancellationToken cancellationToken)
    {
        var reservation = await db.ClassroomReservations
            .FirstOrDefaultAsync(item =>
                item.Id == id &&
                item.ApplicantUserId == scope.Current.UserId,
                cancellationToken);
        if (reservation is null) return NotFound();
        if (reservation.Status is not (
                ClassroomReservationStatus.Submitted or
                ClassroomReservationStatus.Approved))
            return ConflictProblem(SharedResourceText.Get("ClassroomReservations.Application.CannotCancelCurrentState"));
        if (reservation.ReservationDate < ReservationRules.TodayInChina())
            return ConflictProblem(SharedResourceText.Get("ClassroomReservations.Application.ExpiredCannotCancel"));

        var wasApproved =
            reservation.Status == ClassroomReservationStatus.Approved;
        reservation.Status = ClassroomReservationStatus.Cancelled;
        reservation.CancelledAt = DateTime.UtcNow;
        reservation.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        if (wasApproved)
        {
            await NotificationService.SendToRoleAsync(
                db,
                SystemRoles.CollegeAdmin,
                NotificationText.Resource("Notifications.Templates.ClassroomReservations.ApprovedRequestCancelled"),
                NotificationText.Resource("Notifications.Templates.ClassroomReservations.CancellationDetail", reservation.ApplicantName, reservation.ReservationDate),
                reservation.ApplicantCollegeId,
                "/classroom-reservations",
                cancellationToken,
                NotificationCategory.Approval);
        }
        return NoContent();
    }

    [HttpPost("{id:guid}/approve")]
    [Authorize(Roles = SystemRoles.CollegeAdmin)]
    public Task<ActionResult> Approve(
        Guid id,
        ReviewClassroomReservationRequest request,
        CancellationToken cancellationToken) =>
        ReviewAsync(id, true, request.Comment, cancellationToken);

    [HttpPost("{id:guid}/reject")]
    [Authorize(Roles = SystemRoles.CollegeAdmin)]
    public Task<ActionResult> Reject(
        Guid id,
        ReviewClassroomReservationRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Comment))
            return Task.FromResult<ActionResult>(
                ValidationProblem(SharedResourceText.Get("ClassroomReservations.Review.CommentRequired")));
        return ReviewAsync(id, false, request.Comment, cancellationToken);
    }

    private async Task<ActionResult> ReviewAsync(
        Guid id,
        bool approve,
        string? comment,
        CancellationToken cancellationToken)
    {
        var collegeError = ReviewCollegeError();
        if (collegeError is not null) return collegeError;
        var reviewerCollegeId = scope.Current.CollegeId!.Value;

        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var reservation = await db.ClassroomReservations
                    .Include(item => item.AcademicTerm)
                    .Include(item => item.Classroom)
                    .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
                if (reservation is null) return NotFound();
                if (reservation.ApplicantCollegeId != reviewerCollegeId)
                    return Forbid();
                if (reservation.Status != ClassroomReservationStatus.Submitted)
                    return ConflictProblem(SharedResourceText.Get("ClassroomReservations.Review.AlreadyProcessed"));

                if (approve)
                {
                    if (reservation.ReservationDate < ReservationRules.TodayInChina())
                        return ConflictProblem(SharedResourceText.Get("ClassroomReservations.Review.DatePassed"));
                    var validation = await rules.ValidateSlotAsync(
                        reservation.AcademicTermId,
                        reservation.ReservationDate,
                        reservation.StartPeriod,
                        reservation.PeriodCount,
                        cancellationToken);
                    if (validation.Error is not null) return SlotError(validation.Error);
                    if (reservation.AttendeeCount > reservation.Classroom!.Capacity)
                        return ConflictProblem(SharedResourceText.Get("ClassroomReservations.Review.ApplicantCountExceedsCapacity"));
                    var occupiedIds =
                        await availabilityService.GetOccupiedClassroomIdsAsync(
                            validation.Term!,
                            reservation.ReservationDate,
                            reservation.StartPeriod,
                            reservation.PeriodCount,
                            reservation.Id,
                            cancellationToken);
                    if (occupiedIds.Contains(reservation.ClassroomId))
                        return ConflictProblem(
                            SharedResourceText.Get("ClassroomReservations.Messages.RoomOccupied"));
                }

                var writer = new ApprovalReviewWriter(db, scope.Current.UserId);
                writer.Record(reservation, approve, Normalize(comment));
                writer.Notify(
                    reservation.ApplicantUserId,
                    approve ? NotificationText.Resource("Notifications.Templates.ClassroomReservations.Approved") : NotificationText.Resource("Notifications.Templates.ClassroomReservations.Rejected"),
                    approve
                        ? NotificationText.Resource("Notifications.Templates.ClassroomReservations.ApprovedDetail", reservation.ReservationDate)
                        : ApprovalReviewWriter.RejectionDetail(reservation.ReviewComment),
                    "/classroom-reservations",
                    NotificationCategory.Approval);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return NoContent();
            },
            cancellationToken,
            IsolationLevel.Serializable);
    }

    private ActionResult? ReviewCollegeError()
    {
        if (!scope.Current.IsInRole(SystemRoles.CollegeAdmin))
            return Forbid();
        return scope.Current.CollegeId.HasValue
            ? null
            : ConflictProblem(SharedResourceText.Get("ClassroomReservations.Review.CollegeNotConfigured"));
    }

    private ActionResult SlotError(ScheduleResult error) => error.Status switch
    {
        ScheduleStatus.Missing => NotFound(),
        ScheduleStatus.Conflict => ConflictProblem(error.Detail!),
        ScheduleStatus.Invalid => ValidationProblem(error.Detail!),
        _ => throw new ArgumentOutOfRangeException(nameof(error))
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

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record CreateClassroomReservationRequest(
    Guid AcademicTermId,
    Guid ClassroomId,
    DateOnly ReservationDate,
    [Range(1, 30)] int StartPeriod,
    [Range(1, 6)] int PeriodCount,
    [Range(1, 10000)] int AttendeeCount,
    [Required, StringLength(200)] string Purpose,
    [Required, StringLength(30)] string ContactPhone,
    [StringLength(500)] string? Notes);

public sealed record ReviewClassroomReservationRequest(
    [StringLength(500)] string? Comment);
