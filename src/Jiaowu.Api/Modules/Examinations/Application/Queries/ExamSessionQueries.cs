using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Modules.Examinations.Application.Queries;

internal sealed class ExamSessionQueries(AppDbContext db, IStringLocalizer<SharedResource>? localizer)
{
    public async Task<ExamResult> GetAvailableClassroomsAsync(
        Guid academicTermId,
        DateOnly examDate,
        int startPeriod,
        int periodCount,
        Guid? requiredBuildingId,
        Guid? planId,
        Guid? excludeSessionId,
        CancellationToken cancellationToken)
    {
        var timeResult = await ResolveExamTimeAsync(
            academicTermId, examDate, startPeriod, periodCount, cancellationToken);
        if (timeResult.Error is not null) return timeResult.Error;
        var (startsAt, endsAt) = (timeResult.StartsAt, timeResult.EndsAt);

        var query = db.Classrooms.AsNoTracking()
            .Where(x => x.IsEnabled);

        if (requiredBuildingId.HasValue)
            query = query.Where(x => x.BuildingId == requiredBuildingId.Value);

        // Exclude classrooms already occupied
        var occupiedQuery = db.ExamSessions.AsNoTracking()
            .Where(x => x.ClassroomId != null &&
                        x.StartsAt < endsAt && startsAt < x.EndsAt);
        if (planId.HasValue)
            occupiedQuery = occupiedQuery.Where(x => x.ExamPlanId == planId.Value);
        if (excludeSessionId.HasValue)
            occupiedQuery = occupiedQuery.Where(x => x.Id != excludeSessionId.Value);

        var occupiedIds = await occupiedQuery.Select(x => x.ClassroomId!.Value)
            .ToListAsync(cancellationToken);
        var occupiedRoomQuery = db.ExamRooms.AsNoTracking()
            .Where(x => x.StartsAt < endsAt && startsAt < x.EndsAt);
        if (planId.HasValue)
            occupiedRoomQuery = occupiedRoomQuery.Where(
                x => x.ExamPlanId == planId.Value);
        if (excludeSessionId.HasValue)
            occupiedRoomQuery = occupiedRoomQuery.Where(
                x => !x.SessionLinks.Any(link =>
                    link.ExamSessionId == excludeSessionId.Value));
        occupiedIds.AddRange(await occupiedRoomQuery
            .Select(x => x.ClassroomId)
            .ToListAsync(cancellationToken));
        occupiedIds = occupiedIds.Distinct().ToList();

        if (occupiedIds.Count > 0)
            query = query.WhereNotIn(occupiedIds, x => x.Id);

        return ExamResult.Found(await query.OrderBy(x => x.Building!.Name)
            .ThenBy(x => x.Capacity)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Capacity,
                x.RoomType,
                x.BuildingId,
                BuildingName = x.Building!.Name
            }).ToListAsync(cancellationToken));
    }

    public async Task<ExamResult> GetAvailableTeachersAsync(
        Guid academicTermId,
        DateOnly examDate,
        int startPeriod,
        int periodCount,
        Guid? planId,
        Guid? excludeSessionId,
        CancellationToken cancellationToken)
    {
        var timeResult = await ResolveExamTimeAsync(
            academicTermId, examDate, startPeriod, periodCount, cancellationToken);
        if (timeResult.Error is not null) return timeResult.Error;
        var (startsAt, endsAt) = (timeResult.StartsAt, timeResult.EndsAt);

        var busyQuery = db.ExamSessionInvigilators.AsNoTracking()
            .Where(x => x.ExamSession!.StartsAt < endsAt &&
                        startsAt < x.ExamSession!.EndsAt);
        if (planId.HasValue)
            busyQuery = busyQuery.Where(x => x.ExamSession!.ExamPlanId == planId.Value);
        if (excludeSessionId.HasValue)
            busyQuery = busyQuery.Where(x => x.ExamSessionId != excludeSessionId.Value);

        var busyIds = await busyQuery.Select(x => x.TeacherId)
            .ToListAsync(cancellationToken);
        var roomBusyQuery = db.ExamRoomInvigilators.AsNoTracking()
            .Where(x => x.ExamRoom!.StartsAt < endsAt &&
                        startsAt < x.ExamRoom.EndsAt);
        if (planId.HasValue)
            roomBusyQuery = roomBusyQuery.Where(
                x => x.ExamRoom!.ExamPlanId == planId.Value);
        if (excludeSessionId.HasValue)
            roomBusyQuery = roomBusyQuery.Where(
                x => !x.ExamRoom!.SessionLinks.Any(link =>
                    link.ExamSessionId == excludeSessionId.Value));
        busyIds.AddRange(await roomBusyQuery
            .Select(x => x.TeacherId)
            .ToListAsync(cancellationToken));
        busyIds = busyIds.Distinct().ToList();

        return ExamResult.Found(await db.Teachers.AsNoTracking()
            .Where(x => x.Status == TeacherStatus.Active)
            .WhereNotIn(busyIds, x => x.Id)
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.TeacherNumber,
                x.Name,
                x.Title,
                CollegeName = x.College!.Name
            }).ToListAsync(cancellationToken));
    }

    public async Task<ExamResult> GetTimeSlotsForTermAsync(
        Guid academicTermId,
        CancellationToken cancellationToken) =>
        ExamResult.Found(await db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId && x.IsEnabled)
            .OrderBy(x => x.PeriodNumber)
            .Select(x => new
            {
                x.Id,
                x.PeriodNumber,
                x.Name,
                StartsAt = x.StartsAt.ToString("HH:mm"),
                EndsAt = x.EndsAt.ToString("HH:mm"),
                x.IsEnabled
            })
            .ToListAsync(cancellationToken));

    public async Task<(DateTime StartsAt, DateTime EndsAt, ExamResult? Error)> ResolveExamTimeAsync(
        Guid academicTermId,
        DateOnly examDate,
        int startPeriod,
        int periodCount,
        CancellationToken cancellationToken)
    {
        var slots = await db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId && x.IsEnabled)
            .OrderBy(x => x.PeriodNumber)
            .ToListAsync(cancellationToken);

        if (slots.Count == 0)
            return (default, default,
                ExamResult.Invalid(SharedResourceText.Get("Exams.Term.PeriodsNotConfigured")));

        var slotDict = slots.ToDictionary(x => x.PeriodNumber);
        var startSlot = slotDict.GetValueOrDefault(startPeriod);
        var endSlot = slotDict.GetValueOrDefault(startPeriod + periodCount - 1);

        if (startSlot is null)
            return (default, default,
                ExamResult.Invalid(SharedResourceText.Get(localizer, "Exams.Timetable.StartPeriodUnconfigured", startPeriod)));
        if (endSlot is null)
            return (default, default,
                ExamResult.Invalid(
                    SharedResourceText.Get("Exams.Session.EndPeriodOutsideTimetable", startPeriod + periodCount - 1)));

        return (
            examDate.ToDateTime(startSlot.StartsAt, DateTimeKind.Utc),
            examDate.ToDateTime(endSlot.EndsAt, DateTimeKind.Utc),
            null
        );
    }
}
