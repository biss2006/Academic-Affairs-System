using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Timetables;

public sealed class ClassroomReservationAvailabilityService(AppDbContext db)
{
    public async Task<HashSet<Guid>> GetOccupiedClassroomIdsAsync(
        AcademicTerm term,
        DateOnly reservationDate,
        int startPeriod,
        int periodCount,
        Guid? excludedReservationId,
        CancellationToken cancellationToken)
    {
        var occupiedIds = new HashSet<Guid>();
        var unavailableRoomIds = await db.Classrooms.AsNoTracking()
            .Where(x => x.AvailabilityStatus != ClassroomAvailabilityStatus.Normal)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        occupiedIds.UnionWith(unavailableRoomIds);
        var (week, dayOfWeek) = ResolveTeachingWeek(term, reservationDate);

        var hasProjection = await db.PublishedScheduleOccurrences.AsNoTracking()
            .AnyAsync(entry => entry.AcademicTermId == term.Id, cancellationToken);
        if (hasProjection)
        {
            var projectedRoomIds = await db.PublishedScheduleOccurrences.AsNoTracking()
                .Where(entry => entry.AcademicTermId == term.Id && entry.Week == week &&
                    entry.DayOfWeek == dayOfWeek && entry.ClassroomId.HasValue &&
                    entry.StartPeriod < startPeriod + periodCount &&
                    startPeriod < entry.StartPeriod + entry.PeriodCount)
                .Select(entry => entry.ClassroomId!.Value)
                .ToListAsync(cancellationToken);
            occupiedIds.UnionWith(projectedRoomIds);
        }
        else
        {
            var scheduleEntries = await db.ScheduleEntries.AsNoTracking()
                .Where(entry => entry.ClassroomId.HasValue &&
                    entry.SchedulePlan!.AcademicTermId == term.Id &&
                    entry.SchedulePlan.Status == SchedulePlanStatus.Published &&
                    entry.DayOfWeek == dayOfWeek && entry.StartWeek <= week &&
                    entry.EndWeek >= week && entry.StartPeriod < startPeriod + periodCount &&
                    startPeriod < entry.StartPeriod + entry.PeriodCount)
                .Select(entry => new { entry.ClassroomId, entry.WeekPattern, entry.StartPeriod, entry.PeriodCount })
                .ToListAsync(cancellationToken);
            foreach (var entry in scheduleEntries.Where(entry =>
                         FreeClassroomRules.MatchesWeek(entry.WeekPattern, week) &&
                         FreeClassroomRules.PeriodsOverlap(startPeriod, periodCount, entry.StartPeriod, entry.PeriodCount)))
                occupiedIds.Add(entry.ClassroomId!.Value);
        }

        var examRoomIds = await db.ExamSessions.AsNoTracking()
            .Where(session =>
                session.ClassroomId.HasValue &&
                session.ExamPlan!.AcademicTermId == term.Id &&
                session.ExamPlan.Status == ExamPlanStatus.Published &&
                session.ExamDate == reservationDate &&
                session.StartPeriod < startPeriod + periodCount &&
                startPeriod < session.StartPeriod + session.PeriodCount)
            .Select(session => session.ClassroomId!.Value)
            .ToListAsync(cancellationToken);
        occupiedIds.UnionWith(examRoomIds);

        var mixedExamRoomIds = await db.ExamRooms.AsNoTracking()
            .Where(room =>
                room.ExamPlan!.AcademicTermId == term.Id &&
                room.ExamPlan.Status == ExamPlanStatus.Published &&
                room.ExamDate == reservationDate &&
                room.StartPeriod < startPeriod + periodCount &&
                startPeriod < room.StartPeriod + room.PeriodCount)
            .Select(room => room.ClassroomId)
            .ToListAsync(cancellationToken);
        occupiedIds.UnionWith(mixedExamRoomIds);

        var makeupExamRoomIds = await db.MakeupExamSessions.AsNoTracking()
            .Where(session =>
                session.ClassroomId.HasValue &&
                session.MakeupExamPlan!.AcademicTermId == term.Id &&
                session.MakeupExamPlan.Status == MakeupExamPlanStatus.Published &&
                session.ExamDate == reservationDate &&
                session.StartPeriod < startPeriod + periodCount &&
                startPeriod < session.StartPeriod + session.PeriodCount)
            .Select(session => session.ClassroomId!.Value)
            .ToListAsync(cancellationToken);
        occupiedIds.UnionWith(makeupExamRoomIds);

        var experimentRoomIds = await db.ExperimentSessions.AsNoTracking()
            .Where(session =>
                session.ExperimentProject!.TeachingTask!.AcademicTermId ==
                    term.Id &&
                session.ExperimentProject.Status !=
                    ExperimentProjectStatus.Closed &&
                session.Status == ExperimentSessionStatus.Scheduled &&
                session.SessionDate == reservationDate &&
                session.StartPeriod < startPeriod + periodCount &&
                startPeriod < session.StartPeriod + session.PeriodCount)
            .Select(session => session.ClassroomId)
            .ToListAsync(cancellationToken);
        occupiedIds.UnionWith(experimentRoomIds);

        var reservationQuery = db.ClassroomReservations.AsNoTracking()
            .Where(reservation =>
                reservation.AcademicTermId == term.Id &&
                reservation.Status == ClassroomReservationStatus.Approved &&
                reservation.ReservationDate == reservationDate &&
                reservation.StartPeriod < startPeriod + periodCount &&
                startPeriod <
                    reservation.StartPeriod + reservation.PeriodCount);
        if (excludedReservationId.HasValue)
            reservationQuery = reservationQuery.Where(reservation =>
                reservation.Id != excludedReservationId.Value);
        var reservationRoomIds = await reservationQuery
            .Select(reservation => reservation.ClassroomId)
            .ToListAsync(cancellationToken);
        occupiedIds.UnionWith(reservationRoomIds);
        return occupiedIds;
    }

