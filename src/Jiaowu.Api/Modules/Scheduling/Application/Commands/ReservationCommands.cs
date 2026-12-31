using Jiaowu.Api.Modules.Scheduling.Contracts;
using Jiaowu.Api.Infrastructure.Notifications;
using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Timetables;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Scheduling.Domain;
using Jiaowu.Api.Modules.Approvals.Contracts;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed class ReservationCommands(
    AppDbContext db,
    ICurrentUserDataScope scope,
    ClassroomReservationAvailabilityService availabilityService,
    ISchedulingReviewWriter writer)
{
    private readonly ReservationRules rules = new(db, scope);

    internal async Task<ScheduleResult> Create(
        CreateClassroomReservationRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Purpose))
            return ScheduleResult.Invalid(SharedResourceText.Get("ClassroomReservations.Application.PurposeRequired"));
        if (string.IsNullOrWhiteSpace(request.ContactPhone))
            return ScheduleResult.Invalid(SharedResourceText.Get("ClassroomReservations.Application.PhoneRequired"));
        var applicant = await rules.ResolveApplicantAsync(cancellationToken);
        if (applicant.Context is null)
            return ScheduleResult.Conflict(
                applicant.Error ?? SharedResourceText.Get("ClassroomReservations.Applicant.CollegeRequired"));

        var validation = await rules.ValidateSlotAsync(
            request.AcademicTermId,
            request.ReservationDate,
            request.StartPeriod,
            request.PeriodCount,
            cancellationToken);
        if (validation.Error is not null) return validation.Error;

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
        if (classroom is null) return ScheduleResult.Missing();
        if (request.AttendeeCount > classroom.Capacity)
            return ScheduleResult.Invalid(
                SharedResourceText.Get("ClassroomReservations.Application.CapacityExceeded", classroom.Capacity));

        var occupiedIds = await availabilityService.GetOccupiedClassroomIdsAsync(
            validation.Term!,
            request.ReservationDate,
            request.StartPeriod,
            request.PeriodCount,
            null,
            cancellationToken);
        if (occupiedIds.Contains(classroom.Id))
            return ScheduleResult.Conflict(SharedResourceText.Get("ClassroomReservations.Room.UnavailableAtTime"));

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
            return ScheduleResult.Conflict(SharedResourceText.Get("ClassroomReservations.Application.OverlappingDuplicate"));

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
            Notes = ScheduleRules.Normalize(request.Notes)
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
        return ScheduleResult.Created(reservation.Id);
    }

    internal async Task<ScheduleResult> Cancel(
        Guid id,
        CancellationToken cancellationToken)
    {
        var reservation = await db.ClassroomReservations
            .FirstOrDefaultAsync(item =>
                item.Id == id &&
                item.ApplicantUserId == scope.Current.UserId,
                cancellationToken);
        if (reservation is null) return ScheduleResult.Missing();
        if (reservation.Status is not (
                ClassroomReservationStatus.Submitted or
                ClassroomReservationStatus.Approved))
            return ScheduleResult.Conflict(SharedResourceText.Get("ClassroomReservations.Application.CannotCancelCurrentState"));
        if (reservation.ReservationDate < ReservationRules.TodayInChina())
            return ScheduleResult.Conflict(SharedResourceText.Get("ClassroomReservations.Application.ExpiredCannotCancel"));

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
        return ScheduleResult.Updated();
    }

    internal Task<ScheduleResult> Approve(
        Guid id,
        ReviewClassroomReservationRequest request,
        CancellationToken cancellationToken) =>
        ReviewAsync(id, true, request.Comment, cancellationToken);

    internal Task<ScheduleResult> Reject(
        Guid id,
        ReviewClassroomReservationRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Comment))
            return Task.FromResult<ScheduleResult>(
                ScheduleResult.Invalid(SharedResourceText.Get("ClassroomReservations.Review.CommentRequired")));
        return ReviewAsync(id, false, request.Comment, cancellationToken);
    }

    private async Task<ScheduleResult> ReviewAsync(
        Guid id,
        bool approve,
        string? comment,
        CancellationToken cancellationToken)
    {
        var collegeError = rules.ReviewCollegeError();
        if (collegeError is not null) return collegeError;
        var reviewerCollegeId = scope.Current.CollegeId!.Value;

        return await db.ExecuteInRetriableTransactionAsync<ScheduleResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var reservation = await db.ClassroomReservations
                    .Include(item => item.AcademicTerm)
                    .Include(item => item.Classroom)
                    .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
                if (reservation is null) return ScheduleResult.Missing();
                if (reservation.ApplicantCollegeId != reviewerCollegeId)
                    return new ScheduleResult(ScheduleStatus.Denied);
                if (reservation.Status != ClassroomReservationStatus.Submitted)
                    return ScheduleResult.Conflict(SharedResourceText.Get("ClassroomReservations.Review.AlreadyProcessed"));

                if (approve)
                {
                    if (reservation.ReservationDate < ReservationRules.TodayInChina())
                        return ScheduleResult.Conflict(SharedResourceText.Get("ClassroomReservations.Review.DatePassed"));
                    var validation = await rules.ValidateSlotAsync(
                        reservation.AcademicTermId,
                        reservation.ReservationDate,
                        reservation.StartPeriod,
                        reservation.PeriodCount,
                        cancellationToken);
                    if (validation.Error is not null) return validation.Error;
                    if (reservation.AttendeeCount > reservation.Classroom!.Capacity)
                        return ScheduleResult.Conflict(SharedResourceText.Get("ClassroomReservations.Review.ApplicantCountExceedsCapacity"));
                    var occupiedIds =
                        await availabilityService.GetOccupiedClassroomIdsAsync(
                            validation.Term!,
                            reservation.ReservationDate,
                            reservation.StartPeriod,
                            reservation.PeriodCount,
                            reservation.Id,
                            cancellationToken);
                    if (occupiedIds.Contains(reservation.ClassroomId))
                        return ScheduleResult.Conflict(
                            SharedResourceText.Get("ClassroomReservations.Messages.RoomOccupied"));
                }

                writer.Record(reservation, approve, ScheduleRules.Normalize(comment));
                db.Notifications.Add(NotificationText.Create(
                    reservation.ApplicantUserId,
                    approve ? NotificationText.Resource("Notifications.Templates.ClassroomReservations.Approved") : NotificationText.Resource("Notifications.Templates.ClassroomReservations.Rejected"),
                    approve
                        ? NotificationText.Resource("Notifications.Templates.ClassroomReservations.ApprovedDetail", reservation.ReservationDate)
                        : reservation.ReviewComment!,
                    "/classroom-reservations",
                    NotificationCategory.Approval));
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return ScheduleResult.Updated();
            },
            cancellationToken,
            IsolationLevel.Serializable);
    }
}
