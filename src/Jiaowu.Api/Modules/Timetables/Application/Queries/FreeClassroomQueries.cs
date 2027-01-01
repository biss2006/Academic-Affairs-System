using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Modules.Timetables.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Timetables.Application.Queries;

internal enum VacancyStatus { Available, MissingTerm, Unpublished, InvalidPeriod, OutsideTerm }

internal sealed record VacancyResult(VacancyStatus Status, object? Value = null);

internal sealed class FreeClassroomQueries(
    AppDbContext db, ClassroomReservationAvailabilityService reservationAvailability)
{
    public async Task<object> GetOptions(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var terms = await db.AcademicTerms.AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderByDescending(x => x.IsCurrent)
            .ThenBy(x => x.IsArchived)
            .ThenByDescending(x => x.StartDate)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.StartDate,
                x.EndDate,
                x.IsCurrent,
                x.IsArchived,
                HasPublishedTimetable = db.SchedulePlans.Any(plan =>
                    plan.AcademicTermId == x.Id &&
                    plan.Status == SchedulePlanStatus.Published)
            })
            .ToListAsync(cancellationToken);
        var selectedTermId = academicTermId
            ?? terms.FirstOrDefault(x => x.IsCurrent && x.HasPublishedTimetable)?.Id
            ?? terms.FirstOrDefault(x => !x.IsArchived && x.HasPublishedTimetable)?.Id
            ?? terms.FirstOrDefault(x => x.HasPublishedTimetable)?.Id;
        var campuses = await db.Campuses.AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Code)
            .Select(x => new { x.Id, x.Code, x.Name })
            .ToListAsync(cancellationToken);
        var buildings = await db.Buildings.AsNoTracking()
            .Where(x => x.IsEnabled && x.Campus!.IsEnabled)
            .OrderBy(x => x.Campus!.SortOrder)
            .ThenBy(x => x.SortOrder)
            .ThenBy(x => x.Code)
            .Select(x => new { x.Id, x.Code, x.Name, x.CampusId })
            .ToListAsync(cancellationToken);
        var timeSlots = selectedTermId.HasValue
            ? await db.ScheduleTimeSlots.AsNoTracking()
                .Where(x => x.AcademicTermId == selectedTermId.Value && x.IsEnabled)
                .OrderBy(x => x.PeriodNumber)
                .Select(x => new FreeClassroomTimeSlotDto(
                    x.PeriodNumber,
                    x.Name,
                    x.StartsAt.ToString("HH:mm"),
                    x.EndsAt.ToString("HH:mm")))
                .ToListAsync(cancellationToken)
            : [];
        if (timeSlots.Count == 0)
        {
            timeSlots = Enumerable.Range(1, 12)
                .Select(period => new FreeClassroomTimeSlotDto(
                    period,
                    SharedResourceText.Get("Exports.Timetable.Period", period),
                    "",
                    ""))
                .ToList();
        }
        return new
        {
            Terms = terms,
            SelectedTermId = selectedTermId,
            Campuses = campuses,
            Buildings = buildings,
            TimeSlots = timeSlots
        };
    }

    public async Task<VacancyResult> Get(
        Guid academicTermId,
        int week,
        int dayOfWeek,
        int startPeriod,
        int periodCount = 1,
        Guid? campusId = null,
        Guid? buildingId = null,
        int? minimumCapacity = null,
        CancellationToken cancellationToken = default)
    {
        var term = await db.AcademicTerms.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == academicTermId && x.IsEnabled,
                cancellationToken);
        if (term is null) return new(VacancyStatus.MissingTerm);
        var plan = await db.SchedulePlans.AsNoTracking()
            .Where(x =>
                x.AcademicTermId == academicTermId &&
                x.Status == SchedulePlanStatus.Published)
            .Select(x => new { x.Id, x.Version })
            .FirstOrDefaultAsync(cancellationToken);
        if (plan is null)
            return new(VacancyStatus.Unpublished);

        var requestedPeriods = Enumerable.Range(startPeriod, periodCount).ToArray();
        var configuredPeriodCount = await db.ScheduleTimeSlots.AsNoTracking()
            .CountAsync(x => x.AcademicTermId == academicTermId, cancellationToken);
        var activePeriodCount = configuredPeriodCount == 0
            ? requestedPeriods.Length
            : await db.ScheduleTimeSlots.AsNoTracking()
                .Where(x =>
                    x.AcademicTermId == academicTermId &&
                    x.IsEnabled)
                .WhereIn(requestedPeriods, x => x.PeriodNumber)
                .CountAsync(cancellationToken);
        if (activePeriodCount != requestedPeriods.Length)
            return new(VacancyStatus.InvalidPeriod);

        var reservationDate = ResolveReservationDate(term, week, dayOfWeek);
        if (reservationDate < term.StartDate || reservationDate > term.EndDate)
            return new(VacancyStatus.OutsideTerm);
        var occupiedIds =
            await reservationAvailability.GetOccupiedClassroomIdsAsync(
                term,
                reservationDate,
                startPeriod,
                periodCount,
                null,
                cancellationToken);

        var rooms = db.Classrooms.AsNoTracking()
            .Where(x =>
                x.IsEnabled &&
                x.Building!.IsEnabled &&
                x.Building.Campus!.IsEnabled)
            .WhereNotIn(occupiedIds, x => x.Id);
        if (campusId.HasValue)
            rooms = rooms.Where(x => x.Building!.CampusId == campusId.Value);
        if (buildingId.HasValue)
            rooms = rooms.Where(x => x.BuildingId == buildingId.Value);
        if (minimumCapacity.HasValue)
            rooms = rooms.Where(x => x.Capacity >= minimumCapacity.Value);
        var result = await rooms
            .OrderBy(x => x.Building!.Campus!.SortOrder)
            .ThenBy(x => x.Building!.SortOrder)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.Capacity,
                x.BuildingId,
                BuildingName = x.Building!.Name,
                CampusId = x.Building.CampusId,
                CampusName = x.Building.Campus!.Name
            })
            .ToListAsync(cancellationToken);
        return new(VacancyStatus.Available, new
        {
            Term = term,
            Plan = plan,
            Week = week,
            DayOfWeek = dayOfWeek,
            StartPeriod = startPeriod,
            PeriodCount = periodCount,
            Items = result
        });
    }

    private static DateOnly ResolveReservationDate(
        AcademicTerm term,
        int week,
        int dayOfWeek)
    {
        var startDay = (int)term.StartDate.DayOfWeek;
        var daysSinceMonday = (startDay + 6) % 7;
        var firstWeekMonday = term.StartDate.AddDays(-daysSinceMonday);
        return firstWeekMonday.AddDays((week - 1) * 7 + dayOfWeek - 1);
    }
}
