using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Modules.Scheduling.Contracts;

namespace Jiaowu.Api.Modules.Scheduling.Application.Queries;

internal sealed class ReservationQueries(
    AppDbContext db,
    ICurrentUserDataScope scope,
    ClassroomReservationAvailabilityService availabilityService)
{
    private readonly ReservationRules rules = new(db, scope);

    internal async Task<object> GetOptions(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var applicant = await rules.ResolveApplicantAsync(cancellationToken);
        var terms = await db.AcademicTerms.AsNoTracking()
            .Where(term => term.IsEnabled && !term.IsArchived)
            .OrderByDescending(term => term.IsCurrent)
            .ThenByDescending(term => term.StartDate)
            .Select(term => new
            {
                term.Id,
                term.Name,
                term.StartDate,
                term.EndDate,
                term.IsCurrent,
                HasPublishedTimetable = db.SchedulePlans.Any(plan =>
                    plan.AcademicTermId == term.Id &&
                    plan.Status == SchedulePlanStatus.Published)
            })
            .ToListAsync(cancellationToken);
        var selectedTermId = academicTermId
            ?? terms.FirstOrDefault(term =>
                term.IsCurrent && term.HasPublishedTimetable)?.Id
            ?? terms.FirstOrDefault(term => term.HasPublishedTimetable)?.Id
            ?? terms.FirstOrDefault()?.Id;
        var campuses = await db.Campuses.AsNoTracking()
            .Where(campus => campus.IsEnabled)
            .OrderBy(campus => campus.SortOrder)
            .ThenBy(campus => campus.Code)
            .Select(campus => new { campus.Id, campus.Code, campus.Name })
            .ToListAsync(cancellationToken);
        var buildings = await db.Buildings.AsNoTracking()
            .Where(building =>
                building.IsEnabled &&
                building.Campus!.IsEnabled)
            .OrderBy(building => building.Campus!.SortOrder)
            .ThenBy(building => building.SortOrder)
            .ThenBy(building => building.Code)
            .Select(building => new
            {
                building.Id,
                building.Code,
                building.Name,
                building.CampusId
            })
            .ToListAsync(cancellationToken);
        var classrooms = await db.Classrooms.AsNoTracking()
            .Where(classroom =>
                classroom.IsEnabled &&
                classroom.Building!.IsEnabled &&
                classroom.Building.Campus!.IsEnabled)
            .OrderBy(classroom => classroom.Building!.Campus!.SortOrder)
            .ThenBy(classroom => classroom.Building!.SortOrder)
            .ThenBy(classroom => classroom.Code)
            .Select(classroom => new
            {
                classroom.Id,
                classroom.Code,
                classroom.Name,
                classroom.BuildingId,
                classroom.Capacity,
                classroom.RoomType
            })
            .ToListAsync(cancellationToken);
        var timeSlots = await LoadTimeSlotsAsync(
            selectedTermId,
            cancellationToken);

        return new
        {
            Applicant = applicant.Context is null
                ? null
                : new
                {
                    applicant.Context.User.Id,
                    applicant.Context.User.DisplayName,
                    CollegeId = applicant.Context.CollegeId,
                    CollegeName = applicant.Context.CollegeName
                },
            ApplicantProblem = applicant.Error,
            Terms = terms,
            SelectedTermId = selectedTermId,
            Campuses = campuses,
            Buildings = buildings,
            Classrooms = classrooms,
            TimeSlots = timeSlots
        };
    }

    internal async Task<object> GetAvailability(
        AcademicTerm term, DateOnly reservationDate, int startPeriod, int periodCount,
        Guid? campusId, Guid? buildingId, int? attendeeCount, CancellationToken cancellationToken)
    {
        var occupiedIds = await availabilityService.GetOccupiedClassroomIdsAsync(
            term,
            reservationDate,
            startPeriod,
            periodCount,
            null,
            cancellationToken);
        var rooms = db.Classrooms.AsNoTracking()
            .Where(classroom =>
                classroom.IsEnabled &&
                classroom.Building!.IsEnabled &&
                classroom.Building.Campus!.IsEnabled)
            .WhereNotIn(occupiedIds, classroom => classroom.Id);
        if (campusId.HasValue)
            rooms = rooms.Where(room =>
                room.Building!.CampusId == campusId.Value);
        if (buildingId.HasValue)
            rooms = rooms.Where(room => room.BuildingId == buildingId.Value);
        if (attendeeCount.HasValue)
            rooms = rooms.Where(room => room.Capacity >= attendeeCount.Value);

        var items = await rooms
            .OrderBy(room => room.Building!.Campus!.SortOrder)
            .ThenBy(room => room.Building!.SortOrder)
            .ThenBy(room => room.Code)
            .Select(room => new
            {
                room.Id,
                room.Code,
                room.Name,
                room.Capacity,
                room.RoomType,
                room.BuildingId,
                BuildingName = room.Building!.Name,
                CampusId = room.Building.CampusId,
                CampusName = room.Building.Campus!.Name
            })
            .ToListAsync(cancellationToken);
        return new { Items = items };
    }

    internal async Task<PagedResult<ClassroomReservationDto>> GetMine(
        ClassroomReservationStatus? status,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = db.ClassroomReservations.AsNoTracking()
            .Where(reservation =>
                reservation.ApplicantUserId == scope.Current.UserId);
        if (status.HasValue)
            query = query.Where(reservation => reservation.Status == status.Value);
        return await BuildPageAsync(query, page, pageSize, cancellationToken);
    }

    internal async Task<PagedResult<ClassroomReservationDto>> GetReviewQueue(
        ClassroomReservationStatus? status,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var collegeId = scope.Current.CollegeId!.Value;
        var query = db.ClassroomReservations.AsNoTracking()
            .Where(reservation => reservation.ApplicantCollegeId == collegeId);
        if (status.HasValue)
            query = query.Where(reservation => reservation.Status == status.Value);
        else
            query = query.Where(reservation =>
                reservation.Status == ClassroomReservationStatus.Submitted);
        return await BuildPageAsync(query, page, pageSize, cancellationToken);
    }

    private async Task<PagedResult<ClassroomReservationDto>> BuildPageAsync(
        IQueryable<ClassroomReservation> query,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(reservation =>
                reservation.Status == ClassroomReservationStatus.Submitted)
            .ThenByDescending(reservation => reservation.CreatedAt)
            .ThenByDescending(reservation => reservation.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(reservation => new ClassroomReservationDto(
                reservation.Id,
                reservation.ApplicantUserId,
                reservation.ApplicantName,
                reservation.ApplicantCollegeId,
                reservation.ApplicantCollege!.Name,
                reservation.AcademicTermId,
                reservation.AcademicTerm!.Name,
                reservation.ClassroomId,
                reservation.Classroom!.Code,
                reservation.Classroom.Name,
                reservation.Classroom.Building!.Name,
                reservation.Classroom.Building.Campus!.Name,
                reservation.ReservationDate,
                reservation.StartPeriod,
                reservation.PeriodCount,
                reservation.AttendeeCount,
                reservation.Purpose,
                reservation.ContactPhone,
                reservation.Notes,
                reservation.Status,
                reservation.ReviewComment,
                reservation.ReviewedAt,
                reservation.CancelledAt,
                reservation.CreatedAt))
            .ToListAsync(cancellationToken);
        return new PagedResult<ClassroomReservationDto>(
            items,
            total,
            page,
            pageSize);
    }

    private async Task<List<ClassroomReservationTimeSlotDto>> LoadTimeSlotsAsync(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var result = academicTermId.HasValue
            ? await db.ScheduleTimeSlots.AsNoTracking()
                .Where(slot =>
                    slot.AcademicTermId == academicTermId.Value &&
                    slot.IsEnabled)
                .OrderBy(slot => slot.PeriodNumber)
                .Select(slot => new ClassroomReservationTimeSlotDto(
                    slot.PeriodNumber,
                    slot.Name,
                    slot.StartsAt.ToString("HH:mm"),
                    slot.EndsAt.ToString("HH:mm")))
                .ToListAsync(cancellationToken)
            : [];
        return result.Count > 0
            ? result
            : Enumerable.Range(1, 12)
                .Select(period => new ClassroomReservationTimeSlotDto(
                    period,
                    SharedResourceText.Get("Exports.Timetable.Period", period),
                    "",
                    ""))
                .ToList();
    }
}
