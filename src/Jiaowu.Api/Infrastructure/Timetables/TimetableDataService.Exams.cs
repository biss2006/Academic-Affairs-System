using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Timetables;

public sealed partial class TimetableDataService
{
    private async Task<List<TimetableEntryDto>> LoadExamEntriesAsync(
        TimetableResourceType resourceType,
        Guid resourceId,
        Guid academicTermId,
        Guid? studentId,
        IReadOnlyList<TimetableSlotDto> slots,
        CancellationToken cancellationToken)
    {
        var slotLookup = slots.ToDictionary(x => x.PeriodNumber);
        var result = new List<TimetableEntryDto>();

        // ── Legacy sessions (ExamSessions with direct ClassroomId) ──
        var legacyQuery = db.ExamSessions.AsNoTracking()
            .Where(x => x.ExamPlan!.AcademicTermId == academicTermId &&
                        x.ExamPlan.Status == ExamPlanStatus.Published &&
                        x.ClassroomId != null);

        legacyQuery = ApplyLegacyResourceFilter(
            legacyQuery, resourceType, resourceId, studentId);
        if (resourceType == TimetableResourceType.Class && studentId.HasValue)
        {
            var rosterTaskIds = TeachingTaskRosterQuery.TaskIdsForStudent(db, studentId.Value);
            legacyQuery = legacyQuery.Where(x => rosterTaskIds.Contains(x.TeachingTaskId));
        }

        var legacySessions = await legacyQuery
            .TagWith("Timetable.LoadLegacyExamEntries")
            .OrderBy(x => x.ExamDate)
            .ThenBy(x => x.StartPeriod)
            .Select(x => new ExamSessionProjection(
                x.Id,
                x.Id,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                x.TeachingTask.Name,
                x.TeachingTask.Course!.Code,
                x.TeachingTask.Course.Name,
                x.TeachingTask.Teachers
                    .OrderByDescending(t => t.IsPrimary)
                    .Select(t => t.Teacher!.Name).ToList(),
                x.TeachingTask.Classes
                    .Select(c => c.AdministrativeClass!.Name).ToList(),
                x.Classroom!.Name,
                x.Classroom.Building!.Name,
                x.Classroom.Building.Campus!.Name,
                x.ExamDate,
                x.StartPeriod,
                x.PeriodCount,
                x.ExamPlan!.Name,
                x.Invigilators.Select(i => i.Teacher!.Name).ToList(),
                x.Notes,
                x.UpdatedAt))
            .ToListAsync(cancellationToken);

        result.AddRange(legacySessions.Select(x =>
            MapToEntryDto(x, slotLookup)));

        // ── Mixed-room sessions (ExamRoomAssignment) ──
        // Start from room/session links so the resource predicate stays in SQL.
        // Loading every room, seat and roster for the term made a single
        // timetable request scale with the entire exam plan.
        var mixedQuery = db.ExamRoomSessions.AsNoTracking()
            .Where(link =>
                link.ExamRoom!.ExamPlan!.AcademicTermId == academicTermId &&
                link.ExamRoom.ExamPlan.Status == ExamPlanStatus.Published);
        mixedQuery = ApplyMixedResourceFilter(
            mixedQuery, resourceType, resourceId, studentId);
        if (resourceType == TimetableResourceType.Class && studentId.HasValue)
        {
            var blockedTaskIds = TeachingTaskRosterQuery.BlockedTaskIdsForStudent(db, studentId.Value);
            mixedQuery = mixedQuery.Where(x => !blockedTaskIds.Contains(x.ExamSession!.TeachingTaskId));
        }

        var mixedSessions = await mixedQuery
            .TagWith("Timetable.LoadMixedExamEntries")
            .AsSplitQuery()
            .OrderBy(link => link.ExamRoom!.ExamDate)
            .ThenBy(link => link.ExamRoom!.StartPeriod)
            .ThenBy(link => link.ExamSession!.TeachingTask!.Course!.Code)
            .Select(link => new ExamSessionProjection(
                link.ExamSessionId,
                link.ExamRoomId,
                link.ExamSession!.TeachingTaskId,
                link.ExamSession.TeachingTask!.TaskNumber,
                link.ExamSession.TeachingTask.Name,
                link.ExamSession.TeachingTask.Course!.Code,
                link.ExamSession.TeachingTask.Course.Name,
                link.ExamSession.TeachingTask.Teachers
                    .OrderByDescending(t => t.IsPrimary)
                    .Select(t => t.Teacher!.Name).ToList(),
                link.ExamSession.TeachingTask.Classes
                    .Select(c => c.AdministrativeClass!.Name).ToList(),
                link.ExamRoom!.Classroom!.Name,
                link.ExamRoom.Classroom.Building!.Name,
                link.ExamRoom.Classroom.Building.Campus!.Name,
                link.ExamRoom.ExamDate,
                link.ExamRoom.StartPeriod,
                link.ExamRoom.PeriodCount,
                link.ExamRoom.ExamPlan!.Name,
                link.ExamRoom.Invigilators
                    .Select(i => i.Teacher!.Name).ToList(),
                null,
                link.ExamRoom.UpdatedAt))
            .ToListAsync(cancellationToken);

        if (resourceType == TimetableResourceType.Class && !studentId.HasValue)
        {
            result.AddRange(mixedSessions
                .GroupBy(x => x.ExamSessionId)
                .Select(group => MapClassExamEntryDto(group, slotLookup)));
        }
        else
        {
            result.AddRange(mixedSessions.Select(x =>
                MapToEntryDto(x, slotLookup)));
        }

        return result;
    }

