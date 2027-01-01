using Jiaowu.Api.Modules.Examinations.Domain;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Infrastructure.Notifications;
using static Jiaowu.Api.Infrastructure.Notifications.NotificationText;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

public sealed partial class ExamArrangementService
{
    private async Task<List<RoomOccupancy>> LoadOccupiedRoomsAsync(
        ExamPlan plan,
        IReadOnlySet<Guid> targetSessionIds,
        IReadOnlySet<Guid> replacedRoomIds,
        CancellationToken cancellationToken)
    {
        var occupied = plan.Rooms
            .Where(x => !replacedRoomIds.Contains(x.Id))
            .Select(x => new RoomOccupancy(
                x.ClassroomId,
                x.StartsAt,
                x.EndsAt))
            .ToList();
        occupied.AddRange(plan.Sessions
            .Where(x =>
                !targetSessionIds.Contains(x.Id) &&
                x.ClassroomId.HasValue)
            .Select(x => new RoomOccupancy(
                x.ClassroomId!.Value,
                x.StartsAt,
                x.EndsAt)));

        var externalRooms = await db.ExamRooms.AsNoTracking()
            .Where(x =>
                x.ExamPlanId != plan.Id &&
                x.ExamPlan!.Status != ExamPlanStatus.Archived)
            .Select(x => new RoomOccupancy(
                x.ClassroomId,
                x.StartsAt,
                x.EndsAt))
            .ToListAsync(cancellationToken);
        occupied.AddRange(externalRooms);

        var externalLegacyRooms = await db.ExamSessions.AsNoTracking()
            .Where(x =>
                x.ExamPlanId != plan.Id &&
                x.ExamPlan!.Status != ExamPlanStatus.Archived &&
                x.ClassroomId != null)
            .Select(x => new RoomOccupancy(
                x.ClassroomId!.Value,
                x.StartsAt,
                x.EndsAt))
            .ToListAsync(cancellationToken);
        occupied.AddRange(externalLegacyRooms);
        return occupied;
    }

    private async Task<List<Teacher>> FindInvigilatorsAsync(
        ExamRoomAssignment room,
        int needed,
        HashSet<Guid> excludedTeacherIds,
        List<InvigilatorOccupancy> occupied,
        CancellationToken cancellationToken)
    {
        var busyTeacherIds = occupied
            .Where(x => ExamConflictRules.TimeOverlaps(
                x.StartsAt,
                x.EndsAt,
                room.StartsAt,
                room.EndsAt))
            .Select(x => x.TeacherId)
            .ToHashSet();

        var databaseBusyIds = await db.ExamRoomInvigilators.AsNoTracking()
            .Where(x =>
                x.ExamRoomId != room.Id &&
                x.ExamRoom!.ExamPlan!.Status != ExamPlanStatus.Archived &&
                x.ExamRoom.StartsAt < room.EndsAt &&
                room.StartsAt < x.ExamRoom.EndsAt)
            .Select(x => x.TeacherId)
            .ToListAsync(cancellationToken);
        foreach (var teacherId in databaseBusyIds)
            busyTeacherIds.Add(teacherId);

        var legacyBusyIds = await db.ExamSessionInvigilators.AsNoTracking()
            .Where(x =>
                x.ExamSession!.ExamPlan!.Status != ExamPlanStatus.Archived &&
                x.ExamSession.StartsAt < room.EndsAt &&
                room.StartsAt < x.ExamSession.EndsAt)
            .Select(x => x.TeacherId)
            .ToListAsync(cancellationToken);
        foreach (var teacherId in legacyBusyIds)
            busyTeacherIds.Add(teacherId);
        foreach (var teacherId in excludedTeacherIds)
            busyTeacherIds.Add(teacherId);

        var candidates = await InvigilatorCandidateQuery
            .Create(db, busyTeacherIds)
            .ToListAsync(cancellationToken);
        return candidates
            .OrderBy(_ => Random.Shared.Next())
            .Take(needed)
            .ToList();
    }

    private static List<Classroom> SelectRooms(
        IReadOnlyCollection<Classroom> availableRooms,
        int candidateCount)
    {
        var remainingRooms = availableRooms.ToList();
        var selected = new List<Classroom>();
        var remainingSeats = candidateCount;
        while (remainingSeats > 0 && remainingRooms.Count > 0)
        {
            var room = remainingRooms
                           .Where(x => x.Capacity / 2 >= remainingSeats)
                           .OrderBy(x => x.Capacity / 2)
                           .ThenBy(x => x.Name)
                           .FirstOrDefault()
                       ?? remainingRooms
                           .OrderByDescending(x => x.Capacity / 2)
                           .ThenBy(x => x.Name)
                           .First();
            selected.Add(room);
            remainingRooms.Remove(room);
            remainingSeats -= room.Capacity / 2;
        }
        return selected;
    }
}
