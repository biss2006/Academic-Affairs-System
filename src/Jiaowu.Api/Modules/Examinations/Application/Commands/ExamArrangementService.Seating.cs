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
    private static List<CandidateSeat> InterleaveCandidates(
        IReadOnlyCollection<ExamSession> sessions,
        IReadOnlyCollection<TeachingTaskRosterEntry> roster,
        IReadOnlyDictionary<Guid, ExamSession> sessionByTaskId)
    {
        var sessionIds = sessions.Select(x => x.Id).ToHashSet();
        var queues = roster
            .Where(x =>
                sessionByTaskId.TryGetValue(
                    x.TeachingTaskId,
                    out var session) &&
                sessionIds.Contains(session.Id))
            .GroupBy(x => x.TeachingTaskId)
            .OrderBy(x => sessionByTaskId[x.Key].TeachingTask!.TaskNumber)
            .Select(group => new Queue<CandidateSeat>(
                group.OrderBy(x => x.StudentNumber)
                    .Select(x => new CandidateSeat(
                        sessionByTaskId[x.TeachingTaskId].Id,
                        x.StudentId,
                        x.StudentNumber))))
            .ToList();

        var result = new List<CandidateSeat>();
        var assignedStudentIds = new HashSet<Guid>();
        while (queues.Any(x => x.Count > 0))
        {
            foreach (var queue in queues)
            {
                while (queue.Count > 0)
                {
                    var candidate = queue.Dequeue();
                    if (!assignedStudentIds.Add(candidate.StudentId))
                        continue;
                    result.Add(candidate);
                    break;
                }
            }
        }
        return result;
    }

    private static ExamRoomAssignment CreateLegacyRoom(
        ExamPlan plan,
        ExamSession session,
        IEnumerable<TeachingTaskRosterEntry> roster)
    {
        var students = roster
            .OrderBy(x => x.StudentNumber)
            .ToList();
        return new ExamRoomAssignment
        {
            ExamPlanId = plan.Id,
            CourseId = session.TeachingTask!.CourseId,
            ClassroomId = session.ClassroomId!.Value,
            ExamDate = session.ExamDate,
            StartPeriod = session.StartPeriod,
            PeriodCount = session.PeriodCount,
            StartsAt = session.StartsAt,
            EndsAt = session.EndsAt,
            RequiredInvigilatorCount = session.RequiredInvigilatorCount,
            SessionLinks =
            [
                new ExamRoomSession
                {
                    ExamSessionId = session.Id
                }
            ],
            Seats = students.Select((student, index) =>
                new ExamSeatAssignment
                {
                    ExamSessionId = session.Id,
                    StudentId = student.StudentId,
                    SeatNumber = index + 1
                }).ToList(),
            Invigilators = session.Invigilators.Select(x =>
                new ExamRoomInvigilator
                {
                    TeacherId = x.TeacherId
                }).ToList()
        };
    }

    private static RoomGroupKey GroupKey(ExamSession session)
    {
        var buildingIds = ParseBuildingIds(session.RequiredBuildingIds);
        if (session.RequiredBuildingId.HasValue)
            buildingIds.Add(session.RequiredBuildingId.Value);
        var key = buildingIds.Count == 0
            ? string.Empty
            : string.Join(",", buildingIds.OrderBy(x => x));
        return new(
            session.TeachingTask!.CourseId,
            session.ExamDate,
            session.StartPeriod,
            session.PeriodCount,
            key);
    }

    private static HashSet<Guid> ParseBuildingIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<HashSet<Guid>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static void ComputeTimesFromSlots(
        ExamSession session,
        IReadOnlyDictionary<int, ScheduleTimeSlot> timeSlotLookup)
    {
        var startSlot = timeSlotLookup.GetValueOrDefault(session.StartPeriod);
        var endSlot = timeSlotLookup.GetValueOrDefault(
            session.StartPeriod + session.PeriodCount - 1);
        if (startSlot is null || endSlot is null) return;

        session.StartsAt = session.ExamDate.ToDateTime(
            startSlot.StartsAt,
            DateTimeKind.Utc);
        session.EndsAt = session.ExamDate.ToDateTime(
            endSlot.EndsAt,
            DateTimeKind.Utc);
    }
}