    private static IQueryable<ExamRoomSession> ApplyMixedResourceFilter(
        IQueryable<ExamRoomSession> source,
        TimetableResourceType resourceType,
        Guid resourceId,
        Guid? studentId)
    {
        switch (resourceType)
        {
            case TimetableResourceType.Classroom:
                return source.Where(link =>
                    link.ExamRoom!.ClassroomId == resourceId);
            case TimetableResourceType.Teacher:
                return source.Where(link =>
                    link.ExamRoom!.Invigilators.Any(i =>
                        i.TeacherId == resourceId) ||
                    link.ExamSession!.TeachingTask!.Teachers.Any(t =>
                        t.TeacherId == resourceId));
            case TimetableResourceType.Class:
                if (studentId.HasValue)
                {
                    return source.Where(link =>
                        link.ExamRoom!.Seats.Any(s =>
                            s.StudentId == studentId.Value &&
                            s.ExamSessionId == link.ExamSessionId));
                }
                return source.Where(link =>
                    link.ExamSession!.TeachingTask!.Classes.Any(c =>
                        c.AdministrativeClassId == resourceId));
            default:
                return source;
        }
    }

    private IQueryable<ExamSession> ApplyLegacyResourceFilter(
        IQueryable<ExamSession> source,
        TimetableResourceType resourceType,
        Guid resourceId,
        Guid? studentId)
    {
        switch (resourceType)
        {
            case TimetableResourceType.Classroom:
                return source.Where(x => x.ClassroomId == resourceId);
            case TimetableResourceType.Teacher:
                return source.Where(x =>
                    x.Invigilators.Any(i => i.TeacherId == resourceId) ||
                    x.TeachingTask!.Teachers.Any(t => t.TeacherId == resourceId));
            case TimetableResourceType.Class:
                if (studentId.HasValue)
                {
                    return source.Where(x =>
                        x.TeachingTask!.Classes.Any(c =>
                            c.AdministrativeClassId == resourceId) ||
                        db.CourseEnrollments.Any(e =>
                            e.StudentId == studentId.Value &&
                            e.Status == CourseEnrollmentStatus.Enrolled &&
                            e.CourseSelectionOffering!.TeachingTaskId ==
                                x.TeachingTaskId));
                }
                return source.Where(x =>
                    x.TeachingTask!.Classes.Any(c =>
                        c.AdministrativeClassId == resourceId));
            default:
                return source;
        }
    }

    private static TimetableEntryDto MapClassExamEntryDto(
        IEnumerable<ExamSessionProjection> sessions,
        IReadOnlyDictionary<int, TimetableSlotDto> slotLookup)
    {
        var rooms = sessions.ToList();
        var first = rooms[0];
        var roomCount = rooms
            .Select(x => x.ExamRoomId)
            .Distinct()
            .Count();
        var buildingNames = rooms
            .Select(x => x.BuildingName)
            .Distinct()
            .ToList();
        var campusNames = rooms
            .Select(x => x.CampusName)
            .Distinct()
            .ToList();
        var entry = MapToEntryDto(first, slotLookup);
        return entry with
        {
            Id = first.ExamSessionId,
            TeacherNames = first.TeacherNames,
            ClassroomName = roomCount == 1
                ? first.ClassroomName
                : $"分散至 {roomCount} 个考场",
            BuildingName = buildingNames.Count == 1 ? buildingNames[0] : null,
            CampusName = campusNames.Count == 1 ? campusNames[0] : null,
            UpdatedAt = rooms.Max(x => x.UpdatedAt),
            ExamRoomCount = roomCount
        };
    }

    private sealed record ExamSessionProjection(
        Guid ExamSessionId,
        Guid ExamRoomId,
        Guid TeachingTaskId,
        string TaskNumber,
        string TaskName,
        string CourseCode,
        string CourseName,
        List<string> TeacherNames,
        List<string> ClassNames,
        string ClassroomName,
        string BuildingName,
        string CampusName,
        DateOnly ExamDate,
        int StartPeriod,
        int PeriodCount,
        string PlanName,
        List<string> InvigilatorNames,
        string? Notes,
        DateTime UpdatedAt);
}