    public async Task<IReadOnlyDictionary<int, HashSet<Guid>>> GetOccupiedClassroomIdsByPeriodAsync(
        AcademicTerm term,
        DateOnly reservationDate,
        IReadOnlyCollection<int> periods,
        CancellationToken cancellationToken)
    {
        var requestedPeriods = periods.Distinct().Order().ToArray();
        if (requestedPeriods.Length == 0) return new Dictionary<int, HashSet<Guid>>();

        var firstPeriod = requestedPeriods[0];
        var lastPeriod = requestedPeriods[^1];
        var unavailableRoomIds = await db.Classrooms.AsNoTracking()
            .Where(x => x.AvailabilityStatus != ClassroomAvailabilityStatus.Normal)
            .Select(x => x.Id).ToListAsync(cancellationToken);
        var occupied = requestedPeriods.ToDictionary(
            period => period,
            _ => new HashSet<Guid>(unavailableRoomIds));
        void Add(Guid classroomId, int startPeriod, int periodCount)
        {
            foreach (var period in requestedPeriods.Where(period =>
                         FreeClassroomRules.PeriodsOverlap(period, 1, startPeriod, periodCount)))
                occupied[period].Add(classroomId);
        }

        var (week, dayOfWeek) = ResolveTeachingWeek(term, reservationDate);
        var hasProjection = await db.PublishedScheduleOccurrences.AsNoTracking()
            .AnyAsync(entry => entry.AcademicTermId == term.Id, cancellationToken);
        if (hasProjection)
        {
            var entries = await db.PublishedScheduleOccurrences.AsNoTracking()
                .Where(entry => entry.AcademicTermId == term.Id && entry.Week == week &&
                    entry.DayOfWeek == dayOfWeek && entry.ClassroomId.HasValue &&
                    entry.StartPeriod <= lastPeriod && entry.StartPeriod + entry.PeriodCount > firstPeriod)
                .Select(entry => new { ClassroomId = entry.ClassroomId!.Value, entry.StartPeriod, entry.PeriodCount })
                .ToListAsync(cancellationToken);
            foreach (var entry in entries) Add(entry.ClassroomId, entry.StartPeriod, entry.PeriodCount);
        }
        else
        {
            var entries = await db.ScheduleEntries.AsNoTracking()
                .Where(entry => entry.ClassroomId.HasValue && entry.SchedulePlan!.AcademicTermId == term.Id &&
                    entry.SchedulePlan.Status == SchedulePlanStatus.Published && entry.DayOfWeek == dayOfWeek &&
                    entry.StartWeek <= week && entry.EndWeek >= week && entry.StartPeriod <= lastPeriod &&
                    entry.StartPeriod + entry.PeriodCount > firstPeriod)
                .Select(entry => new { ClassroomId = entry.ClassroomId!.Value, entry.WeekPattern, entry.StartPeriod, entry.PeriodCount })
                .ToListAsync(cancellationToken);
            foreach (var entry in entries.Where(entry => FreeClassroomRules.MatchesWeek(entry.WeekPattern, week)))
                Add(entry.ClassroomId, entry.StartPeriod, entry.PeriodCount);
        }

        var examSessions = await db.ExamSessions.AsNoTracking()
            .Where(session => session.ClassroomId.HasValue && session.ExamPlan!.AcademicTermId == term.Id &&
                session.ExamPlan.Status == ExamPlanStatus.Published && session.ExamDate == reservationDate &&
                session.StartPeriod <= lastPeriod && session.StartPeriod + session.PeriodCount > firstPeriod)
            .Select(session => new { ClassroomId = session.ClassroomId!.Value, session.StartPeriod, session.PeriodCount })
            .ToListAsync(cancellationToken);
        foreach (var entry in examSessions) Add(entry.ClassroomId, entry.StartPeriod, entry.PeriodCount);

        var examRooms = await db.ExamRooms.AsNoTracking()
            .Where(room => room.ExamPlan!.AcademicTermId == term.Id && room.ExamPlan.Status == ExamPlanStatus.Published &&
                room.ExamDate == reservationDate && room.StartPeriod <= lastPeriod && room.StartPeriod + room.PeriodCount > firstPeriod)
            .Select(room => new { room.ClassroomId, room.StartPeriod, room.PeriodCount }).ToListAsync(cancellationToken);
        foreach (var entry in examRooms) Add(entry.ClassroomId, entry.StartPeriod, entry.PeriodCount);

        var makeupSessions = await db.MakeupExamSessions.AsNoTracking()
            .Where(session => session.ClassroomId.HasValue && session.MakeupExamPlan!.AcademicTermId == term.Id &&
                session.MakeupExamPlan.Status == MakeupExamPlanStatus.Published && session.ExamDate == reservationDate &&
                session.StartPeriod <= lastPeriod && session.StartPeriod + session.PeriodCount > firstPeriod)
            .Select(session => new { ClassroomId = session.ClassroomId!.Value, session.StartPeriod, session.PeriodCount })
            .ToListAsync(cancellationToken);
        foreach (var entry in makeupSessions) Add(entry.ClassroomId, entry.StartPeriod, entry.PeriodCount);

        var experiments = await db.ExperimentSessions.AsNoTracking()
            .Where(session => session.ExperimentProject!.TeachingTask!.AcademicTermId == term.Id &&
                session.ExperimentProject.Status != ExperimentProjectStatus.Closed &&
                session.Status == ExperimentSessionStatus.Scheduled && session.SessionDate == reservationDate &&
                session.StartPeriod <= lastPeriod && session.StartPeriod + session.PeriodCount > firstPeriod)
            .Select(session => new { session.ClassroomId, session.StartPeriod, session.PeriodCount }).ToListAsync(cancellationToken);
        foreach (var entry in experiments) Add(entry.ClassroomId, entry.StartPeriod, entry.PeriodCount);

        var reservations = await db.ClassroomReservations.AsNoTracking()
            .Where(reservation => reservation.AcademicTermId == term.Id && reservation.Status == ClassroomReservationStatus.Approved &&
                reservation.ReservationDate == reservationDate && reservation.StartPeriod <= lastPeriod &&
                reservation.StartPeriod + reservation.PeriodCount > firstPeriod)
            .Select(reservation => new { reservation.ClassroomId, reservation.StartPeriod, reservation.PeriodCount })
            .ToListAsync(cancellationToken);
        foreach (var entry in reservations) Add(entry.ClassroomId, entry.StartPeriod, entry.PeriodCount);

        return occupied;
    }

    public static (int Week, int DayOfWeek) ResolveTeachingWeek(
        AcademicTerm term,
        DateOnly date)
    {
        var termStartDay = (int)term.StartDate.DayOfWeek;
        var daysSinceMonday = (termStartDay + 6) % 7;
        var firstWeekMonday = term.StartDate.AddDays(-daysSinceMonday);
        var week = (date.DayNumber - firstWeekMonday.DayNumber) / 7 + 1;
        var dayOfWeek = ((int)date.DayOfWeek + 6) % 7 + 1;
        return (week, dayOfWeek);
    }
}
