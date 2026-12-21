using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Exams;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed class ExamSessionCommands(
    AppDbContext db,
    IAppCache cache,
    ExamPlanQueries plans,
    ExamSessionQueries sessionsQuery,
    IStringLocalizer<SharedResource>? localizer)
{
    public Task<ExamResult> CreateSessionAsync(
        Guid planId,
        CreateExamSessionRequest request,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteAsync(db, cache, async () =>
        {
            if (await plans.FindActiveArrangementJobAsync(planId, cancellationToken) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.ArrangementRunningCannotEditSessions"));
            var plan = await db.ExamPlans.FindAsync([planId], cancellationToken);
            if (plan is null) return ExamResult.Missing();
            if (plan.Status != ExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.PublishedCannotEditSessions"));

            // Resolve time from slots
            var timeResult = await sessionsQuery.ResolveExamTimeAsync(plan.AcademicTermId,
                request.ExamDate, request.StartPeriod, request.PeriodCount, cancellationToken);
            if (timeResult.Error is not null) return timeResult.Error;
            var (startsAt, endsAt) = (timeResult.StartsAt, timeResult.EndsAt);

            var validation = await ValidateSessionAsync(plan, null,
                request.TeachingTaskId, request.ClassroomId, request.InvigilatorIds,
                startsAt, endsAt, cancellationToken);
            if (validation is not null) return validation;

            var session = new ExamSession
            {
                ExamPlanId = planId,
                TeachingTaskId = request.TeachingTaskId,
                ClassroomId = request.ClassroomId,
                ExamDate = request.ExamDate,
                StartPeriod = request.StartPeriod,
                PeriodCount = request.PeriodCount,
                StartsAt = startsAt,
                EndsAt = endsAt,
                RequiredBuildingId = request.RequiredBuildingId,
                RequiredBuildingIds = SerializeBuildingIds(request.RequiredBuildingIds),
                RequiredInvigilatorCount = request.RequiredInvigilatorCount,
                Notes = Normalize(request.Notes),
                Invigilators = (request.InvigilatorIds ?? []).Distinct().Select(id =>
                    new ExamSessionInvigilator { TeacherId = id }).ToList()
            };
            db.ExamSessions.Add(session);
            return ExamResult.Created(session.Id);
        }, cancellationToken);

    public Task<ExamResult> CreateSessionsBatchAsync(
        Guid planId,
        CreateExamSessionsBatchRequest request,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteAsync(db, cache, async () =>
        {
            if (await plans.FindActiveArrangementJobAsync(planId, cancellationToken) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.ArrangementRunningCannotEditSessions"));
            var plan = await db.ExamPlans.FindAsync([planId], cancellationToken);
            if (plan is null) return ExamResult.Missing();
            if (plan.Status != ExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.PublishedCannotEditSessions"));

            var taskIds = request.TeachingTaskIds.Distinct().ToArray();
            if (taskIds.Length == 0)
                return ExamResult.Invalid(SharedResourceText.Get("Exams.Sessions.TeachingClassRequired"));
            if (taskIds.Length > 100)
                return ExamResult.Invalid(SharedResourceText.Get("Exams.Sessions.TeachingClassLimit"));

            var timeResult = await sessionsQuery.ResolveExamTimeAsync(plan.AcademicTermId,
                request.ExamDate, request.StartPeriod, request.PeriodCount, cancellationToken);
            if (timeResult.Error is not null) return timeResult.Error;
            var (startsAt, endsAt) = (timeResult.StartsAt, timeResult.EndsAt);

            var validTaskIds = await db.TeachingTasks.AsNoTracking()
                .Where(x => x.AcademicTermId == plan.AcademicTermId &&
                            x.Status == TeachingTaskStatus.Published)
                .WhereIn(taskIds, x => x.Id)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
            if (validTaskIds.Count != taskIds.Length)
                return ExamResult.Invalid(SharedResourceText.Get("Exams.Sessions.InvalidTeachingClasses"));

            var duplicateTaskIds = await db.ExamSessions.AsNoTracking()
                .Where(x => x.ExamPlanId == planId)
                .WhereIn(taskIds, x => x.TeachingTaskId)
                .Select(x => x.TeachingTaskId)
                .ToListAsync(cancellationToken);
            if (duplicateTaskIds.Count > 0)
                return ExamResult.Conflict(SharedResourceText.Get(localizer, "Exams.Sessions.DuplicateCount", duplicateTaskIds.Count));

            var rosterPairs = await TeachingTaskRosterQuery.LoadForTasksAsync(
                db,
                taskIds,
                cancellationToken);
            var conflictedStudentCount = rosterPairs
                .GroupBy(x => x.StudentId)
                .Count(group => group.Select(x => x.TeachingTaskId).Distinct().Skip(1).Any());
            if (conflictedStudentCount > 0)
                return ExamResult.Conflict(SharedResourceText.Get(
                    localizer,
                    "Exams.Sessions.StudentTimeConflictCount",
                    conflictedStudentCount));

            foreach (var taskId in taskIds)
            {
                var validation = await ValidateSessionAsync(plan, null,
                    taskId, null, null, startsAt, endsAt, cancellationToken);
                if (validation is not null) return validation;
            }

            db.ExamSessions.AddRange(taskIds.Select(taskId => new ExamSession
            {
                ExamPlanId = planId,
                TeachingTaskId = taskId,
                ExamDate = request.ExamDate,
                StartPeriod = request.StartPeriod,
                PeriodCount = request.PeriodCount,
                StartsAt = startsAt,
                EndsAt = endsAt,
                RequiredBuildingId = request.RequiredBuildingId,
                RequiredBuildingIds = SerializeBuildingIds(request.RequiredBuildingIds),
                RequiredInvigilatorCount = request.RequiredInvigilatorCount,
                Notes = Normalize(request.Notes)
            }));

            return ExamResult.Updated(new { createdCount = taskIds.Length });
        }, cancellationToken, "Exams.Sessions.BatchCreateFailed");

    public Task<ExamResult> UpdateSessionAsync(
        Guid planId,
        Guid id,
        CreateExamSessionRequest request,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteAsync(db, cache, async () =>
        {
            if (await plans.FindActiveArrangementJobAsync(planId, cancellationToken) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.ArrangementRunningCannotEditSessions"));
            var session = await db.ExamSessions
                .Include(x => x.ExamPlan)
                .Include(x => x.Invigilators)
                .FirstOrDefaultAsync(x => x.Id == id && x.ExamPlanId == planId, cancellationToken);
            if (session is null) return ExamResult.Missing();
            if (session.ExamPlan!.Status != ExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.PublishedCannotEditSessions"));

            var timeResult = await sessionsQuery.ResolveExamTimeAsync(session.ExamPlan.AcademicTermId,
                request.ExamDate, request.StartPeriod, request.PeriodCount, cancellationToken);
            if (timeResult.Error is not null) return timeResult.Error;
            var (startsAt, endsAt) = (timeResult.StartsAt, timeResult.EndsAt);

            var validation = await ValidateSessionAsync(session.ExamPlan, id,
                request.TeachingTaskId, request.ClassroomId, request.InvigilatorIds,
                startsAt, endsAt, cancellationToken);
            if (validation is not null) return validation;

            session.TeachingTaskId = request.TeachingTaskId;
            session.ClassroomId = request.ClassroomId;
            session.ExamDate = request.ExamDate;
            session.StartPeriod = request.StartPeriod;
            session.PeriodCount = request.PeriodCount;
            session.StartsAt = startsAt;
            session.EndsAt = endsAt;
            session.RequiredBuildingId = request.RequiredBuildingId;
            session.RequiredBuildingIds = SerializeBuildingIds(request.RequiredBuildingIds);
            session.RequiredInvigilatorCount = request.RequiredInvigilatorCount;
            session.Notes = Normalize(request.Notes);

            await RemoveRoomsForSessionsAsync([id], cancellationToken);
            db.ExamSessionInvigilators.RemoveRange(session.Invigilators);
            session.Invigilators = (request.InvigilatorIds ?? []).Distinct().Select(tid =>
                new ExamSessionInvigilator { TeacherId = tid }).ToList();

            return ExamResult.Updated();
        }, cancellationToken);

    public Task<ExamResult> DeleteSessionAsync(
        Guid planId,
        Guid id,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteAsync(db, cache, async () =>
        {
            if (await plans.FindActiveArrangementJobAsync(planId, cancellationToken) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.ArrangementRunningCannotEditSessions"));
            var session = await db.ExamSessions.Include(x => x.ExamPlan)
                .FirstOrDefaultAsync(x => x.Id == id && x.ExamPlanId == planId, cancellationToken);
            if (session is null) return ExamResult.Missing();
            if (session.ExamPlan!.Status != ExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.PublishedCannotEditSessions"));
            await RemoveRoomsForSessionsAsync([id], cancellationToken);
            db.ExamSessions.Remove(session);
            return ExamResult.Updated();
        }, cancellationToken);

    public Task<ExamResult> RemoveSessionsBatchAsync(
        Guid planId,
        RemoveExamSessionsBatchRequest request,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteAsync(db, cache, async () =>
        {
            if (await plans.FindActiveArrangementJobAsync(planId, cancellationToken) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.ArrangementRunningCannotEditSessions"));
            var sessionIds = request.SessionIds.Distinct().ToArray();
            if (sessionIds.Length == 0)
                return ExamResult.Invalid(SharedResourceText.Get("Exams.Sessions.RequiredForRemoval"));
            if (sessionIds.Length > 100)
                return ExamResult.Invalid(SharedResourceText.Get("Exams.Sessions.RemoveLimit"));

            var plan = await db.ExamPlans.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == planId, cancellationToken);
            if (plan is null) return ExamResult.Missing();
            if (plan.Status != ExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Plan.PublishedCannotEditSessions"));

            var sessions = await db.ExamSessions
                .Where(x => x.ExamPlanId == planId)
                .WhereIn(sessionIds, x => x.Id)
                .ToListAsync(cancellationToken);
            if (sessions.Count != sessionIds.Length)
                return ExamResult.Conflict(
                    SharedResourceText.Get("Exams.Sessions.SomeNotInPlan"));

            await RemoveRoomsForSessionsAsync(sessionIds, cancellationToken);
            db.ExamSessions.RemoveRange(sessions);
            return ExamResult.Updated(new { removedCount = sessions.Count });
        }, cancellationToken, "Exams.Sessions.BatchRemoveFailed");

    private async Task RemoveRoomsForSessionsAsync(
        IReadOnlyCollection<Guid> sessionIds,
        CancellationToken cancellationToken)
    {
        var ids = sessionIds.Distinct().ToArray();
        if (ids.Length == 0) return;
        var roomIds = await db.ExamRoomSessions.AsNoTracking()
            .WhereIn(ids, x => x.ExamSessionId)
            .Select(x => x.ExamRoomId)
            .Distinct()
            .ToListAsync(cancellationToken);
        if (roomIds.Count == 0) return;
        var rooms = await db.ExamRooms
            .WhereIn(roomIds, x => x.Id)
            .ToListAsync(cancellationToken);
        db.ExamRooms.RemoveRange(rooms);
    }

    private async Task<ExamResult?> ValidateSessionAsync(
        ExamPlan plan,
        Guid? currentId,
        Guid teachingTaskId,
        Guid? classroomId,
        IReadOnlyCollection<Guid>? invigilatorIds,
        DateTime startsAt,
        DateTime endsAt,
        CancellationToken cancellationToken)
    {
        if (startsAt >= endsAt) return ExamResult.Invalid(SharedResourceText.Get("Exams.Session.InvalidTimeRange"));
        var task = await db.TeachingTasks.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == teachingTaskId, cancellationToken);
        if (task is null || task.AcademicTermId != plan.AcademicTermId)
            return ExamResult.Invalid(SharedResourceText.Get("Exams.Session.TermMismatch"));

        var studentCount = await TeachingTaskRosterQuery
            .ForTask(db, task.Id)
            .CountAsync(cancellationToken);

        if (classroomId.HasValue)
        {
            var room = await db.Classrooms.AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == classroomId.Value && x.IsEnabled, cancellationToken);
            if (room is null) return ExamResult.Invalid(SharedResourceText.Get("Exams.Room.Unavailable"));
            if (studentCount > room.Capacity)
                return ExamResult.Conflict(SharedResourceText.Get(
                    localizer,
                    "Exams.Room.CapacityExceeded",
                    studentCount,
                    room.Capacity));
        }

        var teacherIds = (invigilatorIds ?? []).Distinct().ToArray();
        if (teacherIds.Length > 0)
        {
            if (await db.Teachers
                    .Where(x => x.Status == TeacherStatus.Active)
                    .WhereIn(teacherIds, x => x.Id)
                    .CountAsync(cancellationToken) != teacherIds.Length)
                return ExamResult.Invalid(SharedResourceText.Get("Exams.Invigilator.Invalid"));
        }

        var overlaps = db.ExamSessions.Where(x => x.ExamPlanId == plan.Id &&
            x.Id != currentId && x.StartsAt < endsAt && startsAt < x.EndsAt);

        if (classroomId.HasValue)
        {
            if (await overlaps.AnyAsync(
                    x => x.ClassroomId == classroomId.Value, cancellationToken))
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Room.TimeSlotOccupied"));
            if (await db.ExamRooms.AsNoTracking().AnyAsync(
                    room =>
                        room.ClassroomId == classroomId.Value &&
                        room.StartsAt < endsAt &&
                        startsAt < room.EndsAt &&
                        (!currentId.HasValue ||
                         !room.SessionLinks.Any(link =>
                             link.ExamSessionId == currentId.Value)),
                    cancellationToken))
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Room.MixedExamOccupied"));
        }

        if (teacherIds.Length > 0)
        {
            if (await db.ExamSessionInvigilators
                    .Where(i => overlaps.Any(x => x.Id == i.ExamSessionId))
                    .WhereIn(teacherIds, i => i.TeacherId)
                    .AnyAsync(cancellationToken))
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Invigilator.TimeSlotOccupied"));
            if (await db.ExamRoomInvigilators.AsNoTracking()
                    .Where(i =>
                        i.ExamRoom!.StartsAt < endsAt &&
                        startsAt < i.ExamRoom.EndsAt &&
                        (!currentId.HasValue ||
                         !i.ExamRoom.SessionLinks.Any(link =>
                             link.ExamSessionId == currentId.Value)))
                    .WhereIn(teacherIds, i => i.TeacherId)
                    .AnyAsync(cancellationToken))
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Invigilator.MixedExamOccupied"));
        }

        var overlappingTaskIds = await overlaps
            .Select(x => x.TeachingTaskId)
            .Distinct()
            .ToListAsync(cancellationToken);
        if (overlappingTaskIds.Count > 0)
        {
            var rosterRows = await TeachingTaskRosterQuery.LoadForTasksAsync(
                db,
                overlappingTaskIds.Append(task.Id),
                cancellationToken);
            var currentStudentIds = rosterRows
                .Where(x => x.TeachingTaskId == task.Id)
                .Select(x => x.StudentId)
                .ToHashSet();
            if (rosterRows.Any(x =>
                    x.TeachingTaskId != task.Id &&
                    currentStudentIds.Contains(x.StudentId)))
                return ExamResult.Conflict(SharedResourceText.Get("Exams.Student.TimeConflict"));
        }
        return null;
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string? SerializeBuildingIds(IReadOnlyCollection<Guid>? ids) =>
        ids is { Count: > 0 }
            ? System.Text.Json.JsonSerializer.Serialize(ids)
            : null;
}
